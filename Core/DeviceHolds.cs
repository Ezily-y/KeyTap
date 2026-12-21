using System;
using System.Windows.Forms;

// A hold belongs to the device that started it. Repeated makes are ignored.
internal sealed class HoldDevices
{
    readonly IntPtr[] device=new IntPtr[256];
    internal bool Has(int k) { return (uint)k<256 && device[k]!=IntPtr.Zero; }
    internal IntPtr Source(int k) { return Has(k)?device[k]:IntPtr.Zero; }
    internal bool OwnsModifier(IntPtr source)
    {
        if(source==IntPtr.Zero)return false;
        for(int i=160;i<=165;i++)if(device[i]==source)return true;
        return false;
    }
    internal bool Down(IntPtr source,int k)
    {
        if(source==IntPtr.Zero || (uint)k>=256 || Has(k))return false;
        device[k]=source;
        return true;
    }
    internal bool Up(IntPtr source,int k)
    {
        if(!Has(k) || device[k]!=source)return false;
        device[k]=IntPtr.Zero;
        return true;
    }
    internal void Lost(IntPtr source,Action<int> release)
    {
        for(int k=0;k<256;k++){
            if(!Has(k) || (source!=IntPtr.Zero && source!=device[k])) continue;
            device[k]=IntPtr.Zero;
            release(k);
        }
    }
}

partial class KeyTap
{
    KeyboardSource sourceWindow;
    readonly HoldDevices owners=new HoldDevices();

    bool OpenKeyboardSource()
    {
        if(sourceWindow!=null)return true;
        try{
            sourceWindow=new KeyboardSource(DeviceKey,DeviceLost,VirtualReport);
            TraceEvent("source-ready");
            return true;
        }catch(Exception){
            TraceEvent("source-unavailable");
            return false;
        }
    }

    void DeviceLost(IntPtr device)
    {
        TraceEvent(device==IntPtr.Zero ? "source-read-error" : "device-removed");
        if(device==IntPtr.Zero) StopRepeating(false,"source-error");
        else {
            // Only retire toggles owned by the removed device.
            bool flush=false;
            for(int k=1;k<255;k++)if(autoOwners[k]==device && autoIntent.Remove(k)){
                autoOwners[k]=IntPtr.Zero;
                cadence.End(k);
                if(repeat.Running(k)){
                    flush=true;
                    if(!repeat.ToggleAuto(k,0,clock.ElapsedMilliseconds)) { Fail(); break; }
                }
                TraceEvent("auto-device-lost");
            }
            if(flush)PrioritizeRelease(clock.ElapsedMilliseconds);
            if(owners.OwnsModifier(device)) StopRepeating(false,"modifier-device-loss");
        }
        owners.Lost(device,ReleaseDeviceKey);
        if(!physical.HasManual && autoIntent.Count==0)waitingForProbe=false;
    }

    void PrioritizeRelease(long now)
    {
        if(output==null || QueueDepth<=0)return;
        FlushQueued();
        repeat.RebaseAfterFlush(now);
    }

    void ReleaseDeviceKey(int key)
    {
        bool chord=repeat.HasChord;
        bool backlog=physical.Armed(key) && QueueDepth>0;
        if(physical.Armed(key))cadence.End(key);
        EndPhysicalKey(key);
        if(!repeat.Release(key)) Fail();
        else if(backlog)PrioritizeRelease(clock.ElapsedMilliseconds);
        if(chord && !repeat.Active && output!=null) output.ReleaseAll();
        // The chord may have used the parked toggle key. If Alt was released
        // first, only the final skill break frees that key's schedule slot.
        if(autoIntent.ContainsKey(key) && !repeat.Holding(key)) RejoinAutos(clock.ElapsedMilliseconds);
    }

    // Only actual device edges enter here. A make is owned until the
    // corresponding break, even when the profile or foreground changes.
    void DeviceKey(IntPtr device,int k,int scan,bool up)
    {
        if(KeyboardSource.Movement(k) || k<=0 || k>=255) return;
        if(up){
            if(!owners.Up(device,k))return;
            ReleaseDeviceKey(k);
            if(k==160 || k==161 || k==20 || k==32)nextIme=0;
            if(ModifierFor(k)!=Keys.None && (waitingForProbe || repeat.Active || autoIntent.Count!=0))
                ApplyRawModifiers(clock.ElapsedMilliseconds);
            return;
        }
        if(closing || bindings==null || suspended || !Relevant(k) || !owners.Down(device,k))return;
        if(!desktopReady || observed==IntPtr.Zero || GetForegroundWindow()!=observed || credentials){
            if(ModifierFor(k)!=Keys.None)physical.Add(k);
            StopRepeating(false,"raw-foreground");
            nextPoll=0;
            return;
        }
        if(!RepeatTarget()){
            if(ModifierFor(k)!=Keys.None)physical.Add(k);
            if(!InputGameOnly && ShortcutKey(k)){
                Keys mods=Modifiers();
                bool editing=observedPid==ownPid && (capturingShortcut ||
                    (CheckNativeFocus() && !ShortcutAllowed(k,mods,true)));
                HandleOutsideShortcut(k,mods,editing);
            }
            return;
        }
        if(!physical.Add(k))return;
        KeyDownInTarget(k,scan,physical.Modifiers);
    }

    bool ShortcutKey(int k)
    {
        return k==(int)(InputPower&Keys.KeyCode) || k==(int)(InputNext&Keys.KeyCode);
    }

    bool Relevant(int k)
    {
        return repeat.Keys.Contains(k) || ShortcutKey(k) || ModifierFor(k)!=Keys.None ||
            k==9 || k==13 || k==27 || k==191 || k==91 || k==92 || k==115 || k==20 || k==32;
    }

    bool RunRawShortcut(int k,Keys mods,bool typing)
    {
        Keys combo=mods|(Keys)k;
        if(enabled && watchingGame && (Keys)k==InputPower && k>=112 && k<=123 && k!=115)
            combo=InputPower;
        if(watchingGame && loginLocked && (combo!=InputPower || k<112 || k>123))return false;
        return (combo==InputPower || combo==InputNext) && ShortcutAllowed(k,mods,typing) && RunShortcut(combo);
    }

    void ApplyRawModifiers(long now)
    {
        if(!watchingGame || !InGame() || CheckNativeFocus() || BlockReason(now)!=null)
            StopRepeating(false,"modifier-guard");
        else if(!UpdateModifiers(now))Fail();
    }

    void KeyDownInTarget(int k,int scan,Keys mods)
    {
        long now=clock.ElapsedMilliseconds;
        bool win=GetAsyncKeyState(91)<0 || GetAsyncKeyState(92)<0;
        if(k==9 && !win && !CheckNativeFocus() && TargetTab(mods))return;
        if(k==9 || k==13 || k==27 || k==191)mouseExitPending=false;
        if(k==9 || k==13 || k==27)EditorMayChange();
        if(CheckNativeFocus())StopRepeating(true,"native-focus");
        if(ShortcutKey(k) && RunRawShortcut(k,mods,Typing))return;
        if(watchingGame && loginLocked)return;
        if(k==13 || k==27 || k==191){
            StopRepeating();
            ObserveChatKey(k);
            nextIme=0;
            return;
        }
        if(win || k==91 || k==92 || (k==115 && (mods&Keys.Alt)!=0)){
            StopRepeating(false,"system-key");
            return;
        }
        if(ModifierFor(k)!=Keys.None){
            if(watchingGame)ApplyRawModifiers(now);
            else if(ModifierFor(k)!=Keys.Shift)StopRepeating();
            return;
        }
        if(!enabled || !repeat.Keys.Contains(k))return;
        if(scan==0 || !RepeatModifiers(k,mods,watchingGame)){TraceEvent("skip-unsupported");return;}
        if(output==null && !reconnecting){TraceEvent("skip-no-channel");return;}
        StartSkill(k,scan,watchingGame ? mods : Keys.None,now);
    }

    void StartSkill(int k,int scan,Keys required,long now)
    {
        int code=(k<<16)|(scan&65535);
        bool automatic=required==Keys.None && bindings.Plans[livePlan].Auto.Contains(k);
        // A second physical make cancels a parked toggle as well as a running one.
        if(automatic && (autoIntent.ContainsKey(k) || repeat.Running(k))){
            autoIntent.Remove(k);
            autoOwners[k]=IntPtr.Zero;
            cadence.End(k);
            if(!physical.HasManual && autoIntent.Count==0)waitingForProbe=false;
            if(repeat.Running(k)){
                bool backlog=QueueDepth>0;
                if(!repeat.ToggleAuto(k,code,now)){Fail();return;}
                if(backlog)PrioritizeRelease(now);
            }
            TraceEvent("auto-off");
            Chime(false);
            return;
        }
        if(Typing || imeError==1){
            if(!automatic && DeferDuringIme(k,scan,now))return;
            bool focusGap=CanDeferFocus(k,now);
            if(!focusGap && !(automatic && CanDeferIme(k,now))){
                // No per-keystroke trace while a text or password field is active.
                if(BlockReason(now)==null && !LoginUnknown)TraceEvent("skip-unverified");
                return;
            }
            string reason=focusGap?"wait-focus":"wait-ime";
            if(repeat.Active)SuspendPulses(now,reason);
            if(failed || !enabled)return;
            if(automatic)RememberAuto(k,code);
            else if(!physical.Arm(k,code))return;
            if(!waitingForProbe)BeginProbeWait(now,reason);
            TraceEvent("defer-"+reason);
            return;
        }
        if(waitingForProbe || reconnecting){
            if(!watchingGame || BlockReason(now)!=null || (waitingForProbe && !CanKeepHold(now))){
                TraceEvent("skip-stale-wait");return;
            }
            if(automatic)RememberAuto(k,code);
            else physical.Arm(k,code);
            if(!waitingForProbe)BeginProbeWait(now,"wait-channel");
            return;
        }
        if(repeat.Active && repeat.RequiredModifiers!=required){TraceEvent("skip-chord");return;}
        nextIme=0;
        if(automatic){
            if(!repeat.Active)lastTick=now;
            if(!repeat.ToggleAuto(k,code,now,true))Fail();
            else { RememberAuto(k,code);Chime(true); }
        }else BeginHold(k,code,now,required);
    }
}
