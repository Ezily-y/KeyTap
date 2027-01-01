using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Media;
using System.Drawing;
using KeyInput;

partial class KeyTap
{
    readonly Repeat repeat = new Repeat();
    readonly Stopwatch clock = Stopwatch.StartNew();
    readonly Timer timer = new Timer
    {
        Interval = 100
    };
    KeyOutputRouter output;
    SoundPlayer startBell, stopBell, switchBell;
    volatile bool enabled = true, failed, closing, dirty;
    bool suspended;
    bool locked, sleeping, desktopReady;
    long readyAfter;

    void CheckDesktop()
    {
        if (suspended || !DesktopGuard.Ready())
        {
            if (desktopReady)
            {
                StopRepeating();
                observed = IntPtr.Zero;
                watchingGame = false;
                textFocus.Reset(0);
            }
            desktopReady = false;
            readyAfter = 0;
            return;
        }
        if (readyAfter == 0) readyAfter = clock.ElapsedMilliseconds + 1500;
        desktopReady = clock.ElapsedMilliseconds >= readyAfter;
    }
    long lastTick;
    readonly bool test;
    internal KeyTap(string dir, bool demo = false)
    {
        test = demo;
        LoadSettings(dir);
        repeat.Interval = configuredInterval;
        repeat.Keys = Current.Keys;
        repeat.SendEdge = SendEdge;
        Font = new Font(uiFamily, 10);
        AutoScaleMode = AutoScaleMode.Dpi;
        AutoScaleDimensions = new SizeF(96, 96);
        StartPosition = FormStartPosition.CenterScreen;
        SetupDragon();
        PublishStatus();
        if (test)
            return;
        Shown += delegate
        {
            StartEngine();
        };
        FormClosing += delegate
        {
            Shutdown();
        };
    }

    void StartEngine()
    {
        StartDiagnostics();
        SetupTray();
        try
        {
            startBell = new SoundPlayer(typeof(KeyTap).Assembly.GetManifestResourceStream("on"));
            stopBell = new SoundPlayer(typeof(KeyTap).Assembly.GetManifestResourceStream("off"));
            switchBell = new SoundPlayer(typeof(KeyTap).Assembly.GetManifestResourceStream("switch"));
            switchBell.Load();
            startBell.Load();
            stopBell.Load();
        }
        catch
        {
            sound = false;
            warning = "提示音不可用";
        }

        var startup=uiBindings=CaptureBindings();
        input=new InputLoop(()=>StartInput(startup),InputStep,()=>repeat.Active,FinishInput,EngineFault);
        input.Start();
        Microsoft.Win32.SystemEvents.PowerModeChanged += PowerChanged;
        Microsoft.Win32.SystemEvents.SessionSwitch += SessionChanged;
        timer.Interval=90;
        timer.Tick += delegate { UiPoll(); };
        timer.Start();
    }

    void StartInput(Bindings startup)
    {
        ApplyBindings(startup,false);
        mouseCallback=ObserveMouse;
        InstallInput();
        repeat.CanPress=CanSubmitPulse;
        foregroundCallback = ForegroundChanged;
        foregroundHook = SetWinEventHook(3, 3, IntPtr.Zero, foregroundCallback, 0, 0, 0);
    }

    // Receive foreground changes promptly even at the low idle polling rate.
    delegate void ForegroundEvent(IntPtr handle, uint evt, IntPtr window, int obj, int child, uint thread, uint time);
    [DllImport("user32.dll")]
    static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, ForegroundEvent handler, uint pid, uint thread, uint flags);
    [DllImport("user32.dll")]
    static extern bool UnhookWinEvent(IntPtr hook);
    ForegroundEvent foregroundCallback;
    IntPtr foregroundHook;
    void ForegroundChanged(IntPtr handle, uint evt, IntPtr window, int obj, int child, uint thread, uint time)
    {
        if (closing) return;
        if (window != observed)
        {
            StopRepeating();
            InvalidateProbes();
            textFocus.Reset(0);
        }
        nextPoll=0;
    }

    void InstallInput()
    {
        if (mouseHook != IntPtr.Zero)
            UnhookWindowsHookEx(mouseHook);
        mouseHook = SetWindowsHookEx(14, mouseCallback, GetModuleHandle(null), 0);
        if (mouseHook == IntPtr.Zero || !OpenKeyboardSource())
        {
            failed = true;
            enabled = false;
            warning = "键鼠监听失败";
        }
    }

    void PowerChanged(object s, Microsoft.Win32.PowerModeChangedEventArgs e)
    {
        if (e.Mode == Microsoft.Win32.PowerModes.StatusChange)
            return;
        input.Post(delegate { sleeping = e.Mode == Microsoft.Win32.PowerModes.Suspend; SuspendInput(); });
    }

    void SessionChanged(object s, Microsoft.Win32.SessionSwitchEventArgs e)
    {
        input.Post(()=>HandleSession(e.Reason));
    }

    void HandleSession(Microsoft.Win32.SessionSwitchReason reason)
    {
        switch (reason)
        {
            case Microsoft.Win32.SessionSwitchReason.SessionLock:
            case Microsoft.Win32.SessionSwitchReason.RemoteDisconnect:
            case Microsoft.Win32.SessionSwitchReason.ConsoleDisconnect:
                locked = true;
                break;
            case Microsoft.Win32.SessionSwitchReason.SessionUnlock:
            case Microsoft.Win32.SessionSwitchReason.RemoteConnect:
            case Microsoft.Win32.SessionSwitchReason.ConsoleConnect:
                locked = false;
                break;
            default:
                return;
        }

        SuspendInput();
    }

    void SuspendInput()
    {
        if (closing)
            return;
        suspended = locked || sleeping;
        desktopReady = false;
        readyAfter = 0;
        InvalidateProbes();
        textFocus.Reset(0);
        StopRepeating();
        owners.Lost(IntPtr.Zero,ReleaseDeviceKey);
        physical.Clear();
        if (output != null)
            output.ReleaseAll();
        observed = IntPtr.Zero;
        watchingGame = false;
        if (!suspended)
            InstallInput();
    }

    void Shutdown()
    {
        if (closing)
            return;
        closing = true;
        if (startupCheck != null) startupCheck.Dispose();
        timer.Stop();
        Microsoft.Win32.SystemEvents.PowerModeChanged -= PowerChanged;
        Microsoft.Win32.SystemEvents.SessionSwitch -= SessionChanged;
        if (input != null) input.Dispose();
        if (diagnostics!=null) { TraceEvent("exit"); diagnostics.Dispose(); }
        if (switchBell != null) switchBell.Dispose();
        if (startBell != null)
            startBell.Dispose();
        if (stopBell != null)
            stopBell.Dispose();
        if (dirty)
            Save();
        FlushSettings();
        if (tray != null)
        {
            tray.Visible = false;
            tray.ContextMenuStrip.Dispose();
            tray.Dispose();
        }
    }

    void FinishInput()
    {
        if(sourceWindow!=null)sourceWindow.Dispose();
        if (foregroundHook != IntPtr.Zero) UnhookWinEvent(foregroundHook);
        if (mouseHook != IntPtr.Zero) UnhookWindowsHookEx(mouseHook);
        try { StopRepeating(false); }
        finally {
            LogPressure();
            LogCadence();
            if (output != null) output.Dispose();
            if(retiring!=null) retiring.Join(8000);
        }
    }

    void Chime(bool up) { PlayCue(up ? startBell : stopBell); }

    void PlayCue(SoundPlayer cue)
    {
        if (!sound || closing || test)
            return;
        PostUI(delegate
        {
            if (closing)
                return;
            try
            {
                cue.Play();
            }
            catch
            {
                sound = false;
                warning = "提示音不可用";
            }
        });
    }

    void StopRepeating(bool playStop = true, [System.Runtime.CompilerServices.CallerMemberName] string reason="")
    {
        if(physical.HasManual || repeat.Active || autoIntent.Count>0) TraceEvent("stop-"+reason);
        if(repeat.Active || waitingForProbe || autoIntent.Count>0)cadence.ResetKeys();
        CancelAutos();
        physical.Cancel();
        waitingForProbe=false;
        ReleaseSchedule(playStop);
    }

    void ReleaseSchedule(bool playStop)
    {
        if (!repeat.Active)
            return;
        bool notify = repeat.HasAuto, chord = repeat.HasChord;
        if(output!=null && QueueDepth>0){
            FlushQueued();
            repeat.ForgetReleased();
        }
        else if(!repeat.Reset() && output!=null){
            TraceEvent("release-failed");
            if(!closing && primarySeen)Reconnect(queueView==null?"release":queueView.Reason(),clock.ElapsedMilliseconds);
            else output.ReleaseAll();
        }
        else if(chord && output!=null) output.ReleaseAll();
        if (notify && playStop)
            Chime(false);
    }

    long enabledNoticeUntil;

    void Toggle()
    {
        if (input != null && !input.OnThread) { input.Post(Toggle); return; }
        bool wasFailure = failed;
        StopRepeating(false);
        if (!wasFailure && failed)
        {
            Chime(false);
            PublishStatus();
            return;
        }

        if (failed)
        {
            InstallInput();
            if (mouseHook == IntPtr.Zero || !OpenKeyboardSource())
            {
                Chime(false);
                PublishStatus();
                return;
            }
            failed = false;
            retries=0; nextRetry=0;
            warning = "";
        }

        if (enabled && output != null) output.ReleaseAll();
        enabled = !enabled;
        enabledNoticeUntil = enabled ? clock.ElapsedMilliseconds + 1050 : 0;
        Chime(enabled);
        nextIme = 0;
        dirty = true;
        PublishStatus();
    }

    bool SendEdge(int code, bool down)
    {
        if (Repeat.Protected(code >> 16)) return false;
        if (down && (closing || !enabled || !RepeatTarget() || !DesktopGuard.Ready() || CheckNativeFocus()))
        {
            StopRepeating();
            return true;
        }

        if (down && (Typing || ImeBlocked() || !RepeatTarget()))
        {
            PauseForProbe();
            return true;
        }
        // A modifier can change between TickRepeat and this final edge check.
        // Release outstanding strokes, retain only physical holds and require
        // the raw state and the system snapshot to agree before resuming.
        if (down && repeat.RequiredModifiers != LiveModifiers())
        {
            if (watchingGame) SuspendPulses(clock.ElapsedMilliseconds,"wait-modifier");
            else StopRepeating(false,"modifiers");
            return true;
        }
        if(down && primarySeen && output!=null && output.ActiveName!="virtual-keyboard") return false;
        bool accepted=output != null && output.SendKey(code >> 16, code & 0xffff, down);
        if(queueView!=null) pressure.Sample(QueueDepth,clock.ElapsedMilliseconds);
        if (accepted && down){ submittedDowns++;cadence.Down(code>>16,clock.ElapsedMilliseconds); }
        return accepted;
    }

    void Fail()
    {
        TraceEvent("send-failed");
        if(output!=null && !closing && (primarySeen || (queueView!=null && queueView.Primary!=null &&
            queueView.Primary.State==KeyOutputState.Failed))){
            Reconnect(queueView==null?"send":queueView.Reason(),clock.ElapsedMilliseconds);
            return;
        }
        StopRepeating();
        if(output!=null)output.ReleaseAll();
        enabled = false;
        failed = true;
        warning = "输入中断，已暂停";
        PublishStatus();
    }

    void TickRepeat()
    {
        long now = clock.ElapsedMilliseconds;
        if(primarySeen && output!=null && output.ActiveName!="virtual-keyboard")
        {
            CheckChannel();
            if(!enabled || reconnecting || output==null) return;
        }
        Keys mods = LiveModifiers();
        if(now-lastTick>=50) TraceEvent("schedule-gap",now-lastTick);
        if (!repeat.Active || !enabled || !RepeatTarget() || now - lastTick > 350 ||
            GetAsyncKeyState(91) < 0 || GetAsyncKeyState(92) < 0)
        {
            StopRepeating(true,now-lastTick>350 ? "watchdog" : "foreground-or-system");
            return;
        }

        if (Typing || imeError==1) { PauseForProbe(); return; }
        if (repeat.WaitingForModifier(now,mods)) return;
        // The OS modifier snapshot may lead the queued WM_INPUT edge.
        // Hold down pulses for this short race, never send the wrong chord.
        if (watchingGame && repeat.RequiredModifiers!=mods && now-lastTick<=35) return;
        if (repeat.RequiredModifiers != mods)
        {
            StopRepeating(false,"modifiers");
            return;
        }
        lastTick = now;
        if (!repeat.Tick(now, mods, watchingGame))
            Fail();
    }

    long nextSummary;
    int submittedDowns;
    string lastChannel;
    void SummarizeOutput()
    {
        var channel=output==null ? "none" : output.ActiveName;
        if(channel!=lastChannel){
            lastChannel=channel;
            TraceEvent(channel=="virtual-keyboard" ? "channel-virtual" :
                       channel=="win32u" ? "channel-fallback" : "channel-none");
        }
        long now=clock.ElapsedMilliseconds;
        if(now<nextSummary) return;
        if(submittedDowns!=0 || repeat.Active || waitingForProbe)
            TraceEvent("accepted-downs count="+submittedDowns);
        LogPressure();
        LogCadence();
        if(imeTimeouts!=0 || imeStale!=0 || deferredSkills!=0 || submittedDowns!=0)
            TraceEvent("input-health ime-errors="+imeTimeouts+" stale="+imeStale+" ime-peak-ms="+imePeakMs+
                " deferred="+deferredSkills);
        imeTimeouts=imeStale=imePeakMs=deferredSkills=0;
        submittedDowns=0;
        nextSummary=now+10000;
    }

    void Poll()
    {
        if (closing)
            return;
        CheckDesktop();
        if (!desktopReady) return;
        CheckChannel();
        SummarizeOutput();
        RefreshMonitor();
        bool front = RepeatTarget();
        OpenIfNeeded(clock.ElapsedMilliseconds,front && !protectedApp && !LoginUnknown && !(watchingGame && loginLocked));
    }

    static Keys ModifierFor(int k) { return PhysicalKeys.ModifierFor(k); }

    Keys LiveModifiers()
    {
        Keys mods = Modifiers();
        // Preserve the non-game Shift behavior for ordinary keys.
        return watchingGame ? mods : mods & ~Keys.Shift;
    }


    internal static bool RepeatModifiers(int k, Keys mods, bool game)
    {
        if (!game) return (mods & (Keys.Control | Keys.Alt)) == 0;
        if (mods == Keys.None) return true;
        if ((mods & ~(Keys.Alt | Keys.Control | Keys.Shift)) != 0 || !CanRepeat(k)) return false;
        // Exclude system chords, editing/navigation keys and Alt numeric codes.
        return (k >= 48 && k <= 57) || (k >= 65 && k <= 90) ||
            (k >= 186 && k <= 192) || (k >= 219 && k <= 222) ||
            ((mods & Keys.Alt) == 0 && k >= 96 && k <= 111);
    }

    static Keys Modifiers()
    {
        Keys m = Keys.None;
        if (GetAsyncKeyState(17) < 0)
            m |= Keys.Control;
        if (GetAsyncKeyState(18) < 0)
            m |= Keys.Alt;
        if (GetAsyncKeyState(16) < 0)
            m |= Keys.Shift;
        return m;
    }

    internal static bool ShortcutAllowed(int key, Keys mods, bool typing)
    {
        return !typing || (mods == Keys.None && key >= 112 && key <= 123);
    }

    bool RunShortcut(Keys combo)
    {
        if (combo == InputPower)
            Toggle();
        else if (combo == InputNext)
        {
            if (input == null)
            {
                if (profiles.Count > 1) Next();
                return true;
            }
            var source = bindings;
            if (source.Plans.Length < 2) return true;
            StopRepeating(false);
            int selected = livePlan = (livePlan + 1) % source.Plans.Length;
            repeat.Keys=source.Plans[selected].Keys;
            PostUI(delegate
            {
                if (source != uiBindings) return;
                profile=selected;
                Save();
                QueueProfileNotice();
            });
        }
        else return false;
        return true;
    }

    bool HandleOutsideShortcut(int k, Keys mods, bool editing)
    {
        if (InputGameOnly || suspended || closing || editing) return false;
        Keys combo = (Keys)k | mods;
        if ((combo != InputPower && combo != InputNext) || !physical.Add(k)) return false;
        return RunShortcut(combo);
    }

}
