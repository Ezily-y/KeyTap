using System;
using System.Reflection;
using System.Windows.Forms;

partial class KeyTap
{
    static void RawRegression(string dir)
    {
        VerifyRelease(KeyboardSource.Normalize(16,42,0)==160 && KeyboardSource.Normalize(16,54,1)==161 &&
            KeyboardSource.Normalize(17,29,0)==162 && KeyboardSource.Normalize(17,29,3)==163 &&
            KeyboardSource.Normalize(18,56,0)==164 && KeyboardSource.Normalize(18,56,2)==165 &&
            KeyboardSource.Normalize(192,41,1)==192,"raw modifiers");
        using(var app=new KeyTap(dir,true))app.CheckRawModes();
        RunStable(dir);
        Console.WriteLine("Raw routing: 2000 auto toggles, duplicate makes, stale IME, pause, focus, device loss and shortcuts PASS");
    }
    void CheckRawModes()
    {
        enabled=desktopReady=watchingGame=true;
        sound=false;
        var plan=new Profile("Raw");
        plan.Keys.UnionWith(new[]{82,192,84,49});plan.Auto.Add(84);
        ApplyBindings(new Bindings{Plans=new[]{plan},Power=Keys.F8,Next=Keys.F9,Interval=2,GameOnly=true},false);
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        typeof(TextFocus).GetField("blocked",flags).SetValue(textFocus,false);
        typeof(TextFocus).GetField("validUntil",flags).SetValue(textFocus,long.MaxValue);
        int count=0;
        repeat.SendEdge=(c,d)=>{VerifyRelease(!KeyboardSource.Movement(c>>16),"never output movement");if(d)count++;return true;};
        IntPtr device=(IntPtr)123;
        for(int n=0;n<1000;n++){
            long t=1000L*n+100;
            int before=count;
            VerifyRelease(owners.Down(device,84) && physical.Add(84),"auto make");
            StartSkill(84,20,Keys.None,t);
            for(int j=0;j<4;j++)DeviceKey(device,84,20,false);
            DeviceKey((IntPtr)321,84,20,true);
            VerifyRelease(owners.Has(84)&&repeat.Running(84),"duplicate/other break");
            repeat.Tick(t);VerifyRelease(count==before,"no instant extra auto down");
            DeviceKey(device,84,20,true);
            repeat.Tick(t+1);repeat.Tick(t+2);VerifyRelease(count==before+1,"auto continues after break");
            lastClosedIme=t;imeError=1;
            SuspendPulses(t+4,"wait-ime");
            VerifyRelease(!repeat.Active && waitingForProbe && autoIntent.ContainsKey(84),"IME wait");
            bool cancel=n%2==0;
            if(cancel)StartSkill(84,20,Keys.None,t+5);
            imeError=0;lastClosedIme=t+6;
            if(waitingForProbe)RestoreManualHold(t+7);
            VerifyRelease(repeat.Running(84)==!cancel && autoIntent.Count==(cancel?0:1),"correct toggle after timeout");
            if(!cancel)StartSkill(84,20,Keys.None,t+8);
            VerifyRelease(!repeat.Active && !waitingForProbe,"toggle stop");
        }
        for(int x=0;x<6;x++){
            lastClosedIme=500;
            StartSkill(84,20,Keys.None,502);
            SuspendPulses(505,"wait-ime");
            if(x==0)StopRepeating(false);
            if(x==1)imePause.Sample(true);
            if(x==2)loginLocked=true;
            if(x==3)focusEpoch++;
            if(x==4)DeviceLost(IntPtr.Zero);
            if(x==5)pointerEdit=true;
            lastClosedIme=520;
            if(waitingForProbe)RestoreManualHold(525);
            VerifyRelease(!repeat.Active && !waitingForProbe && autoIntent.Count==0,"no protected restart");
            loginLocked=pointerEdit=false;imePause.Reset();
        }
        imeError=0;lastClosedIme=1;
        StartSkill(84,20,Keys.None,2);SuspendPulses(4,"wait-ime");
        lastProbeStep=330;lastClosedIme=370;RestoreManualHold(380);
        VerifyRelease(!repeat.Active && autoIntent.Count==0,"bounded auto holdover");
        VerifyRelease(RunRawShortcut(119,Keys.None,true) && !enabled,"pause");
        VerifyRelease(RunRawShortcut(119,Keys.None,false) && enabled,"resume");
        bindings.Power=Keys.Control|Keys.R;
        VerifyRelease(!RunRawShortcut(82,Keys.Control,true) && enabled,"protect printable shortcut");
        VerifyRelease(RunRawShortcut(82,Keys.Control,false)&&!enabled,"custom shortcut");
    }
}
