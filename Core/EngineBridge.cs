using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;

partial class KeyTap
{
    // Immutable after publication. Never enumerate UI collections in an input callback.
    sealed class Bindings
    {
        internal Profile[] Plans;
        internal int Selected, Interval, EnterMiB=2560, LeaveMiB=1900;
        internal Keys Power, Next;
        internal bool GameOnly, LoginDetection;
    }
    sealed class DisplayState
    {
        internal string Text = "准备中", Channel;
        internal bool Active, Front, Typing, Game;
        internal IntPtr GameWindow;
        internal int[] Auto = new int[0];
        internal bool HasAuto { get { return Auto.Length != 0; } }
        internal bool Running(int k) { return Array.IndexOf(Auto,k) >= 0; }
    }

    int configuredInterval = 10;
    Bindings uiBindings, bindings;
    int livePlan;
    volatile DisplayState display = new DisplayState();
    InputLoop input;
    long nextPoll;
    bool InputGameOnly { get { return bindings == null ? gameOnly : bindings.GameOnly; } }
    Keys InputPower { get { return bindings == null ? powerKey : bindings.Power; } }
    Keys InputNext { get { return bindings == null ? nextKey : bindings.Next; } }

    Bindings CaptureBindings()
    {
        var plansCopy = profiles.Select(p=>p.Copy(p.Name)).ToArray();
        foreach (var plan in plansCopy)
        {
            plan.Keys.RemoveWhere(k => Reserved(k) ||
                !(visibleKeys == null ? compact.ContainsKey(k) : visibleKeys.Contains(k)));
            plan.Auto.IntersectWith(plan.Keys);
        }
        return new Bindings { Plans=plansCopy, Selected=profile, Interval=configuredInterval,
            Power=powerKey, Next=nextKey, GameOnly=gameOnly, LoginDetection=loginDetection, EnterMiB=enterMiB, LeaveMiB=leaveMiB };
    }

    void ApplyBindings(Bindings next, bool playStop)
    {
        StopRepeating(playStop);
        if (bindings != null && (bindings.LoginDetection != next.LoginDetection || bindings.EnterMiB!=next.EnterMiB || bindings.LeaveMiB!=next.LeaveMiB))
        {
            InvalidateProbes();
            loginLocked=false;
            nextPoll=0;
        }
        if (bindings != null && bindings.GameOnly != next.GameOnly)
        {
            observed=IntPtr.Zero;
            imePause.Reset();
            nextPoll=0;
        }
        if(bindings!=null && bindings.LoginDetection!=next.LoginDetection)
            TraceEvent(next.LoginDetection ? "login-check-on" : "login-check-off");
        loadGuard.enter=(long)next.EnterMiB<<20;
        loadGuard.leave=(long)next.LeaveMiB<<20;
        bindings=next;
        livePlan=next.Selected;
        repeat.Interval=next.Interval;
        repeat.Keys=next.Plans[livePlan].Keys;
    }

    void SendBindings(bool playStop = true)
    {
        if (input == null)
        {
            repeat.Interval=configuredInterval;
            repeat.Keys=Current.Keys;
            return;
        }
        var copy = uiBindings = CaptureBindings();
        input.Post(()=>ApplyBindings(copy,playStop));
    }

    void PublishStatus()
    {
        if (input == null) { RefreshDragon(); return; }
        display = new DisplayState {
            Text=EngineStateText(), Active=repeat.Active, Front=RepeatTarget(),
            Game=InGame(), GameWindow=observed, Typing=ShowTyping, Channel=reconnecting ? "reconnecting" : output==null ? null : output.ActiveName,
            Auto=repeat.HasAuto ? bindings.Plans[livePlan].Auto.Where(repeat.Running).ToArray() : new int[0]
        };
    }

    // Rendering, persistence, sound and notifications are never awaited by input.
    void PostUI(Action action)
    {
        if (closing) return;
        try { BeginInvoke((Action)delegate { if (!closing) action(); }); }
        catch (InvalidOperationException) { }
    }

    void UiPoll()
    {
        if (closing) return;
        if (wake != null && wake.WaitOne(0)) ShowMain();
        if (dirty) { dirty=false; Save(); }
        UpdateAutoOverlay(display);
        RefreshDragon(false);
    }

    int InputStep()
    {
        if (closing) return 100;
        long now=clock.ElapsedMilliseconds;
        if (now >= nextPoll)
        {
            Poll();
            PublishStatus();
            nextPoll=clock.ElapsedMilliseconds + (!desktopReady ? 200 : RepeatTarget() ? 75 : 230);
        }
        if (!repeat.Active && physical.HasManual && !waitingForProbe) RecoverMissingSchedule(clock.ElapsedMilliseconds);
        if (waitingForProbe) CheckPendingHold();
        if (repeat.Active) TickRepeat();
        now=clock.ElapsedMilliseconds;
        if(waitingForProbe && !imeBusy && imeError==1 && nextIme>now)
            nextPoll=Math.Min(nextPoll,nextIme);
        int delay=(int)Math.Min(230,Math.Max(1, nextPoll-now));
        return repeat.Active ? Math.Min(delay,repeat.DelayUntilNext(now)) : delay;
    }

    void EngineFault(Exception error)
    {
        enabled=false;
        failed=true;
        warning="调度异常，请重启";
        display=new DisplayState { Text=warning };
        TraceEvent("engine-fault");
        System.Diagnostics.Trace.WriteLine(error.GetType().Name);
    }
}
