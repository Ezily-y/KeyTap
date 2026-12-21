using System;
using System.Windows.Forms;

partial class KeyTap
{
    readonly PhysicalKeys physical=new PhysicalKeys();
    // Session-local user intent. A modifier parks ordinary auto strokes, never
    // converts them into a chord. A hard stop always erases this map.
    readonly System.Collections.Generic.Dictionary<int,int> autoIntent=
        new System.Collections.Generic.Dictionary<int,int>();
    readonly IntPtr[] autoOwners=new IntPtr[256];
    long autoDeadline;
    void RememberAuto(int k,int scan)
    {
        autoIntent[k]=scan;
        autoOwners[k]=owners.Source(k);
        TraceEvent("auto-on");
    }
    void CancelAutos()
    {
        if(autoIntent.Count==0)return;
        autoIntent.Clear();
        Array.Clear(autoOwners,0,autoOwners.Length);
    }
    void RejoinAutos(long now)
    {
        if(autoIntent.Count==0 || waitingForProbe || reconnecting || physical.Modifiers!=Keys.None ||
           repeat.HasChord || bindings==null || BlockReason(now)!=null || Typing || imeError==1)return;
        foreach(var a in autoIntent){
            if(repeat.Holding(a.Key) || !bindings.Plans[livePlan].Auto.Contains(a.Key))continue;
            if(!repeat.Active)lastTick=now;
            if(repeat.ToggleAuto(a.Key,a.Value,now))TraceEvent("auto-resume");
        }
    }
    bool CanDeferFocus(int k,long now)
    {
        return watchingGame && enabled && desktopReady && PhysicalKeyEligible(k) && !LoginUnknown &&
            textFocus.Blocked(now) && textFocus.RecentlySafe(now) &&
            BlockReason(now)==null && (!waitingForProbe || CanKeepHold(now)) &&
            (!repeat.Active || now-lastTick<=350);
    }
    bool waitingForProbe;
    long pauseStarted, lastProbeStep;
    int pendingEpoch;

    string BlockReason(long now)
    {
        if(closing || !enabled || failed || suspended) return "inactive";
        if(credentials || protectedApp) return "protected";
        if(loginLocked) return "login";
        if(edit || menu || pointerEdit || mouseExitPending || estimate.Open==true ||
            textFocus.ConfirmedText(now)) return "editor";
        if(imePause.Blocked) return "ime-open";
        return null;
    }

    // Remember a new physical make only across an IME-only verification gap.
    // Do not carry typing, unknown focus, or a previous foreground session.
    bool CanDeferIme(int k,long now)
    {
        if(!watchingGame || !enabled || !desktopReady || !PhysicalKeyEligible(k) ||
           (imeError!=1 && now<imeExpires) || lastClosedIme<0 || now<lastClosedIme ||
           now-lastClosedIme>350 || TextBlocked() || BlockReason(now)!=null ||
           (waitingForProbe && !CanKeepHold(now))) return false;
        return !repeat.Active || now-lastTick<=350;
    }

    bool DeferDuringIme(int k,int scan,long now)
    {
        if(!CanDeferIme(k,now))return false;
        if(repeat.Active){
            if(now-lastTick>350)return false;
            SuspendPulses(now,"wait-ime");
        }
        if(failed || !enabled || !physical.Arm(k,(k<<16)|(scan&65535)))return false;
        if(!waitingForProbe)BeginProbeWait(now,"wait-ime");
        TraceEvent("defer-ime");
        deferredSkills++;
        return true;
    }

    bool PhysicalKeyEligible(int k)
    {
        return owners.Has(k) && repeat.Keys.Contains(k) && !Repeat.Protected(k);
    }

    void BeginHold(int key,int code,long now,Keys mods)
    {
        if(Repeat.Protected(key) || !repeat.Keys.Contains(key) || !physical.Arm(key,code)) return;
        if(!repeat.Active) lastTick=now;
        repeat.Press(key,code,now,mods);
        if(!repeat.Holding(key)) { physical.Disarm(key); return; }
        TraceEvent("hold-start");
    }

    void EndPhysicalKey(int k)
    {
        bool armed=physical.Armed(k);
        physical.Remove(k);
        if(!armed) return;
        TraceEvent(waitingForProbe ? "release-during-pause" : "hold-release");
        if(!physical.HasManual && autoIntent.Count==0) waitingForProbe=false;
    }

    bool UpdateModifiers(long now)
    {
        var mods=physical.Modifiers;
        // Reject reserved/system combinations before passing a schedule to Repeat.
        var it=physical.Holds();
        while(it.MoveNext()){
            int key=it.Current.Key;
            if(RepeatModifiers(key,mods,true)) continue;
            physical.Disarm(key);
            it=physical.Holds();
        }
        if(!physical.HasManual && autoIntent.Count==0)waitingForProbe=false;
        if(mods!=Keys.None && repeat.HasAuto)TraceEvent("auto-park-modifier");
        if(!repeat.ChangeModifiers(mods,now,physical.Armed))return false;
        if(mods==Keys.None && autoIntent.Count!=0 && !waitingForProbe && !reconnecting){
            if(Typing || imeError==1){
                if(repeat.Active)SuspendPulses(now,"wait-focus");
                else BeginProbeWait(now,"wait-focus");
            } else RejoinAutos(now);
        }
        return true;
    }

    void RecoverMissingSchedule(long now)
    {
        if(!physical.HasManual || waitingForProbe || repeat.Active) return;
        if(now-lastTick>350 || !watchingGame || BlockReason(now)!=null) {
            StopRepeating(false,"schedule-invalid");
            return;
        }
        BeginProbeWait(now,"schedule-rebuild");
    }

    void SuspendPulses(long now,string reason)
    {
        if(waitingForProbe || !repeat.Active) return;
        if(!watchingGame || LoginUnknown || BlockReason(now)!=null ||
           (reason=="wait-ime" && (lastClosedIme<0 || now<lastClosedIme || now-lastClosedIme>350)))
            CancelAutos();
        ReleaseSchedule(autoIntent.Count==0);
        if(failed || !enabled || (!physical.HasManual && autoIntent.Count==0)){
            CancelAutos(); physical.Cancel(); return;
        }
        if(waitingForProbe)return;
        BeginProbeWait(now,reason);
    }

    void BeginProbeWait(long now,string reason)
    {
        waitingForProbe=true;
        pauseStarted=lastProbeStep=now;
        pendingEpoch=focusEpoch;
        autoDeadline=now+(reconnecting ? 8000 : 350);
        nextIme=0;
        nextPoll=0;
        TraceEvent(reason);
    }

    void PauseForProbe()
    {
        if(!repeat.Active && !physical.HasManual && autoIntent.Count==0) return;
        long now=clock.ElapsedMilliseconds;
        string block=BlockReason(now);
        if(block!=null || !InGame() || CheckNativeFocus() || (repeat.Active && !waitingForProbe && now-lastTick>350))
        {
            StopRepeating(true,block ?? "target-or-watchdog");
            return;
        }
        string reason=LoginUnknown ? "wait-login" :
            imeError==1 || now>=imeExpires ? "wait-ime" : "wait-focus";
        if(!waitingForProbe && !repeat.Active && autoIntent.Count>0) BeginProbeWait(now,reason);
        else SuspendPulses(now,reason);
    }

    // An up edge always removes its intent, including while no pulses exist.
    // The watchdog bounds gaps in input processing, not total hold duration.
    bool CanKeepHold(long now)
    {
        return waitingForProbe && (physical.HasManual || autoIntent.Count>0) && pendingEpoch==focusEpoch &&
            now-lastProbeStep<=350 && BlockReason(now)==null;
    }

    void CheckPendingHold()
    {
        long now=clock.ElapsedMilliseconds;
        if(autoIntent.Count>0 && (now>autoDeadline || LoginUnknown || imeError==5 || mouseExitPending)){
            TraceEvent("auto-cancel-unverified",now-pauseStarted);
            CancelAutos();
        }
        if(!CanKeepHold(now) || !InGame() || (output==null && !reconnecting) || CheckNativeFocus() ||
           GetAsyncKeyState(91)<0 || GetAsyncKeyState(92)<0)
        {
            StopRepeating(false,BlockReason(now) ?? "recovery-invalid");
            return;
        }
        lastProbeStep=now;
        if(reconnecting || LoginUnknown || textFocus.Blocked(now)) return;
        if(ImeBlocked() || Typing || imeError==1 || LiveModifiers()!=physical.Modifiers) return;
        if(autoIntent.Count>0 && lastClosedIme<pauseStarted) {
            nextIme=0;
            nextPoll=Math.Min(nextPoll,now+10);
            return;
        }
        if(InGame() && DesktopGuard.Ready()) RestoreManualHold(now);
        else StopRepeating(false,"desktop-change");
    }

    void RestoreManualHold(long now)
    {
        if(!CanKeepHold(now)) { StopRepeating(false,"recovery-cancel"); return; }
        waitingForProbe=false;
        var mods=physical.Modifiers;
        var it=physical.Holds();
        while(it.MoveNext()){
            var p=it.Current;
            if(RepeatModifiers(p.Key,mods,true)) repeat.ContinueHold(p.Key,p.Value,now,mods);
        }
        if(autoIntent.Count>0 && (now>autoDeadline || imeError!=0 || lastClosedIme<pauseStarted || Typing))
            CancelAutos();
        RejoinAutos(now);
        if(!repeat.Active && autoIntent.Count==0) { physical.Cancel(); return; }
        lastTick=now;
        TraceEvent("hold-resume",now-pauseStarted);
    }
}
