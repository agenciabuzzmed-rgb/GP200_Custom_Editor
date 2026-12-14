namespace Gp200.Replica;

/// <summary>Joins SysEx bytes that arrive in pieces into complete F0..F7 messages.
/// Realtime bytes (F8..FF) interleaved inside a message are dropped, as allowed by MIDI.
/// A new F0, or any other status byte, abandons an unfinished message.
/// Not thread-safe: feed it from one driver callback at a time.</summary>
internal sealed class SysExAssembler
{
    // A GP-200 frame carries at most 183 payload bytes as nibbles (under 400 bytes on the
    // wire). Anything this large is not a GP-200 frame and is dropped.
    internal const int MaxMessage=1<<20;
    readonly List<byte> message=new();
    bool inside;
    internal List<byte[]> Feed(ReadOnlySpan<byte> bytes)
    {
        var completed=new List<byte[]>();
        foreach(byte value in bytes)
        {
            if(value>=0xf8)continue;
            if(value==0xf0){message.Clear();message.Add(value);inside=true;continue;}
            if(!inside)continue;
            if(value>=0x80&&value!=0xf7){message.Clear();inside=false;continue;}
            message.Add(value);
            if(value==0xf7){completed.Add(message.ToArray());message.Clear();inside=false;}
            else if(message.Count>MaxMessage){message.Clear();inside=false;}
        }
        return completed;
    }
}

/// <summary>Port selection and GP-200 frame grouping shared by the editor and Tools/MidiProbe.
/// Moved from ReadOnlyMidi without changes.</summary>
internal static class MidiFraming
{
    internal static uint SelectConfiguredPort(IEnumerable<(uint Id,string Name)> devices,string? selected,string direction)
    {
        var ports=devices.ToArray();
        if(string.IsNullOrEmpty(selected))return SelectGp200Port(ports,direction);
        var matches=ports.Where(p=>string.Equals(p.Name,selected,StringComparison.Ordinal)).ToArray();
        if(matches.Length==1)return matches[0].Id;
        throw new IOException($"Selected MIDI {direction} port '{selected}' is {(matches.Length==0?"unavailable":"ambiguous")}. Review Settings > MIDI ports. No alternative port was selected.");
    }
    internal static uint SelectGp200Port(IEnumerable<(uint Id,string Name)> devices,string direction)
    {
        var ports=devices.ToArray();
        var matches=ports.Where(p=>!string.IsNullOrWhiteSpace(p.Name)
            &&!p.Name.Contains("Subdevice",StringComparison.OrdinalIgnoreCase)
            &&System.Text.RegularExpressions.Regex.IsMatch(p.Name,@"(?<![A-Za-z0-9])GP[\s-]*200(?![A-Za-z0-9])",System.Text.RegularExpressions.RegexOptions.IgnoreCase|System.Text.RegularExpressions.RegexOptions.CultureInvariant)).ToArray();
        if(matches.Length==1)return matches[0].Id;
        string detail=string.Join(", ",ports.Select(p=>$"{p.Id}: {p.Name}"));
        throw new IOException(matches.Length==0
            ?$"No main GP-200 MIDI {direction} port found. Available ports: {detail}"
            :$"Multiple main GP-200 MIDI {direction} ports found. Connect one GP-200 only. Available ports: {detail}");
    }
    internal static List<byte[][]> CompletedMessages(IEnumerable<byte[]> chunks)
    {
        var completed=new List<byte[][]>();var frame=new List<byte>();var pending=new List<byte[]>();int expected=0;bool inside=false;
        foreach(byte value in chunks.SelectMany(c=>c))
        {
            if(value>=0xf8)continue; // MIDI realtime may be interleaved inside SysEx.
            if(value==0xf0){frame.Clear();frame.Add(value);inside=true;continue;}
            if(!inside)continue;frame.Add(value);if(value!=0xf7)continue;inside=false;
            try
            {
                byte[] bytes=frame.ToArray();var part=Protocol.Decode(bytes);
                if(part.Offset==0){pending.Clear();expected=0;}
                if(part.Offset!=expected){pending.Clear();expected=0;continue;}
                pending.Add(bytes);expected+=part.Payload.Length;
                if(expected==part.Total){_=Protocol.Reassemble(pending);completed.Add(pending.ToArray());pending.Clear();expected=0;}
            }
            catch(InvalidDataException){pending.Clear();expected=0;}
        }
        return completed;
    }
}
