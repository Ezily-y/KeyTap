using System;
using System.Reflection;
using System.Windows.Forms;
using System.Threading;
using System.Diagnostics;

partial class KeyTap
{
    sealed class SlowImeStub : NativeWindow
    {
        protected override void WndProc(ref Message m)
        {
            if(m.Msg==0x283) { Thread.Sleep(24);m.Result=(IntPtr)1;return; }
            if(m.Msg==0x10){DestroyHandle();Application.ExitThread();return;}
            base.WndProc(ref m);
        }
    }

    [System.Runtime.InteropServices.DllImport("user32.dll",EntryPoint="PostMessageW")]
    static extern bool CloseStub(IntPtr w,int msg,IntPtr a,IntPtr b);
    static void CheckSwitches(string dir)
    {
        using(var app=new KeyTap(dir,true))app.SimulateSwitches();
        using(var ready=new ManualResetEvent(false)){
            var window=new SlowImeStub();
            var th=new Thread(new ThreadStart(delegate{
                window.CreateHandle(new CreateParams{Parent=new IntPtr(-3)});
                ready.Set();
                Application.Run();
            })){IsBackground=true};
            th.SetApartmentState(ApartmentState.STA);
            th.Start();
            VerifyRelease(ready.WaitOne(2000),"ime stub ready");
            int error;
            QueryIme(window.Handle,out error,15);
            Console.WriteLine("15 ms timeout on 24 ms simulated reply: error={0}",error);
            Thread.Sleep(35);
            var w=Stopwatch.StartNew();
            bool open=QueryIme(window.Handle,out error,GameImeTimeout);
            Console.WriteLine("IME worker 24ms reply: open={0} error={1} elapsed={2}",open,error,w.ElapsedMilliseconds);
            VerifyRelease(open && error==0,"slow game message");
            CloseStub(window.Handle,0x10,IntPtr.Zero,IntPtr.Zero);
            VerifyRelease(th.Join(1500),"stub shutdown");
        }
        Console.WriteLine("R/backtick handoff, IME timeout, release, focus guards and movement PASS");
    }

    void SimulateSwitches()
    {
        enabled=desktopReady=watchingGame=true;
        lastClosedIme=0;
        var f=BindingFlags.NonPublic|BindingFlags.Instance;
        typeof(TextFocus).GetField("blocked",f).SetValue(textFocus,false);
        typeof(TextFocus).GetField("validUntil",f).SetValue(textFocus,long.MaxValue);
        repeat.Keys.Clear();repeat.Keys.UnionWith(new int[]{82,192});
        var times=new long[2400];
        int downs=0,last=0;
        repeat.SendEdge=(c,d)=>{if(d){downs++;last=c>>16;}return true;};
        IntPtr dev=(IntPtr)33;
        for(int i=0;i<2400;i++){
            int a=i%2==0?82:192, b=a==82?192:82;
            long t=1000L*i+1;
            repeat.Interval=i%3==0?2:10;
            imeError=0;
            lastClosedIme=t;
            VerifyRelease(owners.Down(dev,a)&&physical.Add(a),"old down");
            BeginHold(a,(a<<16)|1,t,Keys.None);
            repeat.Tick(t+5);
            repeat.Tick(t+10);
            imeError=1;
            if((i%4)<2)SuspendPulses(t+13,"wait-ime");
            if(i%5==0)DeviceKey(dev,a,1,true);
            VerifyRelease(owners.Down(dev,b)&&physical.Add(b),"new down");
            VerifyRelease(DeferDuringIme(b,2,t+15) && !repeat.Active && waitingForProbe,"new make during gap");
            long started=Stopwatch.GetTimestamp();
            foreach(int m in "WASD"){
                DeviceKey(dev,m,1,false); DeviceKey(dev,m,1,true);
                VerifyRelease(!owners.Has(m) && !physical.Armed(m),"move");
            }
            times[i]=Stopwatch.GetTimestamp()-started;
            DeviceKey(dev,a,1,true);
            int before=downs;
            if(i%7==0)DeviceKey(dev,b,2,true);
            imeError=0;
            if(waitingForProbe)RestoreManualHold(t+37);
            repeat.Tick(t+37);
            VerifyRelease(i%7==0 ? downs==before && !repeat.Active : downs==before+1 && last==b,"only live keys resume");
            DeviceKey(dev,b,2,true);
            VerifyRelease(!repeat.Active && !physical.HasManual && !waitingForProbe,"complete release");
        }
        Array.Sort(times);
        Console.WriteLine("WASD 8 routing checks per switch, p95 {0:F3} us (excludes OS and game)",times[2280]*1000000.0/Stopwatch.Frequency);
        imeError=1;lastClosedIme=100;
        owners.Down(dev,82);physical.Add(82);
        pointerEdit=true;
        VerifyRelease(!DeferDuringIme(82,1,110),"editor");
        pointerEdit=false;loginLocked=true;
        VerifyRelease(!DeferDuringIme(82,1,110),"login");
        loginLocked=false;imePause.Sample(true);
        VerifyRelease(!DeferDuringIme(82,1,110),"IME open");
        imePause.Reset();
        VerifyRelease(!DeferDuringIme(82,1,451),"old sample");
        VerifyRelease(DeferDuringIme(82,1,120),"pending");
        imePause.Sample(true);RestoreManualHold(138);
        VerifyRelease(!physical.HasManual && !repeat.Active,"new input cancels pending");
        DeviceKey(dev,82,1,true);
        waitingForProbe=true;nextPoll=1000;RetryImeSoon(450);waitingForProbe=false;
        VerifyRelease(nextPoll==460 && nextIme==460,"retry before scheduled poll");
    }
}
