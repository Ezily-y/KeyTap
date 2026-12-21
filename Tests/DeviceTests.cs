using System;
using System.Windows.Forms;
using KeyInput;

partial class KeyTap
{
    internal static void CheckSourceEdges()
    {
        VerifyRelease(KeyboardSource.Supported(@"\\?\HID#VID_0B05&PID_1ACE&MI_00&Col01#abc"),"ROG USB path");
        VerifyRelease(!KeyboardSource.Supported(@"\\?\HID#HIDCLASS#abc") &&
            !KeyboardSource.Supported(@"\\?\ROOT#FEIZHI_VIRTUAL_KEYBOARD#abc") &&
            !KeyboardSource.Supported("") && !KeyboardSource.Supported(@"\\?\HID#GVINPUT&Col03#abc"),"exclude synthetic paths");
        using(var source=new KeyboardSource((d,k,s,u)=>{},d=>{}))
            VerifyRelease(source.Handle!=IntPtr.Zero,"registration");
        var gate=new PulseGate();
        var r=new Repeat{Interval=2,CanPress=gate.Ready};
        var owner=new HoldDevices();
        IntPtr a=(IntPtr)65715,b=(IntPtr)65719;
        int downs=0,ups=0;
        long time=0;
        r.Keys.Add(49);
        r.SendEdge=(v,d)=>{if(d){downs++;gate.Sent(49,time);}else ups++;return true;};
        var credits=new SelfKeyGuard(300,()=>time);
        for(int i=0;i<10000;i++){
            time=i*100L;
            VerifyRelease(owner.Down(a,49) && !owner.Down(a,49) && !owner.Up(b,49),"device ownership");
            r.Press(49,49,time);
            r.Tick(++time,Keys.None,true);
            r.Tick(++time,Keys.None,true);
            int before=downs;
            r.Tick(++time,Keys.None,true);
            VerifyRelease(ups==downs+i+1,"up independent of pressure");
            for(int j=0;j<5;j++)r.Tick(++time,Keys.None,true);
            VerifyRelease(r.Holding(49) && downs==before,"no backlog");
            credits.Expect(49,false);
            VerifyRelease(credits.ConsumeHook(49,true),"same-time hook credit");
            if((i&1)==0)gate.Report(49);
            VerifyRelease(owner.Up(a,49) && r.Release(49),"independent device break");
            gate.Report(49);
            r.Tick(time+30,Keys.None,true);
            VerifyRelease(!r.Active && downs==before,"no rearm on late echo");
        }
        VerifyRelease(downs==10000,"pulse count");
        int lost=0;
        owner.Down(a,49);owner.Down(a,50);owner.Down(b,51);
        owner.Lost(a,k=>lost++);
        VerifyRelease(lost==2 && owner.Has(51) && !owner.Has(49),"device disconnect");
        owner.Lost(IntPtr.Zero,k=>lost++);
        VerifyRelease(lost==3 && !owner.Has(51),"raw read failure");
        gate.Sent(49,0);
        VerifyRelease(!gate.Ready(49,23) && gate.Ready(49,24),"lost echo timeout");
        Console.WriteLine("Raw keyboard registration, device isolation, disconnect, 10000 colliding releases at 2 ms and late reports PASS");
    }
}
