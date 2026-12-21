using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Listen only. No application callback is on the path to the foreground game.
// No NOLEGACY, interception, or changes to another application's registration.
internal sealed class KeyboardSource : NativeWindow, IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Registration { public ushort page,usage; public uint flags; public IntPtr target; }
    [StructLayout(LayoutKind.Sequential)]
    struct Header { public uint type,size; public IntPtr device,param; }
    [StructLayout(LayoutKind.Sequential)]
    struct Packet {
        public Header header;
        public ushort scan,flags,reserved,key;
        public uint message,extra;
    }
    [DllImport("user32.dll",SetLastError=true)]
    static extern bool RegisterRawInputDevices(ref Registration device,uint count,uint bytes);
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint GetRawInputData(IntPtr handle,uint cmd,out Packet packet,ref uint bytes,uint headerSize);
    [DllImport("user32.dll",CharSet=CharSet.Unicode,SetLastError=true)]
    static extern uint GetRawInputDeviceInfo(IntPtr device,uint cmd,StringBuilder name,ref uint size);
    static readonly uint headerBytes=(uint)Marshal.SizeOf(typeof(Header));
    static readonly uint packetBytes=(uint)Marshal.SizeOf(typeof(Packet));
    readonly Dictionary<IntPtr,int> sources=new Dictionary<IntPtr,int>();
    readonly Action<IntPtr,int,int,bool> onKey;
    readonly Action<IntPtr> onLost;
    readonly Action<int> report;
    bool registered;

    internal KeyboardSource(Action<IntPtr,int,int,bool> key,Action<IntPtr> lost,Action<int> echo=null)
    {
        onKey=key; onLost=lost; report=echo;
        CreateHandle(new CreateParams { Parent=new IntPtr(-3), Caption="KeyTap.Source" });
        var reg=new Registration{page=1,usage=6,flags=0x100|0x2000,target=Handle};
        registered=RegisterRawInputDevices(ref reg,1,(uint)Marshal.SizeOf(typeof(Registration)));
        if(!registered){DestroyHandle();throw new InvalidOperationException("Raw keyboard registration");}
    }
    internal static bool Supported(string name)
    {
        if(string.IsNullOrEmpty(name)) return false;
        // Known USB/Bluetooth keyboard paths only. In particular, HIDMaestro
        // (HID#HIDCLASS), ROOT devices and anonymous synthetic input are excluded.
        return name.StartsWith(@"\\?\HID#VID_",StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith(@"\\?\HID#{00001124-",StringComparison.OrdinalIgnoreCase) ||
               name.StartsWith(@"\\?\ACPI#PNP0303#",StringComparison.OrdinalIgnoreCase);
    }
    int Kind(IntPtr device)
    {
        if(device==IntPtr.Zero) return 0;
        int allow;
        if(sources.TryGetValue(device,out allow)) return allow;
        uint length=1024;
        var name=new StringBuilder((int)length);
        uint n=GetRawInputDeviceInfo(device,0x20000007,name,ref length);
        if(n==0 || n==uint.MaxValue) return 0;
        string path=name.ToString();
        return sources[device]=Supported(path)?1:
            path.StartsWith(@"\\?\HID#HIDCLASS#",StringComparison.OrdinalIgnoreCase)?2:0;
    }
    internal static bool Movement(int key)
    {
        return key=='W' || key=='A' || key=='S' || key=='D';
    }
    internal static int Normalize(int vk,int scan,int flags)
    {
        // Raw keyboard reports can use generic modifier VKs.
        if(vk==16) return (scan & 0x7f)==0x36 ? 161 : 160;
        if(vk==17) return (flags&2)!=0 ? 163 : 162;
        if(vk==18) return (flags&2)!=0 ? 165 : 164;
        return vk;
    }
    internal void Route(IntPtr device,int source,int key,int scan,int flags)
    {
        bool up=(flags&1)!=0;
        if(source==2){
            if(report!=null && !up && key>0 && key<255) report(key);
            return;
        }
        if(source!=1 || device==IntPtr.Zero)return;
        if(scan==255){onLost(device);return;}
        if(key<=0 || key>=255 || Movement(key))return;
        onKey(device,Normalize(key,scan,flags),scan,up);
    }

    protected override void WndProc(ref Message m)
    {
        try{
            if(registered && m.Msg==0xfe){
                sources.Remove(m.LParam);
                if(m.WParam.ToInt32()==2) onLost(m.LParam);
            }
            if(registered && m.Msg==0xff){
                Packet p;
                uint bytes=packetBytes;
                uint n=GetRawInputData(m.LParam,0x10000003,out p,ref bytes,headerBytes);
                if(n!=packetBytes || p.header.type!=1){onLost(IntPtr.Zero);return;}
                Route(p.header.device,Kind(p.header.device),p.key,p.scan,p.flags);
            }
        }catch(Exception){onLost(IntPtr.Zero);}
        finally{base.WndProc(ref m);}
    }
    public void Dispose()
    {
        if(!registered)return;
        registered=false;
        var reg=new Registration{page=1,usage=6,flags=1,target=IntPtr.Zero};
        RegisterRawInputDevices(ref reg,1,(uint)Marshal.SizeOf(typeof(Registration)));
        DestroyHandle();
    }
}
