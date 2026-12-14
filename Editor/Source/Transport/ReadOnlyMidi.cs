using System.Collections.Concurrent;
using System.Diagnostics;

namespace Gp200.Replica;

public sealed record DeviceResponse(ReadQuery Query,int RequestedSlot,string Transmitted,IReadOnlyList<string> Received,
    IReadOnlyList<WireRecord> Records,int Length,IReadOnlyList<string> CleanupErrors)
{
    public IReadOnlyList<WireRecord>? WireRecords {get;init;}
    public int? VerifiedActiveSlot {get;init;}
}

/// <summary>Four public typed reads plus an internal restricted active-preset edit path.
/// No MIDI reset, program change, persistent save or firmware packets.</summary>
public static class ReadOnlyMidi
{
    static readonly SemaphoreSlim Gate=new(1,1);
    static IMidiTransport Transport=>MidiTransports.Current;

    public static async Task<DeviceResponse> QueryAsync(ReadQuery query,int slot=0)
    {
        byte[] request=Protocol.ReadRequest(query,slot);
        await Gate.WaitAsync();try{return await Task.Run(()=>
        {
            if(query!=ReadQuery.ActivePreset)return Query(query,slot,request,match:records=>Matches(query,slot,records));
            if(Mx42Integration.Supports(Mx42Capability.CoherentActive))
            {
                // Capability belongs only to the reviewed foreground coherent-copy hook.
                var active=Query(query,slot,request,match:records=>Matches(query,slot,records));
                int actual=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(active.Records.Single(r=>r.Type==2).Value);
                Mx42Policy.ObserveSnapshot(active.Records);return ResolveActivePosition(active,actual);
            }
            // The loaded preset can retain a stale internal slot in its general
            // and chain headers. The global CurrentPreset is the real position.
            // Bracket the read so a pedal press cannot attach another body to it.
            for(int attempt=0;attempt<3;attempt++)
            {
                DeviceResponse State()=>Query(ReadQuery.State,0,Protocol.ReadRequest(ReadQuery.State),match:r=>Matches(ReadQuery.State,0,r));
                int Position(DeviceResponse state)=>GlobalSnapshot.Parse(state.Records.Single(r=>r.Type==0x1007).Value).CurrentPreset;
                var before=State();var active=Query(query,slot,request,match:records=>Matches(query,slot,records));var after=State();
                if(Position(before)!=Position(after))continue;
                Mx42Policy.ObserveSnapshot(active.Records);return ResolveActivePosition(active,Position(after)) with{CleanupErrors=before.CleanupErrors.Concat(active.CleanupErrors).Concat(after.CleanupErrors).ToArray()};
            }
            throw new IOException("The active preset changed during the read. No edit was sent.");
        });}finally{Gate.Release();}
    }
    internal static DeviceResponse ResolveActivePosition(DeviceResponse response,int actualSlot)
    {
        if(actualSlot is <0 or >255)throw new InvalidDataException("Active preset position is outside the GP-200 library.");
        var records=response.Records.Select(r=>new WireRecord(r.Type,(byte[])r.Value.Clone())).ToArray();
        foreach(var r in records)
        {
            if(r.Type==0&&r.Value.Length==4)System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(r.Value.AsSpan(2),(ushort)actualSlot);
            if(r.Type==2&&r.Value.Length==88||r.Type==8&&r.Value.Length==16)System.Buffers.Binary.BinaryPrimitives.WriteUInt16LittleEndian(r.Value,(ushort)actualSlot);
        }
        return response with{Records=records,WireRecords=response.WireRecords??response.Records,VerifiedActiveSlot=actualSlot};
    }
    static bool Matches(ReadQuery query,int slot,IReadOnlyList<WireRecord> records)
    {
        if(query==ReadQuery.Identity)return records.Count==1&&records[0].Type==0x2001&&records[0].Value.Length==4;
        if(query==ReadQuery.State)return records.Any(r=>r.Type==0x1007&&r.Value.Length==72)&&records.Any(r=>r.Type==0x1004&&r.Value.Length==124);
        var context=records.SingleOrDefault(r=>r.Type==0&&r.Value.Length==4);var general=records.SingleOrDefault(r=>r.Type==2&&r.Value.Length==88);
        if(context==null||general==null||records.Count(r=>r.Type==20&&r.Value.Length==68)!=11)return false;
        return System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(context.Value)==(query==ReadQuery.ActivePreset?0:1)&&
            (query!=ReadQuery.SavedPreset||System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(general.Value)==slot);
    }
    internal static async Task<DeviceResponse> ExchangeInternalAsync(byte command,IReadOnlyList<WireRecord> records,Func<IReadOnlyList<WireRecord>,bool>? match,int timeoutMs)
    {
        Mx42Policy.CheckWire(command,records);var frames=Protocol.Encode(command,records);await Gate.WaitAsync();
        bool integration=command==0x11&&records.Count==1&&records[0].Type==0x1009&&records[0].Value.Length>=32&&System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(records[0].Value)==0x584d&&System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(records[0].Value.AsSpan(4))==0x3145584d;
        try{return await Task.Run(()=>Query(ReadQuery.State,0,frames[0],match==null,frames,match,true,timeoutMs,integrationPacing:integration));}finally{Gate.Release();}
    }
    public static bool IsDeviceAvailable()
    {
        try{_=FindInput();_=FindOutput();return true;}catch(IOException){return false;}
    }
    static readonly Lazy<AppPreferences> portPreferences=new(AppPreferences.Load);
    public static IReadOnlyList<(uint Id,string Name)> InputPorts()=>Transport.InputPorts();
    public static IReadOnlyList<(uint Id,string Name)> OutputPorts()=>Transport.OutputPorts();
    static (uint Id,string Name) FindInput(){var ports=InputPorts();uint id=SelectConfiguredPort(ports,portPreferences.Value.MidiInputName,"input");return ports.First(p=>p.Id==id);}
    static (uint Id,string Name) FindOutput(){var ports=OutputPorts();uint id=SelectConfiguredPort(ports,portPreferences.Value.MidiOutputName,"output");return ports.First(p=>p.Id==id);}
    internal static uint SelectConfiguredPort(IEnumerable<(uint Id,string Name)> devices,string? selected,string direction)=>MidiFraming.SelectConfiguredPort(devices,selected,direction);
    internal static uint SelectGp200Port(IEnumerable<(uint Id,string Name)> devices,string direction)=>MidiFraming.SelectGp200Port(devices,direction);
    static DeviceResponse Query(ReadQuery query,int slot,byte[] request,bool edit=false,IReadOnlyList<byte[]>? fragments=null,Func<IReadOnlyList<WireRecord>,bool>? match=null,bool generic=false,int timeoutMs=3000,bool integrationPacing=false)
    {
        var received=new ConcurrentQueue<byte[]>();var callbackErrors=new ConcurrentQueue<string>();
        IMidiConnection? connection=null;IReadOnlyList<string> cleanup=[];
        try
        {
            var inputPort=FindInput();var outputPort=FindOutput();
            connection=Transport.Open(inputPort,outputPort,received.Enqueue,callbackErrors.Enqueue);
            int packet=0;foreach(var frame in fragments??new[]{request})
            {
                connection.SendSysEx(frame);
                packet++;if(fragments?.Count>1)Thread.Sleep(5);
            }
            if(!integrationPacing&&fragments?.Count>1)Thread.Sleep(1000); // Native host transfer pacing, 0x5ae6d0.
            // Local bounded timeout; not claimed as a firmware timing requirement.
            var deadline=Stopwatch.StartNew();bool complete=false;
            while(deadline.ElapsedMilliseconds<timeoutMs)
            {
                Thread.Sleep(5);
                complete=CompletedMessages(received.ToArray()).Any(message=>match==null||match(Protocol.Records(Protocol.Reassemble(message))));
                if(complete||edit){if(edit)Thread.Sleep(5);break;}
            }
        }
        finally
        {
            if(connection!=null)cleanup=connection.Close();
        }
        if(callbackErrors.TryPeek(out var error))throw new IOException(error);
        byte[][] frames=received.ToArray();
        string transmitted=string.Join(UiText.T(" "),(fragments??new[]{request}).Select(Convert.ToHexString));
        if(edit)return new(query,slot,transmitted,frames.Select(Convert.ToHexString).ToArray(),[],0,cleanup);
        var selected=CompletedMessages(frames).LastOrDefault(message=>match==null||match(Protocol.Records(Protocol.Reassemble(message))))??throw new IOException(UiText.T("No llegó la respuesta esperada de GP-200."));
        byte[] payload=Protocol.Reassemble(selected);
        var records=Protocol.Records(payload);
        if(generic)return new(query,slot,transmitted,frames.Select(Convert.ToHexString).ToArray(),records,payload.Length,cleanup);
        // A response is identified by its logical content, never by length alone.
        if(query==ReadQuery.Identity&&(records.Count!=1||records[0].Type!=0x2001||records[0].Value.Length!=4))throw new InvalidDataException(UiText.T("La respuesta no corresponde a identidad."));
        if(query==ReadQuery.State&&!records.Any(r=>r.Type==0x1007))throw new InvalidDataException(UiText.T("La respuesta no contiene estado global."));
        if(query is ReadQuery.ActivePreset or ReadQuery.SavedPreset)
        {
            var context=records.Where(r=>r.Type==0&&r.Value.Length==4).ToArray();
            var general=records.Where(r=>r.Type==2&&r.Value.Length>=88).ToArray();
            if(context.Length!=1||general.Length!=1)throw new InvalidDataException(UiText.T("Respuesta de preset ambigua."));
            ushort mode=System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(context[0].Value);
            if(mode!=(query==ReadQuery.ActivePreset?0:1))throw new InvalidDataException(UiText.T("Contexto de preset distinto del solicitado."));
            if(query==ReadQuery.SavedPreset&&System.Buffers.Binary.BinaryPrimitives.ReadUInt16LittleEndian(general[0].Value)!=slot)throw new InvalidDataException(UiText.T("La respuesta pertenece a otro preset guardado."));
        }
        return new(query,slot,Convert.ToHexString(request),frames.Select(Convert.ToHexString).ToArray(),records,payload.Length,cleanup);
    }
    internal static List<byte[][]> CompletedMessages(IEnumerable<byte[]> chunks)=>MidiFraming.CompletedMessages(chunks);
}
