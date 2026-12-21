using System;
using System.Runtime.InteropServices;
using System.Text;

internal static class DesktopGuard
{
    [DllImport("user32.dll")]
    static extern IntPtr OpenInputDesktop(uint flags, bool inherit, uint access);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    static extern bool GetUserObjectInformation(IntPtr handle, int index, StringBuilder value, int size, out int needed);
    [DllImport("user32.dll")]
    static extern bool CloseDesktop(IntPtr handle);

    internal static bool Ordinary(string name)
    {
        return string.Equals(name,"Default",StringComparison.OrdinalIgnoreCase);
    }

    internal static bool Ready()
    {
        const uint ReadObjects = 1;
        const int Name = 2;
        IntPtr desktop = OpenInputDesktop(0, false, ReadObjects);
        if (desktop == IntPtr.Zero) return false;
        try
        {
            int needed;
            var value = new StringBuilder(128);
            return GetUserObjectInformation(desktop,Name,value,value.Capacity * 2,out needed)
                && Ordinary(value.ToString());
        }
        finally { CloseDesktop(desktop); }
    }

    internal static bool Credentials(string app)
    {
        switch ((app ?? "").ToLowerInvariant())
        {
            case "":
            case "logonui":
            case "lockapp":
            case "credentialuibroker":
            case "consent":
            case "winlogon":
            case "securityhealthhost":
            case "windows.security.authentication.web.core":
            case "accountscontrolhost":
                return true;
            default: return false;
        }
    }
}
