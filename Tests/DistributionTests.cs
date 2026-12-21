using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Xml.Linq;

partial class KeyTap
{
    static void VerifyRelease(bool ok, string scenario)
    {
        if (!ok) { Console.Error.WriteLine("FAIL: "+scenario); throw new InvalidOperationException(scenario); }
    }

    // Test against disposable profiles only. No keyboard hooks or driver startup.
    internal static void CheckDistribution()
    {
        VerifyRelease(ProductExe=="轻连按键.exe","release name");
        var folder=Path.Combine(Path.GetTempPath(),"轻连 测试 "+Guid.NewGuid().ToString("N"));
        var file=Path.Combine(folder,"settings.xml");
        Directory.CreateDirectory(folder);
        try
        {
            using(var first=new KeyTap(folder,true))
            {
                first.FlushSettings();
                VerifyRelease(first.loginDetection && first.gameOnly && first.configuredInterval==10 && first.profiles.Count==2 && File.Exists(file),"first run");
                first.configuredInterval=8;
                first.Current.Name="测试 & 甲";
                first.overlayOptions.X=36;
                first.overlayOptions.Y=48;
                first.Current.Keys.Add(82);
                first.Current.Auto.Add(82);
                first.Save();
                first.FlushSettings();
            }
            using(var restored=new KeyTap(folder,true))
            {
                VerifyRelease(restored.Current.Name=="测试 & 甲" && restored.configuredInterval==8 &&
                    restored.Current.Auto.Contains(82) && restored.overlayOptions.X==36 && restored.overlayOptions.Y==48,"reload");
            }
            File.Copy(file,file+".bak",true);
            File.WriteAllText(file,"<frostbell");
            using(var recovered=new KeyTap(folder,true))
            {
                recovered.FlushSettings();
                VerifyRelease(recovered.Current.Name=="测试 & 甲" && recovered.configuredInterval==8,"backup recovery");
                VerifyRelease(XElement.Load(file).Name=="frostbell" && XElement.Load(file+".bak").Name=="frostbell","repair preserves backup");
            }
            File.WriteAllText(file,"<frostbell");
            File.WriteAllText(file+".bak","invalid");
            using(var invalid=new KeyTap(folder,true))
                VerifyRelease(!invalid.enabled && invalid.profiles.Count>0,"invalid files must pause");
            using(var missing=new KeyInput.VirtualKeyboardOutput(Path.Combine(folder,"missing.exe"),folder))
            {
                VerifyRelease(System.Threading.SpinWait.SpinUntil(()=>missing.State==KeyInput.KeyOutputState.Failed,2000),
                    "missing helper should fail");
                VerifyRelease(!missing.IsAvailable && !string.IsNullOrEmpty(missing.LastError),"missing helper diagnosis");
            }
            Console.WriteLine("Missing helper diagnostic PASS");
            // A broken profile must not carry any parsed fields into safe defaults.
            File.WriteAllText(file,"<frostbell power='119' next='120' gameOnly='false' ms='8' selected='oops' pin='true'><profile name='bad'/></frostbell>");
            using(var partial=new KeyTap(folder,true))
                VerifyRelease(partial.gameOnly && !partial.enabled && !partial.pinned && partial.configuredInterval==10,"safe scope after late parse failure");
            File.WriteAllText(file+".bak","<frostbell power='119' next='120' gameOnly='true' ms='29' selected='0'><profile name='backup'/></frostbell>");
            File.Delete(file);
            using(var absent=new KeyTap(folder,true))
            {
                absent.FlushSettings();
                VerifyRelease(absent.loginDetection && absent.configuredInterval==29 && File.Exists(file) && File.Exists(file+".bak"),"missing main backup restore");
            }
            CheckHardening(folder);
            CheckAdaptive(folder);
            CheckSwitches(folder);
            RawRegression(folder);
            var cfg=OverlayOptions.Read(XElement.Parse("<overlay size='-5' background='120' font='bad' y='-300'/>"));
            VerifyRelease(cfg.SizePercent==50 && cfg.Background==100 && cfg.Lettering==0 && cfg.Y==0,"invalid overlay");
            Console.WriteLine("Chinese path, clean start, XML roundtrip, backup, double corruption and bounds PASS");
        }
        finally
        {
            foreach(var item in Directory.GetFiles(folder,"settings.xml*")) File.Delete(item);
            Directory.Delete(folder);
        }


    }
}
