using Melanchall.DryWetMidi.Core;
using Melanchall.DryWetMidi.Multimedia;

namespace Gp200.Replica;

/// <summary>macOS MIDI (CoreMIDI) through Melanchall.DryWetMIDI. Sends each frame as given
/// (F0 + data + F7) and delivers only complete F0..F7 SysEx messages: DryWetMIDI waits for
/// the whole SysEx (WaitForCompleteSysExEvent) and <see cref="SysExAssembler"/> joins any
/// continuation pieces that still arrive separately.</summary>
internal sealed class CoreMidiTransport:IMidiTransport
{
    // Same bound WinMM uses for the driver to confirm a sent SysEx.
    const int SendConfirmationMs=3000;
    public string Name=>"CoreMIDI (DryWetMIDI)";
    public IReadOnlyList<(uint Id,string Name)> InputPorts()=>List(InputDevice.GetAll,UiText.T("Enumerar entrada"));
    public IReadOnlyList<(uint Id,string Name)> OutputPorts()=>List(OutputDevice.GetAll,UiText.T("Enumerar salida"));
    static IReadOnlyList<(uint Id,string Name)> List<T>(Func<ICollection<T>> all,string operation) where T:MidiDevice
    {
        ICollection<T> devices;
        try{devices=all();}catch(Exception e) when(e is not IOException){throw new IOException($"{operation}: {e.Message}",e);}
        try{return devices.Select((d,i)=>((uint)i,d.Name??"")).ToList();}
        finally{foreach(var d in devices)d.Dispose();}
    }
    public IMidiConnection Open((uint Id,string Name) input,(uint Id,string Name) output,Action<byte[]> onData,Action<string> onError)
    {
        var connection=new Connection(onData,onError);
        try{connection.Start(input,output);return connection;}
        catch(Exception e)
        {
            connection.Close();
            if(e is IOException)throw;
            throw new IOException(UiText.T($"Abrir puerto MIDI: {e.Message}"),e);
        }
    }

    sealed class Connection:IMidiConnection
    {
        readonly Action<byte[]> onData;readonly Action<string> onError;
        readonly SysExAssembler assembler=new();
        readonly ManualResetEventSlim sent=new(false);
        InputDevice? inputDevice;OutputDevice? outputDevice;
        List<string>? cleanup;
        internal Connection(Action<byte[]> onData,Action<string> onError){this.onData=onData;this.onError=onError;}
        internal void Start((uint Id,string Name) input,(uint Id,string Name) output)
        {
            // Ports are listed by position. Opening by position and then checking the name
            // refuses a list that changed in between (device plugged/unplugged).
            inputDevice=InputDevice.GetByIndex(checked((int)input.Id));
            if(!string.Equals(inputDevice.Name,input.Name,StringComparison.Ordinal))throw new IOException(UiText.T("La lista de puertos MIDI cambió. No se envió nada."));
            inputDevice.WaitForCompleteSysExEvent=true;
            inputDevice.EventReceived+=Received;inputDevice.ErrorOccurred+=InputError;
            inputDevice.StartEventsListening();
            outputDevice=OutputDevice.GetByIndex(checked((int)output.Id));
            if(!string.Equals(outputDevice.Name,output.Name,StringComparison.Ordinal))throw new IOException(UiText.T("La lista de puertos MIDI cambió. No se envió nada."));
            outputDevice.EventSent+=Sent;outputDevice.ErrorOccurred+=OutputError;
        }
        void Received(object? sender,MidiEventReceivedEventArgs e)
        {
            try
            {
                byte[]? chunk=e.Event switch
                {
                    NormalSysExEvent normal=>[0xf0,..normal.Data??[]],
                    EscapeSysExEvent escape=>escape.Data??[],
                    _=>null, // Short messages are ignored, as in the WinMM SysEx-only path.
                };
                if(chunk==null)return;
                List<byte[]> complete;lock(assembler)complete=assembler.Feed(chunk);
                foreach(var message in complete)onData(message);
            }
            catch(Exception error){onError(error.Message);}
        }
        void InputError(object? sender,ErrorOccurredEventArgs e)=>onError(UiText.T($"Driver MIDI: error de recepción: {e.Exception?.Message}"));
        void OutputError(object? sender,ErrorOccurredEventArgs e)=>onError(UiText.T($"Driver MIDI: error de envío: {e.Exception?.Message}"));
        void Sent(object? sender,MidiEventSentEventArgs e)=>sent.Set();
        public void SendSysEx(byte[] frame)
        {
            if(outputDevice==null)throw new InvalidOperationException("MIDI output is not open.");
            if(frame.Length<2||frame[0]!=0xf0||frame[^1]!=0xf7||frame.AsSpan(1,frame.Length-2).ContainsAnyInRange((byte)0x80,byte.MaxValue))
                throw new InvalidDataException(UiText.T("Trama SysEx no reconocida."));
            // DryWetMIDI writes F0 followed by Data; Data keeps the terminating F7.
            var message=new NormalSysExEvent(frame[1..]);
            sent.Reset();
            try{outputDevice.SendEvent(message);}
            catch(Exception e) when(e is not IOException){throw new IOException(UiText.T($"Enviar mensaje: {e.Message}"),e);}
            if(!sent.Wait(SendConfirmationMs))throw new IOException(UiText.T("El driver no confirmó el envío."));
        }
        public IReadOnlyList<string> Close()
        {
            if(cleanup!=null)return cleanup;
            cleanup=new List<string>();
            void Try(string operation,Action action){try{action();}catch(Exception e){cleanup.Add($"{operation}: {e.Message}");}}
            if(inputDevice!=null)
            {
                var device=inputDevice;
                Try("stop input",()=>{if(device.IsListeningForEvents)device.StopEventsListening();});
                device.EventReceived-=Received;device.ErrorOccurred-=InputError;
                Try("close input",device.Dispose);
            }
            if(outputDevice!=null)
            {
                var device=outputDevice;
                device.EventSent-=Sent;device.ErrorOccurred-=OutputError;
                Try("close output",device.Dispose);
            }
            // `sent` is not disposed: a late driver callback may still signal it.
            return cleanup;
        }
    }
}
