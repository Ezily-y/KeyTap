using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows.Forms;

partial class KeyTap
{
    [StructLayout(LayoutKind.Sequential)]
    struct CursorState { public int size, flags; public IntPtr cursor; public Point point; }
    [DllImport("user32.dll")] static extern bool GetCursorInfo(ref CursorState info);
    static bool TextPointer()
    {
        var info = new CursorState { size = Marshal.SizeOf(typeof(CursorState)) };
        return GetCursorInfo(ref info) && info.flags == 1 && info.cursor == Cursors.IBeam.Handle;
    }

    bool loginLocked, pointerEdit;
    int focusEpoch;
    bool LoginUnknown { get { return watchingGame && !test && GuardEnabled && (!loadGuard.HasSample || loadGuard.Expired(clock.ElapsedMilliseconds)); } }

    internal static bool FreshProbe(int request,int epoch,IntPtr target,IntPtr active,uint pid,uint currentPid,long age,long limit)
    {
        return request==epoch && target==active && target!=IntPtr.Zero && pid==currentPid && age>=0 && age<limit;
    }

    void CheckLogin(long now)
    {
        if(!watchingGame || test || !GuardEnabled) return;
        CheckLoad(now);
    }

    internal void ObserveLogin(bool blocked)
    {
        if (blocked)
        {
            mouseExitPending = false;
            if(!loginLocked) TraceEvent("login-lock");
            loginLocked = true;
            StopRepeating();
        }
        else if (loginLocked)
        {
            TraceEvent("login-clear");
            loginLocked = false;
            textFocus.Reset(0);
        }
    }
}
