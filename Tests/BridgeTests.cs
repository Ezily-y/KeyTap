using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;

partial class KeyTap
{
    static void ExpectBridge(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Thread ownership test failed");
    }

    // No OS hooks, driver or game output in this integration test.
    internal static void CheckBridge()
    {
        string dir=Path.Combine(Path.GetTempPath(),"FrostBell-thread-"+Guid.NewGuid());
        bool before=Control.CheckForIllegalCrossThreadCalls;
        try
        {
            Control.CheckForIllegalCrossThreadCalls=true;
            using (var demo=new KeyTap(dir,true)) demo.CheckBridgeInstance();
        }
        finally { Control.CheckForIllegalCrossThreadCalls=before; }
    }

    void CheckBridgeInstance()
    {
        var handle=Handle;
        enabled=true;
        profiles.Clear();
        profiles.Add(new Profile("A"));
        profiles.Add(new Profile("B"));
        profiles[0].Keys.Add(49);
        profiles[1].Keys.Add(50);
        profile=0;
        visibleKeys=new System.Collections.Generic.HashSet<int> {49,50};
        configuredInterval=10;
        uiBindings=CaptureBindings();
        Exception fault=null;
        int releases=0;
        using(var ready=new ManualResetEvent(false))
        using(var saved=new ManualResetEvent(false))
        using(var finished=new ManualResetEvent(false))
        {
            input=new InputLoop(delegate {
                ApplyBindings(uiBindings,false);
                nextPoll=long.MaxValue/2;
                repeat.SendEdge=(code,down)=>{
                    ExpectBridge(input.OnThread);
                    if (!down) releases++;
                    return true;
                };
                ready.Set();
            }, ()=> {
                // Don't poll the desktop in the test.
                PublishStatus();
                return 200;
            }, ()=>false, FinishInput, ex=>fault=ex);
            input.Start();
            try
            {
                ExpectBridge(ready.WaitOne(1500));
                // Mutate the editor's collection without publishing it.
                Current.Keys.Clear();
                input.Post(delegate {
                    ExpectBridge(repeat.Keys.Contains(49));
                    repeat.Press(49,49,0);
                    repeat.Tick(5);
                    repeat.Tick(10);
                    ExpectBridge(RunShortcut(Keys.F9));
                    ExpectBridge(!repeat.Active && repeat.Keys.Contains(50) && releases==2);
                    ExpectBridge(RunShortcut(Keys.F8) && !enabled);
                    PublishStatus();
                    saved.Set();
                });
                ExpectBridge(saved.WaitOne(1500) && !enabled && profile==0);
                Application.DoEvents();
                ExpectBridge(profile==1);
                configuredInterval=37;
                SendBindings();
                Toggle();
                input.Post(delegate {
                    ExpectBridge(repeat.Interval==37 && enabled && livePlan==1);
                    repeat.Press(50,50,0);
                    watchingGame=true;
                    physical.Add(50);
                    VerifyHoldRecovery();
                    pointerEdit=true;
                    ExpectBridge(ShowTyping && !RecheckGameFocus());
                    pointerEdit=false;
                    ApplyLoad(60000,1,LoginLoad.Enter);
                    ExpectBridge(loadGuard.Playing && repeat.Active);
                    ApplyLoad(61000,1,LoginLoad.Leave);
                    ExpectBridge(loadGuard.Playing && repeat.Active);
                    ApplyLoad(62000,1,LoginLoad.Leave-1);
                    ExpectBridge(!loadGuard.Playing && !repeat.Active && loginLocked && nextPoll==0);
                    repeat.Press(50,50,30);
                    ObserveLogin(true);
                    ExpectBridge(!repeat.Active);
                    loginLocked=false;
                    repeat.Press(50,50,60);
                    ExpectBridge(RunShortcut(Keys.F8) && !enabled);
                    ExpectBridge(!repeat.Active && !enabled);
                    ExpectBridge(RunShortcut(Keys.F8) && enabled);
                    repeat.Press(50,50,140);
                    ApplyLoad(60000,1,LoginLoad.Enter);
                    ExpectBridge(loadGuard.Playing && repeat.Active);
                    ForegroundChanged(IntPtr.Zero,3,(IntPtr)1,0,0,0,0);
                    ExpectBridge(!repeat.Active);
                    ExpectBridge(!loadGuard.Playing);
                    finished.Set();
                });
                ExpectBridge(finished.WaitOne(1500));
            }
            finally
            {
                closing=true;
                input.Dispose();
                FlushSettings();
            }
        }
        if (fault!=null) throw fault;
        Console.WriteLine("Bindings isolated, F9/F8 with blocked UI, interval, focus loss, clean stop PASS");
    }
}
