using System;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

// Track chat shortcuts separately from the user's F8 switch.
sealed class ChatEstimate
{
    internal bool? Open;
    internal string Source = "";
    internal void Reset()
    {
        Open = null;
        Source = "";
    }

    internal void Key(int key, bool modified, ImePause pause)
    {
        if (modified)
            return;
        if (key == 27 || key == 13 && (Open == true || pause.Blocked))
        {
            Exit(key == 27 ? "Esc" : "Enter", pause);
        }
        else if (key == 191 || key == 13)
        {
            Open = true;
            Source = key == 191 ? "/" : "Enter";
            pause.Rearm();
        }
    }

    internal void Exit(string source, ImePause pause)
    {
        Open = false;
        Source = source;
        pause.Resume();
    }

    internal string Describe(bool edit)
    {
        if (Open == true)
            return "可能在聊天（" + Source + " 推测）";
        if (edit)
            return "检测到输入框，类型未知";
        return Open == false ? "可能已退出（" + Source + " 推测）" : "未确认";
    }
}

sealed class ImePause
{
    internal bool Blocked { get; private set; }

    bool acknowledged, lastOpen;
    internal int Session { get; private set; }
    internal void Sample(bool open)
    {
        if (open != lastOpen) Session++;
        lastOpen = open;
        if (!open)
            acknowledged = false;
        Blocked = open && !acknowledged;
    }

    internal void Rearm()
    {
        acknowledged = false;
        Blocked = lastOpen;
    }

    internal void Resume()
    {
        if (!Blocked)
            return;
        Blocked = false;
        acknowledged = lastOpen;
    }

    internal void Reset()
    {
        Session++;
        Blocked = acknowledged = lastOpen = false;
    }
}

partial class KeyTap
{
    [DllImport("user32.dll")]
    static extern IntPtr WindowFromPoint(Point pt);
    readonly ImePause imePause = new ImePause();
    Hook mouseCallback;
    IntPtr mouseHook;
    long nextIme;
    bool mouseExitPending;
    int clickedImeSession, exitButton;
    long mouseExitUntil;

    // A mouse hook runs before the game has handled the click. Keep the pause
    // until a fresh focus probe confirms the click left the editor.
    internal static int ClickButton(int message)
    {
        if (message == 0x201 || message == 0x202) return 1;
        if (message == 0x204 || message == 0x205) return 2;
        return 0;
    }

    internal void BeginGameClick(bool textPointer, long now, int button = 1)
    {
        mouseExitPending = !loginLocked && !textPointer &&
            (pointerEdit || edit || estimate.Open == true || imePause.Blocked);
        exitButton = button;
        clickedImeSession = imePause.Session;
        mouseExitUntil = now + 1200;
        // Ordinary target/camera clicks still force a fresh probe. They must
        // not discard the pending toggle during a transient IME timeout.
        if (textPointer || mouseExitPending)
        {
            CancelAutos();
            lastClosedIme = -1;
        }
        pointerEdit = textPointer;
        if (textPointer) imePause.Rearm();
        nextIme = 0;
    }

    internal void FinishGameClick(long now, bool textPointer)
    {
        if (!mouseExitPending) return;
        if (now <= mouseExitUntil && !loginLocked && !protectedApp &&
            (edit || menu || textPointer || pointerEdit || imeError == 1 || textFocus.Blocked(now)))
            return; // the next fresh focus sample retries this same click
        mouseExitPending = false;
        if (now > mouseExitUntil || loginLocked || protectedApp) return;
        // A newly opened IME belongs to a new input session.
        if (clickedImeSession != imePause.Session && imePause.Blocked) return;
        estimate.Exit("鼠标失焦", imePause);
    }
    internal static bool IsGame(string name)
    {
        return string.Equals(name, "JX3ClientX64", StringComparison.OrdinalIgnoreCase);
    }

    IntPtr ObserveMouse(int n, IntPtr w, IntPtr l)
    {
        if (n >= 0 && !watchingGame && !InputGameOnly && (w == (IntPtr)0x201 || w == (IntPtr)0x204) &&
            (Marshal.ReadInt32(l, 12) & 1) == 0) EditorMayChange();
        var sheet = topSheet;
        if (sheet != null && n >= 0 && (w == (IntPtr)0x201 || w == (IntPtr)0x204 || w == (IntPtr)0x207)
            && (Marshal.ReadInt32(l, 12) & 1) == 0)
        {
            var point = new Point(Marshal.ReadInt32(l), Marshal.ReadInt32(l, 4));
            // Native edit menus can extend beyond their parent dialog.
            var hitWindow = WindowFromPoint(point);
            var windowClass = new StringBuilder(32);
            if (GetClassName(hitWindow, windowClass, 32) == 0 || windowClass.ToString() != "#32768")
                PostUI(delegate { if (sheet == topSheet) DismissOutside(point); });
        }

        int button = ClickButton((int)w);
        bool down = w == (IntPtr)0x201 || w == (IntPtr)0x204;
        if (n >= 0 && button != 0 && (down || (mouseExitPending && button == exitButton)) &&
            (Marshal.ReadInt32(l, 12) & 1) == 0 && InGame())
        {
            uint pid;
            var hit = WindowFromPoint(new Point(Marshal.ReadInt32(l), Marshal.ReadInt32(l, 4)));
            if (hit != IntPtr.Zero && GetWindowThreadProcessId(hit, out pid) != 0 && pid == observedPid)
            {
                long now = clock.ElapsedMilliseconds;
                if (down) BeginGameClick(TextPointer(), now, button);
                else
                {
                    nextIme = 0;
                    mouseExitUntil = now + 500;
                }
                EditorMayChange(down);
            }
            else mouseExitPending = false;
        }

        return CallNextHookEx(mouseHook, n, w, l);
    }

    readonly TextFocus textFocus = new TextFocus();
    bool protectedApp, credentials;

    internal static bool IsWritingApp(string process)
    {
        // Electron may report a generic pane before its editable document is exposed.
        return string.Equals(process, "Codex", StringComparison.OrdinalIgnoreCase);
    }

    bool CheckNativeFocus()
    {
        var g = new Gui { size = guiSize };
        bool valid = GetGUIThreadInfo(0, ref g) && g.active == observed;
        menu = !valid || g.menu != IntPtr.Zero;
        edit = valid && (g.caret != IntPtr.Zero || (g.focused != IntPtr.Zero &&
            GetClassName(g.focused, className, 256) > 0 && IsEdit(className.ToString())));
        return menu || edit;
    }

    bool TextBlocked()
    {
        return protectedApp || LoginUnknown || (watchingGame && (loginLocked || pointerEdit || mouseExitPending)) ||
            textFocus.Blocked(clock.ElapsedMilliseconds);
    }

    internal bool ShowTyping
    {
        get { return edit || imePause.Blocked || estimate.Open == true || pointerEdit ||
            protectedApp || textFocus.ConfirmedText(clock.ElapsedMilliseconds); }
    }

    internal bool RecheckGameFocus()
    {
        if (!watchingGame || loginLocked) return false;
        if(imeError==1 || Typing){
            long time=clock.ElapsedMilliseconds;
            if((!repeat.Active && autoIntent.Count==0) || LoginUnknown || BlockReason(time)!=null)return false;
            PauseForProbe();
            if(!waitingForProbe)return false;
            textFocus.Recheck(time);
            nextPoll=nextIme=0;
            return true;
        }
        // Keep the existing expiry and stroke deadlines while probing the game.
        long now = clock.ElapsedMilliseconds;
        long due = Math.Max(now,Math.Min(nextPoll, now + 12));
        textFocus.Recheck(due);
        nextPoll = due;
        nextIme = 0;
        return true;
    }

    internal bool TargetTab(Keys mods)
    {
        return enabled && (repeat.Active || waitingForProbe || autoIntent.Count!=0) && (mods & ~Keys.Shift) == 0 &&
            (waitingForProbe ? BlockReason(clock.ElapsedMilliseconds)==null : RecheckGameFocus());
    }

    void EditorMayChange(bool gameClick = false)
    {
        if (!RepeatTarget()) return;
        if (gameClick && !CheckNativeFocus())
        {
            if(RecheckGameFocus()) return;
            if(waitingForProbe && BlockReason(clock.ElapsedMilliseconds)==null)
            {
                nextPoll=nextIme=0;
                textFocus.Recheck(clock.ElapsedMilliseconds);
                return;
            }
        }
        long now = clock.ElapsedMilliseconds;
        textFocus.Reset(now + 45);
        nextPoll = Math.Min(nextPoll, now + 45);
        StopRepeating();
    }

    bool imeBusy;
    long imeExpires, lastClosedIme=-1;
    int imeTimeouts, imeStale, imePeakMs, deferredSkills;
    const uint GameImeTimeout=48;
    const int RetryImeMs=10;
    // A failed query never extends the previous observation or permits output.
    void RetryImeSoon(long now)
    {
        nextIme=now+(watchingGame && (repeat.Active || waitingForProbe) ? RetryImeMs : 45);
        nextPoll=Math.Min(nextPoll,nextIme);
    }
    IntPtr imeFocus;
    void InvalidateProbes()
    {
        focusEpoch++;
        lastClosedIme=-1;
        ResetLoad();
        imeExpires=nextIme=retryIme=0;
        imeFocus=restrictedIme=IntPtr.Zero;
    }

    IntPtr FocusHandle()
    {
        var gui=new Gui { size=guiSize };
        if(!GetGUIThreadInfo(0,ref gui) || gui.active!=observed) return IntPtr.Zero;
        return gui.focused==IntPtr.Zero ? observed : gui.focused;
    }

    bool ImeBlocked()
    {
        if(!RepeatTarget()) return true;
        long now=clock.ElapsedMilliseconds;
        if(now>=nextIme && !imeBusy)
        {
            nextIme=now+45;
            var focus=FocusHandle();
            if(focus==IntPtr.Zero) { imeExpires=0; return true; }
            if(focus!=imeFocus) { imeExpires=0; lastClosedIme=-1; imeFocus=focus; }
            var h=ImmGetDefaultIMEWnd(focus);
            if(h==IntPtr.Zero || (h==restrictedIme && now<retryIme))
            {
                lastClosedIme=-1;
                imeError=h==IntPtr.Zero ? 0 : 5;
                if(h==IntPtr.Zero) imePause.Sample(false);
                imeState="未知";
                imeExpires=now+160;
            }
            else
            {
                imeBusy=true;
                var target=observed;
                var pid=observedPid;
                int request=focusEpoch;
                // Only the worker waits. Keep the same 160 ms absolute expiry,
                // and retain the short timeout on text entry and focus changes.
                uint timeout=watchingGame && lastClosedIme>=0 && now-lastClosedIme<=350 &&
                    !imePause.Blocked && !edit && !pointerEdit && !mouseExitPending &&
                    estimate.Open!=true && !loginLocked ? GameImeTimeout : 15u;
                System.Threading.ThreadPool.QueueUserWorkItem(delegate {
                    int error;
                    bool open=QueryIme(h,out error,timeout);
                    input.Post(delegate {
                        imeBusy=false;
                        long time=clock.ElapsedMilliseconds;
                        imePeakMs=Math.Max(imePeakMs,(int)Math.Min(60000,time-now));
                        if(!FreshProbe(request,focusEpoch,target,observed,pid,observedPid,time-now,140) ||
                            !RepeatTarget() || FocusHandle()!=focus || ImmGetDefaultIMEWnd(focus)!=h)
                        {
                            imeStale++;
                            imeExpires=nextIme=0;
                            nextPoll=time+15;
                            PauseForProbe();
                            return;
                        }
                        imeError=error;
                        imeExpires=error==1 ? 0 : now+160;
                        if(error!=1) lastClosedIme=error==0 && !open ? now : -1;
                        imeState=error!=0 ? "未知" : open ? "开启" : "关闭";
                        if(error==0) imePause.Sample(open);
                        if(error==5) { restrictedIme=h; retryIme=time+3000; }
                        if(error==1) { imeTimeouts++; RetryImeSoon(time); }
                        if(imePause.Blocked) StopRepeating(true,"ime-open");
                        else if(error==1) PauseForProbe();
                        if(mouseExitPending && time<=mouseExitUntil && GetAsyncKeyState(exitButton)>=0 &&
                            !textFocus.Blocked(time) && !CheckNativeFocus() && !loginLocked)
                            FinishGameClick(time,TextPointer());
                    });
                });
            }
        }
        return imePause.Blocked || imeError==1 || now>=imeExpires;
    }

    readonly ChatEstimate estimate = new ChatEstimate();
    bool edit, menu;
    IntPtr observed;
    uint observedPid;
    volatile uint lastGamePid;
    bool watchingGame;
    long retryProcess, nextStatus;
    string appName = "", imeState = "";
    void ObserveChatKey(int key)
    {
        if (!watchingGame || observed != GetForegroundWindow())
            return;
        if (pointerEdit && (key == 27 || key == 13))
        {
            pointerEdit = false;
            estimate.Exit("输入结束", imePause);
            return;
        }
        estimate.Key(key, GetAsyncKeyState(17) < 0 || GetAsyncKeyState(18) < 0 || GetAsyncKeyState(16) < 0, imePause);
    }

    static readonly uint ownPid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id;

    internal static bool TargetAllowed(bool onlyGame, bool game, uint pid, uint self)
    {
        return pid != 0 && pid != self && (game || !onlyGame);
    }

    bool RepeatTarget()
    {
        if (!desktopReady || suspended || credentials || observed == IntPtr.Zero || !TargetAllowed(InputGameOnly, watchingGame, observedPid, ownPid)
            || GetForegroundWindow() != observed) return false;
        uint pid;
        return GetWindowThreadProcessId(observed, out pid) != 0 && pid == observedPid;
    }

    bool InGame() { return watchingGame && RepeatTarget(); }

    bool Typing
    {
        get
        {
            return edit || menu || imePause.Blocked || estimate.Open == true || TextBlocked() ||
                (!test && input!=null && clock.ElapsedMilliseconds>=imeExpires);
        }
    }

    void RefreshMonitor()
    {
        IntPtr h = GetForegroundWindow();
        uint pid = 0;
        if (h != IntPtr.Zero)
            GetWindowThreadProcessId(h, out pid);
        long now = clock.ElapsedMilliseconds;
        if (h != observed || pid != observedPid || (appName == "" && pid != 0 && now >= retryProcess))
        {
            StopRepeating();
            InvalidateProbes();
            observed = h;
            observedPid = pid;
            mouseExitPending = false;
            estimate.Reset();
            nextStatus = nextIme = 0;
            retryProcess = now + 1500;
            imeState = "未知";
            imeError = 0;
            edit = menu = false;
            appName = pid == 0 ? "" : Path.GetFileNameWithoutExtension(AppPath(pid));
            bool gameWasActive=watchingGame;
            watchingGame = IsGame(appName);
            if(watchingGame || gameWasActive) TraceEvent(watchingGame ? "game-front" : "game-left");
            credentials = DesktopGuard.Credentials(appName);
            protectedApp = IsWritingApp(appName);
            textFocus.Reset(now);
            if (!InputGameOnly) imePause.Reset();
            if (watchingGame && pid != lastGamePid)
            {
                imePause.Reset();
                lastGamePid = pid;
                // LoginUnknown blocks output until a fresh result is available.
                loginLocked = false;
                pointerEdit = false;
            }
        }

        if (!RepeatTarget())
        {
            StopRepeating();
            return;
        }

        CheckNativeFocus();
        CheckLogin(now);
        if (!protectedApp && !test && !(watchingGame && loginLocked))
            textFocus.Check(now, input.Post, () => clock.ElapsedMilliseconds, () => StopRepeating(true,"editor"), AfterFocusCheck);
        if (ImeBlocked() || Typing)
            PauseForProbe();
        if (now >= nextStatus)
        {
            nextStatus = now + 250;
            lastGame = (watchingGame ? "剑网3" : appName) + "   ·   " + EngineStateText() + "   ·   输入法" + imeState;
            if (watchingGame) lastGame += "\r\n聊天栏   " + estimate.Describe(edit);
        }
    }

    void AfterFocusCheck(bool blocked)
    {
        if (!watchingGame || !InGame()) return;
        long now = clock.ElapsedMilliseconds;
        if (mouseExitPending && now > mouseExitUntil) mouseExitPending = false;
        if (mouseExitPending && GetAsyncKeyState(exitButton) < 0) return;
        if (blocked || CheckNativeFocus() || loginLocked)
        {
            if (edit || (mouseExitPending && blocked)) imePause.Rearm();
            if (loginLocked) mouseExitPending = false;
            return;
        }
        if (!mouseExitPending) return;
        nextIme = 0;
        ImeBlocked();
        if(!imeBusy && now<imeExpires) FinishGameClick(now, TextPointer());
    }
}
