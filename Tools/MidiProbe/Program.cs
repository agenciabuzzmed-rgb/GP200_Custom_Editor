using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;

namespace Gp200.Replica;

/// <summary>MidiProbe: lists MIDI ports and performs READ-ONLY requests to the GP-200
/// (identity, global state, active preset) through the editor's own transport.
/// It has no command that writes to the pedal: every frame sent to a real port must be
/// byte-for-byte one of the three fixed read requests (see <see cref="ReadOnlyGuard"/>).</summary>
static class Program
{
    static bool hex;
    static int Main(string[] args)
    {
        Console.OutputEncoding=Encoding.UTF8;
        string command="tudo";string? inputName=null,outputName=null;
        for(int i=0;i<args.Length;i++)
        {
            switch(args[i])
            {
                case "--entrada" when i+1<args.Length:inputName=args[++i];break;
                case "--saida" when i+1<args.Length:outputName=args[++i];break;
                case "--hex":hex=true;break;
                case "portas" or "ler" or "tudo" or "autoteste":command=args[i];break;
                case "-h" or "--help" or "ajuda":Help();return 0;
                default:Console.Error.WriteLine($"Opção desconhecida: {args[i]}");Help();return 2;
            }
        }
        try
        {
            var transport=MidiTransports.Current;
            Console.WriteLine($"MidiProbe — transporte: {transport.Name} ({System.Runtime.InteropServices.RuntimeInformation.OSDescription}, {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture})");
            Console.WriteLine("Somente leitura: nenhum comando de gravação existe nesta ferramenta.");
            Console.WriteLine();
            return command switch
            {
                "portas"=>ListPorts(transport,inputName,outputName)?0:1,
                "ler"=>Read(transport,inputName,outputName),
                "autoteste"=>SelfTest.Run(),
                _=>ListPorts(transport,inputName,outputName)?Read(transport,inputName,outputName):1,
            };
        }
        catch(Exception error)
        {
            Console.Error.WriteLine($"ERRO: {error.Message}");
            return 1;
        }
    }
    static void Help()
    {
        Console.WriteLine("""
            Uso: MidiProbe [comando] [--entrada "nome"] [--saida "nome"] [--hex]

            Comandos (todos só leem; nada é gravado na pedaleira):
              tudo        (padrão) lista as portas e depois faz as leituras
              portas      só lista as portas MIDI e mostra qual seria escolhida
              ler         lê identidade, estado global e o preset atual
              autoteste   testa a montagem de SysEx sem usar a pedaleira
                          (no Mac usa uma porta MIDI virtual temporária)

            --entrada / --saida   escolhe a porta pelo nome exato (como em
                                  Ajustes > Portas MIDI do editor)
            --hex                 mostra todos os bytes recebidos
            """);
    }

    static bool ListPorts(IMidiTransport transport,string? inputName,string? outputName)
    {
        var inputs=transport.InputPorts();var outputs=transport.OutputPorts();
        Console.WriteLine("Portas de ENTRADA (o computador recebe):");
        foreach(var p in inputs)Console.WriteLine($"  [{p.Id}] {p.Name}");
        if(inputs.Count==0)Console.WriteLine("  (nenhuma)");
        Console.WriteLine("Portas de SAÍDA (o computador envia):");
        foreach(var p in outputs)Console.WriteLine($"  [{p.Id}] {p.Name}");
        if(outputs.Count==0)Console.WriteLine("  (nenhuma)");
        Console.WriteLine();
        bool ok=true;
        foreach(var (label,ports,name,direction) in new[]{("Entrada",inputs,inputName,"input"),("Saída",outputs,outputName,"output")})
        {
            try{uint id=MidiFraming.SelectConfiguredPort(ports,name,direction);Console.WriteLine($"{label} escolhida: [{id}] {ports.First(p=>p.Id==id).Name}");}
            catch(IOException e){ok=false;Console.WriteLine($"{label}: NÃO ENCONTRADA — {e.Message}");}
        }
        Console.WriteLine();
        return ok;
    }

    static int Read(IMidiTransport transport,string? inputName,string? outputName)
    {
        var inputs=transport.InputPorts();var outputs=transport.OutputPorts();
        uint inId=MidiFraming.SelectConfiguredPort(inputs,inputName,"input"),outId=MidiFraming.SelectConfiguredPort(outputs,outputName,"output");
        var input=inputs.First(p=>p.Id==inId);var output=outputs.First(p=>p.Id==outId);
        var guarded=new ReadOnlyGuard(transport);

        Console.WriteLine("1) Identidade do aparelho");
        var identity=Query(guarded,input,output,ReadQuery.Identity,r=>r.Count==1&&r[0].Type==0x2001&&r[0].Value.Length==4);
        Console.WriteLine($"   Registro 0x2001: {Convert.ToHexString(identity[0].Value)}");

        // Same bracket the editor uses: state, preset, state. If the position changed in
        // between (pedal pressed), the preset body may belong to another position.
        Console.WriteLine("2) Estado global (antes)");
        int before=Position(Query(guarded,input,output,ReadQuery.State,IsState));
        Console.WriteLine($"   Preset atual: posição {before} ({Bank(before)})");

        Console.WriteLine("3) Preset atual (o que está carregado agora)");
        var preset=Query(guarded,input,output,ReadQuery.ActivePreset,IsActivePreset);
        var general=preset.Single(r=>r.Type==2&&r.Value.Length==88);
        Console.WriteLine($"   {preset.Count} registros; tipos: {string.Join(" ",preset.GroupBy(r=>r.Type).Select(g=>g.Count()>1?$"{g.Key:X}x{g.Count()}":$"{g.Key:X}"))}");
        string text=Printable(general.Value);
        if(text.Length>0)Console.WriteLine($"   Texto no cabeçalho do preset: \"{text}\"");

        Console.WriteLine("4) Estado global (depois)");
        int after=Position(Query(guarded,input,output,ReadQuery.State,IsState));
        Console.WriteLine($"   Preset atual: posição {after} ({Bank(after)})");
        Console.WriteLine();
        if(before!=after){Console.WriteLine("AVISO: o preset mudou durante a leitura. Rode de novo sem mexer na pedaleira.");return 1;}
        Console.WriteLine("OK: todas as leituras responderam e foram montadas corretamente.");
        return 0;
    }
    static bool IsState(IReadOnlyList<WireRecord> r)=>r.Any(x=>x.Type==0x1007&&x.Value.Length==72)&&r.Any(x=>x.Type==0x1004&&x.Value.Length==124);
    static bool IsActivePreset(IReadOnlyList<WireRecord> records)
    {
        var context=records.SingleOrDefault(r=>r.Type==0&&r.Value.Length==4);var general=records.SingleOrDefault(r=>r.Type==2&&r.Value.Length==88);
        return context!=null&&general!=null&&records.Count(r=>r.Type==20&&r.Value.Length==68)==11&&BinaryPrimitives.ReadUInt16LittleEndian(context.Value)==0;
    }
    static int Position(IReadOnlyList<WireRecord> state)=>BinaryPrimitives.ReadUInt16LittleEndian(state.Single(r=>r.Type==0x1007).Value.AsSpan(4));
    static string Bank(int position)=>$"{position/4+1:00}-{(char)('A'+position%4)}";
    static string Printable(byte[] value)
    {
        var runs=Encoding.ASCII.GetString(value.Select(b=>b is >=0x20 and <0x7f?b:(byte)0).ToArray()).Split('\0',StringSplitOptions.RemoveEmptyEntries);
        return string.Join(" | ",runs.Where(r=>r.Trim().Length>=3).Select(r=>r.Trim()));
    }

    /// <summary>One request/response exchange with the same steps and bounds as
    /// ReadOnlyMidi.Query: open, send, poll every 5 ms up to 3000 ms for a complete
    /// matching response, close, then report driver errors.</summary>
    static IReadOnlyList<WireRecord> Query(IMidiTransport transport,(uint Id,string Name) input,(uint Id,string Name) output,ReadQuery query,Func<IReadOnlyList<WireRecord>,bool> match)
    {
        byte[] request=Protocol.ReadRequest(query);
        var received=new ConcurrentQueue<byte[]>();var errors=new ConcurrentQueue<string>();
        IMidiConnection? connection=null;IReadOnlyList<string> cleanup=[];
        var timer=Stopwatch.StartNew();
        try
        {
            connection=transport.Open(input,output,received.Enqueue,errors.Enqueue);
            Console.WriteLine($"   TX {request.Length} bytes: {Convert.ToHexString(request)}");
            connection.SendSysEx(request);
            var deadline=Stopwatch.StartNew();
            while(deadline.ElapsedMilliseconds<3000)
            {
                Thread.Sleep(5);
                if(MidiFraming.CompletedMessages(received.ToArray()).Any(m=>match(Protocol.Records(Protocol.Reassemble(m)))))break;
            }
        }
        finally{if(connection!=null)cleanup=connection.Close();}
        foreach(string c in cleanup)Console.WriteLine($"   Aviso ao fechar: {c}");
        if(errors.TryPeek(out var error))throw new IOException(error);
        var chunks=received.ToArray();
        Console.WriteLine($"   RX {chunks.Length} pedaço(s), {chunks.Sum(c=>c.Length)} bytes em {timer.ElapsedMilliseconds} ms");
        if(hex)foreach(var c in chunks)Console.WriteLine($"      {Convert.ToHexString(c)}");
        var selected=MidiFraming.CompletedMessages(chunks).LastOrDefault(m=>match(Protocol.Records(Protocol.Reassemble(m))))
            ??throw new IOException("Não chegou a resposta esperada da GP-200 (3 s). Confira o cabo, a porta escolhida e se outro programa está usando a pedaleira.");
        byte[] payload=Protocol.Reassemble(selected);
        Console.WriteLine($"   Resposta montada: {selected.Length} quadro(s) SysEx, {payload.Length} bytes de dados");
        return Protocol.Records(payload);
    }
}

/// <summary>Refuses, before anything reaches the driver, any frame that is not exactly one
/// of the three fixed read requests. This is what makes MidiProbe unable to write.</summary>
sealed class ReadOnlyGuard(IMidiTransport inner):IMidiTransport
{
    static readonly byte[][] Allowed=[Protocol.ReadRequest(ReadQuery.Identity),Protocol.ReadRequest(ReadQuery.State),Protocol.ReadRequest(ReadQuery.ActivePreset)];
    public string Name=>inner.Name+" (somente leitura)";
    public IReadOnlyList<(uint Id,string Name)> InputPorts()=>inner.InputPorts();
    public IReadOnlyList<(uint Id,string Name)> OutputPorts()=>inner.OutputPorts();
    public IMidiConnection Open((uint Id,string Name) input,(uint Id,string Name) output,Action<byte[]> onData,Action<string> onError)=>new Connection(inner.Open(input,output,onData,onError));
    sealed class Connection(IMidiConnection inner):IMidiConnection
    {
        public void SendSysEx(byte[] frame)
        {
            if(!Allowed.Any(a=>a.AsSpan().SequenceEqual(frame)))throw new InvalidOperationException("Bloqueado: o MidiProbe só envia pedidos de leitura.");
            inner.SendSysEx(frame);
        }
        public IReadOnlyList<string> Close()=>inner.Close();
    }
}

/// <summary>Stand-in for the editor's WPF-based UiText: the probe prints source text as is.</summary>
static class UiText
{
    public static string T(string text)=>text;
}
