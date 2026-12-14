using System.Collections.Concurrent;
using System.Diagnostics;
using Melanchall.DryWetMidi.Multimedia;

namespace Gp200.Replica;

/// <summary>Checks SysEx assembly without the pedal.
/// Part 1 (any OS): cuts GP-200-sized messages into every kind of piece and checks that
/// SysExAssembler and MidiFraming rebuild them byte for byte.
/// Part 2 (macOS only): creates a temporary virtual MIDI cable with a unique name, sends
/// large multi-frame messages through CoreMidiTransport and checks that exactly the same
/// bytes come back. Only that virtual cable is opened; the GP-200 is never touched.</summary>
static class SelfTest
{
    static int failures;
    internal static int Run()
    {
        failures=0;
        var messages=Samples();
        Console.WriteLine($"Parte 1: montagem de SysEx em pedaços ({messages.Sum(m=>m.Count)} quadros de teste)");
        Assembler(messages);
        if(OperatingSystem.IsMacOS())
        {
            Console.WriteLine("Parte 2: ida e volta por uma porta MIDI virtual (CoreMIDI)");
            Loopback(messages);
        }
        else Console.WriteLine("Parte 2: só existe no macOS (porta virtual CoreMIDI). Pulada.");
        Console.WriteLine();
        Console.WriteLine(failures==0?"OK: autoteste passou.":$"FALHOU: {failures} verificação(ões) com erro.");
        return failures==0?0:1;
    }
    static void Check(bool ok,string what){Console.WriteLine($"   {(ok?"ok   ":"ERRO ")} {what}");if(!ok)failures++;}

    // Read-command (0x11) messages with a test-only record type, from 1 to 16379 bytes:
    // 1 frame up to 90 frames of 380 bytes each, like the largest GP-200 transfers.
    static List<IReadOnlyList<byte[]>> Samples()
    {
        var random=new Random(200);
        return new[]{1,182,183,184,1000,4120,16379}.Select(size=>
        {
            var value=new byte[size];random.NextBytes(value);
            return Protocol.Encode(0x11,[new WireRecord(0x7ffe,value)]);
        }).ToList();
    }

    static void Assembler(List<IReadOnlyList<byte[]>> messages)
    {
        var frames=messages.SelectMany(m=>m).ToList();
        // A stream with realtime clock bytes (F8) and active sensing (FE) inside messages,
        // plus stray bytes between messages, which must all be ignored.
        var stream=new List<byte>();
        foreach(var f in frames){stream.Add(0x42);stream.AddRange(f.Take(5));stream.Add(0xf8);stream.AddRange(f.Skip(5));stream.Add(0xfe);}
        foreach(int piece in new[]{1,2,3,7,64,255,256,1000,1<<20})
        {
            var assembler=new SysExAssembler();var output=new List<byte[]>();
            for(int at=0;at<stream.Count;at+=piece)output.AddRange(assembler.Feed(stream.Skip(at).Take(piece).ToArray()));
            Check(output.Count==frames.Count&&output.Zip(frames).All(p=>p.First.AsSpan().SequenceEqual(p.Second)),$"pedaços de {piece} byte(s): {output.Count}/{frames.Count} quadros idênticos");
        }
        var cut=new SysExAssembler();
        var broken=cut.Feed([0xf0,0x21,0x25,0x90,0x01,0xf7]); // status byte inside SysEx
        Check(broken.Count==0,"mensagem interrompida por outro comando MIDI é descartada");
        var raw=new List<byte[]>();for(int at=0;at<stream.Count;at+=97)raw.Add(stream.Skip(at).Take(97).ToArray());
        var grouped=MidiFraming.CompletedMessages(raw);
        Check(grouped.Count==messages.Count&&grouped.Zip(messages).All(p=>Protocol.Reassemble(p.First).AsSpan().SequenceEqual(Protocol.Reassemble(p.Second))),$"{grouped.Count}/{messages.Count} mensagens GP-200 remontadas (mesma rotina do editor)");
    }

    static void Loopback(List<IReadOnlyList<byte[]>> messages)
    {
        string name=$"MidiProbe Loopback {Guid.NewGuid():N}"[..30];
        using var cable=VirtualDevice.Create(name);
        var transport=new CoreMidiTransport();
        // Open only the port whose name is exactly this temporary cable. Anything else
        // (including the GP-200) is refused before a byte is sent.
        var inputs=transport.InputPorts().Where(p=>p.Name==name).ToArray();
        var outputs=transport.OutputPorts().Where(p=>p.Name==name).ToArray();
        if(inputs.Length!=1||outputs.Length!=1){Check(false,$"porta virtual '{name}' visível uma vez em entrada e saída ({inputs.Length}/{outputs.Length})");return;}
        var received=new ConcurrentQueue<byte[]>();var errors=new ConcurrentQueue<string>();
        var connection=transport.Open(inputs[0],outputs[0],received.Enqueue,errors.Enqueue);
        var frames=messages.SelectMany(m=>m).ToList();
        var timer=Stopwatch.StartNew();
        try
        {
            foreach(var f in frames)connection.SendSysEx(f);
            var deadline=Stopwatch.StartNew();
            while(received.Count<frames.Count&&deadline.ElapsedMilliseconds<10000)Thread.Sleep(5);
        }
        finally
        {
            var cleanup=connection.Close();
            Check(cleanup.Count==0,"portas fechadas sem erro"+(cleanup.Count==0?"":": "+string.Join("; ",cleanup)));
        }
        var got=received.ToArray();
        Check(errors.IsEmpty,"nenhum erro do driver"+(errors.IsEmpty?"":": "+string.Join("; ",errors)));
        Check(got.Length==frames.Count,$"{got.Length}/{frames.Count} quadros recebidos em {timer.ElapsedMilliseconds} ms");
        Check(got.All(m=>m[0]==0xf0&&m[^1]==0xf7),"cada entrega é um SysEx completo (F0 … F7)");
        int same=got.Zip(frames).Count(p=>p.First.AsSpan().SequenceEqual(p.Second));
        Check(same==frames.Count,$"{same}/{frames.Count} quadros idênticos byte a byte (maior: {frames.Max(f=>f.Length)} bytes)");
        var grouped=MidiFraming.CompletedMessages(got);
        Check(grouped.Count==messages.Count&&grouped.Zip(messages).All(p=>Protocol.Reassemble(p.First).AsSpan().SequenceEqual(Protocol.Reassemble(p.Second))),$"{grouped.Count}/{messages.Count} mensagens remontadas (até {messages.Max(m=>Protocol.Reassemble(m).Length)} bytes de dados)");
    }
}
