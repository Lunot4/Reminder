using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Collections.Generic;
using System.Threading;

sealed class AlarmOutputs : IDisposable {
    [StructLayout(LayoutKind.Sequential,CharSet=CharSet.Unicode)]
    struct Caps {
        public ushort mid,pid;
        public uint version;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst=32)] public string name;
        public uint formats;
        public ushort channels,reserved;
        public uint support;
    }
    [StructLayout(LayoutKind.Sequential,Pack=2)]
    struct Format {
        public ushort tag,channels;
        public uint rate,bytes;
        public ushort align,bits,extra;
    }
    [StructLayout(LayoutKind.Sequential)]
    struct Header {
        public IntPtr data;
        public uint length,recorded;
        public IntPtr user;
        public uint flags,loops;
        public IntPtr next,reserved;
    }
    [DllImport("winmm")] static extern uint waveOutGetNumDevs();
    [DllImport("winmm",CharSet=CharSet.Unicode)] static extern uint waveOutGetDevCapsW(UIntPtr id,out Caps c,uint size);
    [DllImport("winmm")] static extern uint waveOutOpen(out IntPtr h,uint id,ref Format fmt,IntPtr cb,IntPtr instance,uint flags);
    [DllImport("winmm")] static extern uint waveOutPrepareHeader(IntPtr h,IntPtr hdr,uint size);
    [DllImport("winmm")] static extern uint waveOutUnprepareHeader(IntPtr h,IntPtr hdr,uint size);
    [DllImport("winmm")] static extern uint waveOutWrite(IntPtr h,IntPtr hdr,uint size);
    [DllImport("winmm")] static extern uint waveOutPause(IntPtr h);
    [DllImport("winmm")] static extern uint waveOutRestart(IntPtr h);
    [DllImport("winmm")] static extern uint waveOutReset(IntPtr h);
    [DllImport("winmm")] static extern uint waveOutClose(IntPtr h);
    [DllImport("winmm")] static extern uint waveOutGetPosition(IntPtr h,[In,Out] uint[] time,uint size);

    static uint Size=(uint)Marshal.SizeOf(typeof(Header));
    sealed class Output : IDisposable {
        public IntPtr handle,header;
        public string name;
        public bool prepared;
        public void Dispose(){
            if(handle!=IntPtr.Zero){
                waveOutReset(handle);
                if(prepared && waveOutUnprepareHeader(handle,header,Size)!=0) return;
                waveOutClose(handle);handle=IntPtr.Zero;
            }
            if(header!=IntPtr.Zero){Marshal.FreeHGlobal(header);header=IntPtr.Zero;}
        }
    }
    List<Output> outputs=new List<Output>();
    IntPtr buffer;
    static void Check(uint code){if(code!=0)throw new IOException("waveOut "+code);}
    static byte[] ReadPcm(string path,out Format fmt){
        fmt=new Format();
        using(var b=new BinaryReader(File.OpenRead(path))){
            if(b.ReadUInt32()!=0x46464952)throw new InvalidDataException();
            b.ReadUInt32();
            if(b.ReadUInt32()!=0x45564157)throw new InvalidDataException();
            while(b.BaseStream.Position+8<=b.BaseStream.Length){
                uint type=b.ReadUInt32(), len=b.ReadUInt32();
                long end=b.BaseStream.Position+len;
                if(end>b.BaseStream.Length)throw new InvalidDataException();
                if(type==0x20746d66 && len>=16){
                    fmt.tag=b.ReadUInt16();fmt.channels=b.ReadUInt16();fmt.rate=b.ReadUInt32();
                    fmt.bytes=b.ReadUInt32();fmt.align=b.ReadUInt16();fmt.bits=b.ReadUInt16();
                    if(fmt.tag!=1 || fmt.channels<1 || fmt.channels>2 || fmt.bits!=16 ||
                       fmt.rate<8000 || fmt.rate>192000 || fmt.align!=fmt.channels*2 || fmt.bytes!=fmt.rate*fmt.align)
                        throw new InvalidDataException();
                }
                if(type==0x61746164 && fmt.bytes>0 && len>=fmt.align)
                    return b.ReadBytes((int)Math.Min(len-len%fmt.align,fmt.bytes*60));
                b.BaseStream.Position=end+(len%2);
            }
        }
        throw new InvalidDataException();
    }
    public bool Play(string path,bool silent=false){
        Format fmt;
        byte[] pcm;
        try{pcm=ReadPcm(path,out fmt);}catch(IOException){return false;}catch(InvalidDataException){return false;}
        if(silent)pcm=new byte[fmt.bytes*2];
        buffer=Marshal.AllocHGlobal(pcm.Length);
        Marshal.Copy(pcm,0,buffer,pcm.Length);
        string settings=Path.Combine(AppDomain.CurrentDomain.BaseDirectory,"outputs.txt");
        string[] targets=File.Exists(settings)?File.ReadAllLines(settings):new string[0];
        for(uint i=0;i<waveOutGetNumDevs();i++){
            Caps caps;
            if(waveOutGetDevCapsW((UIntPtr)i,out caps,(uint)Marshal.SizeOf(typeof(Caps)))!=0)continue;
            if(silent)Console.WriteLine("Device: "+caps.name);
            if(!Array.Exists(targets, s => !String.IsNullOrWhiteSpace(s) &&
                caps.name.IndexOf(s.Trim(),StringComparison.OrdinalIgnoreCase)>=0))continue;
            var o=new Output{name=caps.name};
            try{
                Check(waveOutOpen(out o.handle,i,ref fmt,IntPtr.Zero,IntPtr.Zero,0));
                Check(waveOutPause(o.handle));
                o.header=Marshal.AllocHGlobal((int)Size);
                Marshal.StructureToPtr(new Header{data=buffer,length=(uint)pcm.Length,flags=12,loops=uint.MaxValue},o.header,false);
                Check(waveOutPrepareHeader(o.handle,o.header,Size));
                o.prepared=true;
                Check(waveOutWrite(o.handle,o.header,Size));
                outputs.Add(o);
            }catch(IOException e){if(silent)Console.WriteLine(o.name+" "+e.Message);o.Dispose();}
        }
        foreach(var o in outputs.ToArray()){
            if(waveOutRestart(o.handle)!=0){o.Dispose();outputs.Remove(o);}
        }
        if(silent){
            for(int pass=0;pass<3;pass++){
            Thread.Sleep(1500);
            foreach(var o in outputs){
                uint[] t={1,0,0};
                Check(waveOutGetPosition(o.handle,t,12));
                Console.WriteLine(o.name+" position="+t[1]+" unit="+t[0]);
                if(pass==2 && t[1]==0)return false;
            }
            }
        }
        return outputs.Count>0 || (silent && targets.Length==0);
    }
    public void Dispose(){
        bool safe=true;
        foreach(var o in outputs){o.Dispose();safe &= o.handle==IntPtr.Zero;}
        outputs.Clear();
        if(safe && buffer!=IntPtr.Zero)Marshal.FreeHGlobal(buffer);
        buffer=IntPtr.Zero;
    }
}

