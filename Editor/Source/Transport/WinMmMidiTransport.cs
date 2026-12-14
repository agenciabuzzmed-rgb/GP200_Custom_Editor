using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Gp200.Replica;

/// <summary>Windows MIDI through winmm.dll. This is the code that lived in ReadOnlyMidi.Query,
/// moved without behaviour changes: same calls, same order, same 32 x 16384-byte SysEx input
/// buffers, same 3000 ms send confirmation, same cleanup and quarantine.</summary>
internal sealed class WinMmMidiTransport:IMidiTransport
{
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct InCaps{public ushort Manufacturer,Product;public uint Version;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Name;public uint Support;}
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct OutCaps{public ushort Manufacturer,Product;public uint Version;[MarshalAs(UnmanagedType.ByValTStr,SizeConst=32)]public string Name;public ushort Technology,Voices,Notes,ChannelMask;public uint Support;}
    [StructLayout(LayoutKind.Sequential)]
    struct Header{public IntPtr Data;public uint Length,Recorded;public UIntPtr User;public uint Flags;public IntPtr Next;public UIntPtr Reserved;public uint Offset;[MarshalAs(UnmanagedType.ByValArray,SizeConst=8)]public UIntPtr[] ReservedArray;}
    delegate void Callback(IntPtr handle,uint message,UIntPtr instance,UIntPtr parameter,UIntPtr timestamp);
    const string Library="winmm.dll";
    [DllImport(Library)]static extern uint midiInGetNumDevs();
    [DllImport(Library)]static extern uint midiOutGetNumDevs();
    [DllImport(Library,CharSet=CharSet.Unicode)]static extern uint midiInGetDevCapsW(UIntPtr id,out InCaps caps,uint size);
    [DllImport(Library,CharSet=CharSet.Unicode)]static extern uint midiOutGetDevCapsW(UIntPtr id,out OutCaps caps,uint size);
    [DllImport(Library)]static extern uint midiInOpen(out IntPtr handle,uint id,Callback callback,UIntPtr instance,uint flags);
    [DllImport(Library)]static extern uint midiOutOpen(out IntPtr handle,uint id,UIntPtr callback,UIntPtr instance,uint flags);
    [DllImport(Library)]static extern uint midiInPrepareHeader(IntPtr h,IntPtr header,uint size);
    [DllImport(Library)]static extern uint midiInUnprepareHeader(IntPtr h,IntPtr header,uint size);
    [DllImport(Library)]static extern uint midiInAddBuffer(IntPtr h,IntPtr header,uint size);
    [DllImport(Library)]static extern uint midiInStart(IntPtr h);
    [DllImport(Library)]static extern uint midiInStop(IntPtr h);
    [DllImport(Library)]static extern uint midiInReset(IntPtr h);
    [DllImport(Library)]static extern uint midiInClose(IntPtr h);
    [DllImport(Library)]static extern uint midiOutPrepareHeader(IntPtr h,IntPtr header,uint size);
    [DllImport(Library)]static extern uint midiOutUnprepareHeader(IntPtr h,IntPtr header,uint size);
    [DllImport(Library)]static extern uint midiOutLongMsg(IntPtr h,IntPtr header,uint size);
    [DllImport(Library)]static extern uint midiOutClose(IntPtr h);
    // Retain callback and allocations if a faulty driver refuses to release them.
    static readonly ConcurrentBag<object> Quarantine=new();
    static uint HeaderSize=checked((uint)Marshal.SizeOf<Header>());

    public string Name=>"WinMM";
    static void Check(uint result,string operation){if(result!=0)throw new IOException(UiText.T($"{operation}: error MIDI {result}. Cierra el editor oficial y otras aplicaciones que usen GP-200."));}
    public IReadOnlyList<(uint Id,string Name)> InputPorts()
    {
        var devices=new List<(uint Id,string Name)>();
        for(uint i=0;i<midiInGetNumDevs();i++){Check(midiInGetDevCapsW((UIntPtr)i,out var caps,(uint)Marshal.SizeOf<InCaps>()),UiText.T("Enumerar entrada"));devices.Add((i,caps.Name));}
        return devices;
    }
    public IReadOnlyList<(uint Id,string Name)> OutputPorts()
    {
        var devices=new List<(uint Id,string Name)>();
        for(uint i=0;i<midiOutGetNumDevs();i++){Check(midiOutGetDevCapsW((UIntPtr)i,out var caps,(uint)Marshal.SizeOf<OutCaps>()),UiText.T("Enumerar salida"));devices.Add((i,caps.Name));}
        return devices;
    }
    public IMidiConnection Open((uint Id,string Name) input,(uint Id,string Name) output,Action<byte[]> onData,Action<string> onError)
    {
        var connection=new Connection(onData,onError);
        try{connection.Start(input.Id,output.Id);return connection;}
        catch{connection.Close();throw;}
    }

    sealed class Connection:IMidiConnection
    {
        readonly Callback callback;
        readonly List<(IntPtr Data,IntPtr Header,bool Prepared)> buffers=new();
        IntPtr input=IntPtr.Zero,output=IntPtr.Zero,outData=IntPtr.Zero,outHeader=IntPtr.Zero;bool outPrepared=false;
        List<string>? cleanup;
        internal Connection(Action<byte[]> onData,Action<string> onError)
        {
            callback=(handle,message,instance,parameter,time)=>
            {
                if(message is not (0x3c4 or 0x3c6))return;
                try{var header=Marshal.PtrToStructure<Header>((IntPtr)parameter);if(header.Recorded==0)return;if(header.Recorded>header.Length){onError(UiText.T("El driver indicó datos fuera del buffer."));return;}var bytes=new byte[header.Recorded];Marshal.Copy(header.Data,bytes,0,bytes.Length);if(message==0x3c6)onError(UiText.T("Driver MIDI: error de recepción SysEx."));onData(bytes);}
                catch(Exception e){onError(e.Message);}
            };
        }
        internal void Start(uint inputId,uint outputId)
        {
            Check(midiInOpen(out input,inputId,callback,UIntPtr.Zero,0x30000),UiText.T("Abrir entrada"));
            for(int n=0;n<32;n++)
            {
                IntPtr data=Marshal.AllocHGlobal(16384),header=Marshal.AllocHGlobal((int)HeaderSize);buffers.Add((data,header,false));
                Marshal.StructureToPtr(new Header{Data=data,Length=16384,ReservedArray=new UIntPtr[8]},header,false);
                Check(midiInPrepareHeader(input,header,HeaderSize),UiText.T("Preparar recepción"));buffers[^1]=(data,header,true);Check(midiInAddBuffer(input,header,HeaderSize),UiText.T("Encolar recepción"));
            }
            Check(midiInStart(input),UiText.T("Iniciar recepción"));Check(midiOutOpen(out output,outputId,UIntPtr.Zero,UIntPtr.Zero,0),UiText.T("Abrir salida"));
        }
        public void SendSysEx(byte[] frame)
        {
            outData=Marshal.AllocHGlobal(frame.Length);Marshal.Copy(frame,0,outData,frame.Length);outHeader=Marshal.AllocHGlobal((int)HeaderSize);
            Marshal.StructureToPtr(new Header{Data=outData,Length=(uint)frame.Length,ReservedArray=new UIntPtr[8]},outHeader,false);
            Check(midiOutPrepareHeader(output,outHeader,HeaderSize),UiText.T("Preparar mensaje"));outPrepared=true;Check(midiOutLongMsg(output,outHeader,HeaderSize),UiText.T("Enviar mensaje"));
            var tx=Stopwatch.StartNew();while((Marshal.PtrToStructure<Header>(outHeader).Flags&1)==0&&tx.ElapsedMilliseconds<3000)Thread.Sleep(2);
            if((Marshal.PtrToStructure<Header>(outHeader).Flags&1)==0)throw new IOException(UiText.T("El driver no confirmó el envío."));
            Check(midiOutUnprepareHeader(output,outHeader,HeaderSize),UiText.T("Liberar envío"));outPrepared=false;Marshal.FreeHGlobal(outHeader);Marshal.FreeHGlobal(outData);outHeader=outData=IntPtr.Zero;
        }
        public IReadOnlyList<string> Close()
        {
            if(cleanup!=null)return cleanup;
            cleanup=new List<string>();
            void Note(string operation,uint result){if(result!=0)cleanup.Add($"{operation}: {result}");}
            if(input!=IntPtr.Zero){Note("stop input",midiInStop(input));Note("return input buffers",midiInReset(input));}
            foreach(var buffer in buffers)
            {
                uint result=buffer.Prepared?midiInUnprepareHeader(input,buffer.Header,HeaderSize):0;
                if(result==0){Marshal.FreeHGlobal(buffer.Header);Marshal.FreeHGlobal(buffer.Data);}else{Note("release input buffer",result);Quarantine.Add(buffer);Quarantine.Add(callback);}
            }
            if(input!=IntPtr.Zero){uint result=midiInClose(input);Note("close input",result);if(result!=0)Quarantine.Add(callback);}
            uint outResult=outPrepared?midiOutUnprepareHeader(output,outHeader,HeaderSize):0;
            if(outResult==0){if(outHeader!=IntPtr.Zero)Marshal.FreeHGlobal(outHeader);if(outData!=IntPtr.Zero)Marshal.FreeHGlobal(outData);}else{Note("release output buffer",outResult);Quarantine.Add((outData,outHeader));}
            if(output!=IntPtr.Zero)Note("close output",midiOutClose(output));
            GC.KeepAlive(callback);
            return cleanup;
        }
    }
}
