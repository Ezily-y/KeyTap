using System;
using System.Windows.Forms;

partial class KeyTap
{
    // Called on the isolated input loop. No hooks, driver, or game output.
    void VerifyHoldRecovery()
    {
        var send=repeat.SendEdge;
        int gap=repeat.Interval;
        int ups=0,downs=0;
        repeat.SendEdge=(code,down)=>{if(down)downs++;else ups++;return true;};
        repeat.Interval=8;
        repeat.Reset();
        BeginHold(50,50,0,Keys.None);
        repeat.Tick(4);
        repeat.Tick(8);
        ExpectBridge(downs==1 && ups==1);
        long t=10;
        for(int i=0;i<1000;i++){
            SuspendPulses(t,"wait-ime");
            ExpectBridge(!repeat.Active && waitingForProbe && physical.Armed(50) && ups==downs+1);
            int before=downs;
            t+=45+i%300;
            RestoreManualHold(t);
            ExpectBridge(repeat.Holding(50) && repeat.Tick(t) && downs==before+1);
            ExpectBridge(repeat.Tick(t+1) && downs==before+1);
            t+=2;
        }

        SuspendPulses(t,"wait-focus");
        for(int n=0;n<80;n++){
            t+=75;
            ExpectBridge(CanKeepHold(t));
            lastProbeStep=t;
        }
        RestoreManualHold(t);
        ExpectBridge(repeat.Active && repeat.Tick(t));
        SuspendPulses(t,"wait-focus");
        EndPhysicalKey(50);
        ExpectBridge(!waitingForProbe && !physical.Armed(50));
        RestoreManualHold(t+5);
        ExpectBridge(!repeat.Active);

        physical.Add(50);
        foreach(Action cancel in new Action[]{
            ()=>EndPhysicalKey(50), ()=>StopRepeating(), ()=>InvalidateProbes(),
            ()=>ObserveLogin(true), ()=>imePause.Sample(true), ()=>estimate.Open=true,
            ()=>pointerEdit=true, ()=>enabled=false, ()=>menu=true, ()=>edit=true,
            ()=>t+=351
        }){
            BeginHold(50,50,t,Keys.None);
            SuspendPulses(t,"wait-focus");
            cancel();
            RestoreManualHold(t+1);
            ExpectBridge(!repeat.Active && !waitingForProbe && !physical.HasManual);
            physical.Add(50);
            loginLocked=pointerEdit=edit=menu=false;
            estimate.Reset(); imePause.Reset(); enabled=true;
        }

        repeat.ToggleAuto(50,50,t);
        SuspendPulses(t,"wait-ime");
        ExpectBridge(!waitingForProbe && !physical.HasManual && !repeat.Active);
        repeat.Keys.Add(49);
        physical.Add(49);
        BeginHold(49,49,t,Keys.None);
        BeginHold(50,50,t,Keys.None);
        SuspendPulses(t,"wait-ime");
        ExpectBridge(!repeat.Active && physical.Armed(49) && physical.Armed(50));
        EndPhysicalKey(49);
        physical.Add(164);
        ExpectBridge(UpdateModifiers(t));
        RestoreManualHold(t+100);
        ExpectBridge(repeat.Holding(50) && !repeat.Holding(49) && repeat.HasChord);
        EndPhysicalKey(164);
        ExpectBridge(UpdateModifiers(t+101) && !repeat.HasChord && repeat.Holding(50));
        repeat.Reset();
        ExpectBridge(physical.Armed(50) && !physical.Add(50));
        RecoverMissingSchedule(t+102);
        ExpectBridge(waitingForProbe);
        RestoreManualHold(t+103);
        ExpectBridge(repeat.Holding(50));
        StopRepeating();
        ExpectBridge(!physical.Add(50) && !physical.HasManual);
        repeat.Keys.Remove(49);
        // The device break must retire its own hold even during a pause.
        EndPhysicalKey(50);
        repeat.Interval=2;
        for(int phase=0;phase<4;phase++){
            var source=(IntPtr)65715;
            ExpectBridge(owners.Down(source,50) && physical.Add(50));
            BeginHold(50,50,t,Keys.None);
            repeat.Tick(t+1);repeat.Tick(t+2);
            if(phase==1)SuspendPulses(t+3,"wait-ime");
            if(phase==2)repeat.Tick(t+3);
            VirtualReport(50);
            DeviceKey((IntPtr)65719,50,3,true);
            ExpectBridge(physical.Armed(50));
            if(phase==3)DeviceLost(source);
            else DeviceKey(source,50,3,true);
            int accepted=downs;
            VirtualReport(50);
            repeat.Tick(t+50);
            ExpectBridge(!repeat.Active && !waitingForProbe && !physical.HasManual && !owners.Has(50) && accepted==downs);
            t+=100;
        }
        physical.Add(50);
        repeat.SendEdge=send;
        repeat.Interval=gap;
        BeginHold(50,50,0,Keys.None);
        Console.WriteLine("Independent physical state: 1000 gaps at 8 ms, extended probe, schedule reset, keyup, modifier and hard-stop PASS");
    }
}
