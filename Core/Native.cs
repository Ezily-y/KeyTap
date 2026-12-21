using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using KeyInput;

partial class KeyTap : DialogOwner
{
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SetWindowsHookEx(int type, Hook fn, IntPtr module, uint thread);
    [DllImport("user32.dll")]
    static extern bool UnhookWindowsHookEx(IntPtr h);
    [DllImport("user32.dll")]
    static extern IntPtr CallNextHookEx(IntPtr h, int n, IntPtr w, IntPtr l);
    [DllImport("kernel32.dll")]
    static extern IntPtr GetModuleHandle(string name);
    [DllImport("user32.dll")]
    static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
    [DllImport("user32.dll")]
    static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")]
    static extern bool GetGUIThreadInfo(uint id, ref Gui info);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern int GetClassName(IntPtr h, StringBuilder name, int max);
    [StructLayout(LayoutKind.Sequential)]
    struct Gui
    {
        public int size, flags;
        public IntPtr active, focused, capture, menu, move, caret;
        public int l, t, r, b;
    }

    static readonly int guiSize = Marshal.SizeOf(typeof(Gui));
    static readonly StringBuilder className = new StringBuilder(256);
    internal static bool IsEdit(string s)
    {
        return s.Equals("Edit", StringComparison.OrdinalIgnoreCase) || s.StartsWith("RichEdit", StringComparison.OrdinalIgnoreCase) || s.StartsWith("WindowsForms10.EDIT.", StringComparison.OrdinalIgnoreCase) || s.StartsWith("WindowsForms10.RichEdit", StringComparison.OrdinalIgnoreCase);
    }

    [DllImport("imm32.dll")]
    static extern IntPtr ImmGetDefaultIMEWnd(IntPtr h);
    [DllImport("user32.dll", SetLastError = true)]
    static extern IntPtr SendMessageTimeout(IntPtr h, uint msg, IntPtr w, IntPtr l, uint flags, uint timeout, out IntPtr result);
    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [DllImport("kernel32.dll")]
    static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(IntPtr h, int flags, System.Text.StringBuilder value, ref int size);
    internal static string AppPath(uint pid)
    {
        var handle = OpenProcess(0x1000, false, pid);
        if (handle == IntPtr.Zero)
            return "";
        try
        {
            int length = 32768;
            var buf = new System.Text.StringBuilder(length);
            return QueryFullProcessImageName(handle, 0, buf, ref length) ? buf.ToString() : "";
        }
        finally
        {
            CloseHandle(handle);
        }
    }

    int imeError;
    IntPtr restrictedIme;
    long retryIme;
    internal static bool PauseForIme(bool success, int error, bool open)
    {
        // Access denied means unknown. Native edit focus and chat remain independent.
        return success ? open : error != 5;
    }

    internal static bool QueryIme(IntPtr h,out int error,uint timeout=15)
    {
        error=0;
        IntPtr value;
        if(SendMessageTimeout(h,0x283,(IntPtr)5,IntPtr.Zero,0x23,timeout,out value)!=IntPtr.Zero)
            return value!=IntPtr.Zero;
        error=Marshal.GetLastWin32Error()==5 ? 5 : 1;
        return false;
    }

    static bool IsAdmin()
    {
        using (var id = System.Security.Principal.WindowsIdentity.GetCurrent())
            return new System.Security.Principal.WindowsPrincipal(id).IsInRole(System.Security.Principal.WindowsBuiltInRole.Administrator);
    }

    [DllImport("user32.dll")]
    static extern short GetAsyncKeyState(int key);
    delegate IntPtr Hook(int n, IntPtr w, IntPtr l);
}
