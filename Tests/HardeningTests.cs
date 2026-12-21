using System;
using System.IO;
using System.Drawing;
using KeyInput;

partial class KeyTap
{
    internal static void CheckHardening(string dir)
    {
        // The known helper is only read as bytes. Never run a driver in the test.
        using(var lease=ReleaseGuard.OpenHelper(AppDomain.CurrentDomain.BaseDirectory))
            VerifyRelease(lease.CanRead && !lease.CanWrite,"helper pin");
        VerifyRelease(!ReleaseGuard.HasConsent(dir),"settings do not grant consent");
        var consent=Path.Combine(dir,"keyboard-consent-v1.txt");
        var vk=Directory.CreateDirectory(Path.Combine(dir,"vk")).FullName;
        string binary=Path.Combine(vk,"dfy_hid.exe");
        try
        {
            File.WriteAllText(consent,"unknown-build");
            VerifyRelease(!ReleaseGuard.HasConsent(dir),"new version asks again");
            File.WriteAllText(consent,ReleaseGuard.ApprovedHelper);
            VerifyRelease(ReleaseGuard.HasConsent(dir),"remember approval");
            bool missing=false, altered=false;
            try { using(ReleaseGuard.OpenHelper(dir)){} } catch(FileNotFoundException) { missing=true; }
            File.WriteAllText(binary,"invalid");
            try { using(ReleaseGuard.OpenHelper(dir)){} } catch(InvalidDataException) { altered=true; }
            VerifyRelease(missing && altered,"refuse missing or changed file");
        }
        finally
        {
            File.Delete(consent);
            File.Delete(binary);
            Directory.Delete(vk);
        }

        var h=(IntPtr)11;
        VerifyRelease(FreshProbe(3,3,h,h,7,7,14,140) &&
            !FreshProbe(3,4,h,h,7,7,14,140) &&
            !FreshProbe(3,3,h,(IntPtr)12,7,7,14,140) &&
            !FreshProbe(3,3,h,h,7,8,14,140) &&
            !FreshProbe(3,3,h,h,7,7,140,140),"stale async result");
        using(var app=new KeyTap(dir,true))
        {
            var primary=new FakeOutput { Name="virtual-keyboard", Capabilities=KeyCapabilities.Keyboard };
            var fallback=new FakeOutput { Name="win32u", Capabilities=KeyCapabilities.Keyboard };
            using(app.output=new KeyOutputRouter(primary,fallback))
            {
                app.enabled=true;
                app.CheckChannel();
                app.repeat.Keys.Add(49);
                app.repeat.Press(49,49,0);
                primary.Available=false;
                app.CheckChannel();
                VerifyRelease(app.reconnecting && app.output==null && !app.repeat.Active &&
                    primary.Calls.Contains("release") && fallback.Calls.Contains("release"),"stop on channel loss");
            }
            VerifyRelease(app.retiring.Join(2000),"old channel retired");
            app.output=null;
            app.FlushSettings();
        }
        Console.WriteLine("Helper integrity, consent, stale probes and channel-loss stop PASS");
    }
}
