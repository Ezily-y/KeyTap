using System;
using System.Collections.Concurrent;
using KeyInput;

internal sealed partial class QueueView
{
    internal QueueView(IKeyOutput device,BlockingCollection<string> simulated)
    {
        Primary=device;queue=simulated;
    }
}

partial class KeyTap
{
    static FakeOutput FakeKeyboard()
    {
        return new FakeOutput{Name="virtual-keyboard",Capabilities=KeyCapabilities.Keyboard};
    }

    static void CheckAdaptive(string dir)
    {
        for(int k=1;k<=255;k++){
            bool movement="WASD".IndexOf((char)k)>=0;
            VerifyRelease(KeyboardSource.Movement(k)==movement && (!movement || !CanRepeat(k)), "movement exclusion");
        }
        Console.WriteLine("WASD raw input exclusion PASS");
        var rate=new PulseGate();
        rate.Sample(8,10);
        VerifyRelease(!rate.Ready(49,11) && rate.Floor>2 && rate.Peak==8,"queue gate");
        rate.Sample(4,35);
        VerifyRelease(!rate.Ready(50,36) && rate.Floor>=5,"hysteresis");
        rate.Sample(2,40);
        VerifyRelease(rate.Ready(49,40),"queue drained");
        rate.Sent(49,40);
        rate.Report(49,47);
        VerifyRelease(rate.PeakDelay==7 && rate.Reported==1,"feedback lag");
        for(int i=50;i<=8000;i+=100)rate.Sample(0,i);
        VerifyRelease(rate.Floor==0,"return to configured cadence");
        rate.Sample(8,8010);
        VerifyRelease(!rate.Stalled(9009) && rate.Stalled(9010),"stall watchdog");
        var r=new Repeat{Interval=2,CanPress=rate.Ready};
        int presses=0,releases=0;
        r.SendEdge=(k,down)=>{if(down)presses++;else releases++;return true;};
        r.Keys.UnionWith(new[]{49,50});
        r.Press(49,49,9010);r.Press(50,50,9010);
        r.Tick(9011);r.Tick(9012);
        VerifyRelease(releases==2 && presses==0 && r.Active,"throttle releases before presses");
        rate.Sample(0,9013);r.Tick(9013);
        VerifyRelease(presses==2,"resume");
        rate.Sample(8,9014);
        VerifyRelease(r.Release(49) && r.Holding(50) && releases==3,"priority release during throttle");

        using(var app=new KeyTap(dir,true))
        using(var q=new BlockingCollection<string>(256)){
            var p=FakeKeyboard();
            app.enabled=true;app.watchingGame=true;
            app.AttachChannel(new KeyOutputRouter(p,null));
            app.queueView=new QueueView(p,q);
            app.CheckChannel();
            app.repeat.Keys.UnionWith(new[]{49,50,51});
            app.repeat.SendEdge=(c,d)=>true;
            app.physical.Add(49);app.physical.Add(50);
            app.BeginHold(49,49,0,0);app.BeginHold(50,50,0,0);
            q.Add("pending");
            app.ReleaseDeviceKey(49);
            VerifyRelease(app.QueueDepth==1 && app.pressure.Flushes==1 && p.Calls.Contains("release") &&
                !app.repeat.Holding(49) && app.repeat.Holding(50),"backlog flush keeps other keys");
            app.repeat.ToggleAuto(51,51,1);
            app.lastTick=app.clock.ElapsedMilliseconds;
            p.Available=false;
            app.CheckChannel();
            VerifyRelease(app.reconnecting && app.enabled && app.waitingForProbe && !app.repeat.Active &&
                app.physical.Armed(50) && app.retiring.Join(1500),"disconnect releases and preserves manual hold");
            var newDevice=FakeKeyboard();
            newDevice.State=KeyOutputState.Starting;
            app.createRouter=()=>new KeyOutputRouter(newDevice,null);
            app.OpenIfNeeded(app.nextRetry-1,true);
            VerifyRelease(app.output==null,"respect reconnect backoff");
            app.OpenIfNeeded(app.nextRetry,false);
            VerifyRelease(app.output==null,"no reconnect in background");
            app.OpenIfNeeded(app.nextRetry,true);
            app.CheckChannel();
            VerifyRelease(app.reconnecting && !app.repeat.Active,"no fallback output on reconnect");
            newDevice.State=KeyOutputState.Ready;
            app.CheckChannel();
            app.RestoreManualHold(app.lastProbeStep+100);
            VerifyRelease(!app.reconnecting && app.repeat.Holding(50) && !app.repeat.Running(51),"manual only resumes");
            newDevice.Available=false;
            app.CheckChannel();
            app.ReleaseDeviceKey(50);
            VerifyRelease(!app.waitingForProbe && !app.physical.HasManual && app.retiring.Join(1500),"release while offline");
            app.createRouter=()=>new KeyOutputRouter(FakeKeyboard(),null);
            app.OpenIfNeeded(app.nextRetry,true);
            app.CheckChannel();
            VerifyRelease(!app.reconnecting && !app.repeat.Active,"no restart after release");
            app.Reconnect("test",app.clock.ElapsedMilliseconds);
            VerifyRelease(app.retiring.Join(1500),"retired");
            app.OpenIfNeeded(app.nextRetry,true);
            app.Reconnect("test",app.clock.ElapsedMilliseconds);
            VerifyRelease(app.retiring.Join(1500) && app.failed && !app.enabled && !app.reconnecting,"retry limit");
        }
        Console.WriteLine("Adaptive pacing, priority release, queue pressure, reconnect, keyup offline, retry cap PASS");
    }
}
