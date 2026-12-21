using System;
using System.Reflection;
using System.Windows.Forms;
using KeyInput;

partial class KeyTap
{
    static void RunStable(string dir)
    {
        using(var f=new KeyTap(dir,true))f.StableCases();
        CheckCadence();
    }

    void StableCases()
    {
        enabled=desktopReady=watchingGame=true;
        sound=false;
        var plan=new Profile("stable");
        plan.Keys.UnionWith(new[]{82,192,84,49});plan.Auto.Add(84);
        var b=new Bindings{Plans=new[]{plan},Power=Keys.F8,Next=Keys.F9,Interval=10,GameOnly=true};
        ApplyBindings(b,false);
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        Action<long> focus=t=>{
            typeof(TextFocus).GetField("blocked",flags).SetValue(textFocus,false);
            typeof(TextFocus).GetField("validUntil",flags).SetValue(textFocus,t);
        };
        int presses=0;
        repeat.SendEdge=(code,d)=>{if(d)presses++;return true;};
        IntPtr keyboard=(IntPtr)33;
        Action<int,long> down=(k,t)=>{
            VerifyRelease(owners.Down(keyboard,k) && physical.Add(k),"make");
            StartSkill(k,k==192?41:k==84?20:19,Keys.None,t);
        };
        Action<int> up=k=>DeviceKey(keyboard,k,19,true);
        Action<long> auto=t=>{down(84,t);up(84);};
        for(int i=0;i<1000;i++){
            long t=clock.ElapsedMilliseconds+1000;
            focus(long.MaxValue);lastClosedIme=t;imeExpires=t+160;
            auto(t);down(82,t);
            focus(clock.ElapsedMilliseconds);
            SuspendPulses(t+1,"wait-focus");
            // Simulate expiry just before the incoming make.
            typeof(TextFocus).GetField("lastSafeUntil",flags).SetValue(textFocus,t);
            if(i%2==0)up(82);
            down(192,t+2);
            if(i%2!=0)up(82);
            VerifyRelease(physical.Armed(192)&&!repeat.Active,"hold transferred");
            bool released=i%3==0;
            if(released)up(192);
            focus(long.MaxValue);lastClosedIme=t+14;RestoreManualHold(t+15);
            VerifyRelease(repeat.Running(84) && repeat.Holding(192)!=released && !repeat.Holding(82),"14ms transfer");
            DeviceLost((IntPtr)999);
            VerifyRelease(repeat.Running(84) && repeat.Holding(192)!=released,"unrelated unplug");
            foreach(int m in new[]{160,162,164}){
                physical.Add(m);UpdateModifiers(t+16);
                VerifyRelease(!repeat.Running(84)&&autoIntent.Count==1,"no chord on auto");
                physical.Remove(m);UpdateModifiers(t+17);
                VerifyRelease(repeat.Running(84),"resume parked");
            }
            if(!released)up(192);
            if(i%2==0)DeviceLost(keyboard);
            else auto(t+20);
            VerifyRelease(!repeat.Active && autoIntent.Count==0,"end session");
        }
        Console.WriteLine("1000 focus handoffs, release, auto/modifier and device isolation PASS");
        long now=clock.ElapsedMilliseconds;
        foreach(int gap in new[]{149,150,200,310}){
            auto(now);
            repeat.Tick(now+5,Keys.None,true);repeat.Tick(now+10,Keys.None,true);
            int mark=presses;
            repeat.Tick(now+15+gap,Keys.None,true);
            VerifyRelease(repeat.Running(84)&&presses==mark,"overdue up");
            repeat.Tick(now+20+gap,Keys.None,true);
            VerifyRelease(presses==mark+1,"one down without catch up");
            auto(now+25+gap);now+=1000;
        }
        Console.WriteLine("149/150/200/310 ms late edges without catch-up PASS");
        now=clock.ElapsedMilliseconds;
        var fake=FakeKeyboard();
        AttachChannel(new KeyOutputRouter(fake,null));CheckChannel();
        auto(now);down(82,now);
        Reconnect("fixture",now);
        VerifyRelease(!repeat.Active && autoIntent.Count==1 && retiring.Join(1500),"recovering");
        up(82);
        createRouter=()=>new KeyOutputRouter(FakeKeyboard(),null);
        OpenIfNeeded(nextRetry,true);CheckChannel();
        lastProbeStep=lastClosedIme=now+1800;RestoreManualHold(now+1801);
        VerifyRelease(repeat.Running(84)&&!repeat.Holding(82),"auto reconnect only");
        Reconnect("fixture",now+1802);auto(now+1803);
        VerifyRelease(autoIntent.Count==0 && !waitingForProbe && retiring.Join(1500),"offline cancel");
        OpenIfNeeded(nextRetry,true);CheckChannel();
        VerifyRelease(!repeat.Active,"no stale auto");
        output.Dispose();output=null;
        Console.WriteLine("Auto reconnect, offline release and explicit stop PASS");
    }
    static void CheckCadence()
    {
        var samples=new Cadence();
        samples.Down(49,0);samples.Down(49,10);samples.End(49);samples.Down(49,500);
        VerifyRelease(samples.Take()=="cadence samples=1 mean-us=10000 p95-ms=10 max-ms=10","cadence");
        Console.WriteLine("Anonymous per-stroke timing PASS");
    }
}
