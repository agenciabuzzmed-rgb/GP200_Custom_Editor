namespace Gp200.Replica;

/// <summary>Operating-system MIDI layer used by <see cref="ReadOnlyMidi"/>. It only lists
/// ports, opens one input/output pair, sends complete SysEx frames and delivers received
/// bytes. Gates, matching, pacing, timeouts and protocol rules stay in ReadOnlyMidi.</summary>
internal interface IMidiTransport
{
    string Name {get;}
    IReadOnlyList<(uint Id,string Name)> InputPorts();
    IReadOnlyList<(uint Id,string Name)> OutputPorts();
    /// <summary>Opens the input first (already listening when this returns) and then the
    /// output. <paramref name="onData"/> receives received SysEx bytes in arrival order;
    /// <paramref name="onError"/> receives driver errors. Both may run on a driver thread.
    /// If opening fails, everything already opened is released before the exception.</summary>
    IMidiConnection Open((uint Id,string Name) input,(uint Id,string Name) output,Action<byte[]> onData,Action<string> onError);
}

internal interface IMidiConnection
{
    /// <summary>Sends one complete F0..F7 frame exactly as given and returns only after
    /// the driver confirmed it (bounded wait). Never retries.</summary>
    void SendSysEx(byte[] frame);
    /// <summary>Stops input, releases buffers and closes both ports. Returns the cleanup
    /// errors (empty when everything was released). Safe to call once.</summary>
    IReadOnlyList<string> Close();
}

internal static class MidiTransports
{
    static readonly Lazy<IMidiTransport> current=new(Create);
    /// <summary>WinMM on Windows (unchanged code path), CoreMIDI through DryWetMIDI on macOS.</summary>
    internal static IMidiTransport Current=>current.Value;
    static IMidiTransport Create()
    {
        if(OperatingSystem.IsWindows())return new WinMmMidiTransport();
        if(OperatingSystem.IsMacOS())return new CoreMidiTransport();
        throw new PlatformNotSupportedException("MIDI is only available on Windows and macOS.");
    }
}
