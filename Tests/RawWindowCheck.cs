using System;
using System.Diagnostics;
using System.Windows.Forms;
using System.Reflection;
using System.IO;
using KeyInput;

class RawWindowCheck
{
    [STAThread] public static int Main(string[] args)
    {
        Application.EnableVisualStyles();
        if(args.Length>0){
            using(var f=new Form{ImeMode=ImeMode.Disable,Text="KeyTap combat fixture",Width=300,Height=110,ShowInTaskbar=false,Opacity=0.03}){
                var timer=new Timer{Interval=60000};timer.Tick+=delegate{f.Close();};timer.Start();
                f.Shown+=delegate{
                    f.Activate();f.Refresh();
                    Console.WriteLine(f.Handle.ToInt64());
                    Console.Out.Flush();
                };
                Application.Run(f);
            }
            return 0;
        }
        var folder=Path.Combine(Path.GetTempPath(),"KeyTap-check-"+Guid.NewGuid());
        Directory.CreateDirectory(folder);
        try{
            using(var app=new KeyTap(folder,true))app.WindowTest();
            return 0;
        }catch(Exception ex){Console.WriteLine(ex.ToString());return 1;}
    }
}
partial class KeyTap
{
    internal void WindowTest()
    {
        using(var panel=Process.Start(new ProcessStartInfo(Application.ExecutablePath,"--panel"){UseShellExecute=false,RedirectStandardOutput=true,CreateNoWindow=true}))
        using(var source=new KeyboardSource(DeviceKey,DeviceLost,VirtualReport))
        using(var mock=new KeyOutputRouter(FakeKeyboard(),null)){
            observed=(IntPtr)long.Parse(panel.StandardOutput.ReadLine());
            observedPid=(uint)panel.Id;
            for(int j=0;j<20 && GetForegroundWindow()!=observed;j++)System.Threading.Thread.Sleep(15);
            try{
            watchingGame=desktopReady=enabled=true;
            sound=false;
            Console.WriteLine("fixture={0} fg={1} target={2} native={3}",observed,GetForegroundWindow(),InGame(),CheckNativeFocus()); if(!InGame() || CheckNativeFocus())throw new Exception("fixture not focused");
            output=mock;
            var a=new Profile("Test");
            a.Keys.UnionWith(new[]{49,82,84,192});
            a.Auto.Add(84);
            ApplyBindings(new Bindings{Plans=new[]{a},Power=Keys.F8,Next=Keys.F9,GameOnly=true,Interval=10},false);
            int downs=0;
            repeat.SendEdge=(c,d)=>{if(d)downs++;return true;};
            var flags=BindingFlags.NonPublic|BindingFlags.Instance;
            Action fresh=()=>{
                typeof(TextFocus).GetField("blocked",flags).SetValue(textFocus,false);
                typeof(TextFocus).GetField("validUntil",flags).SetValue(textFocus,long.MaxValue);
                imeError=0;imeExpires=clock.ElapsedMilliseconds+160;lastClosedIme=clock.ElapsedMilliseconds;
            };
            var dev=(IntPtr)35;
            Action<int,int,int> edge=(key,scan,bits)=>source.Route(dev,1,key,scan,bits);
            Action<int,int> tap=(k,scan)=>{edge(k,scan,0);edge(k,scan,1);};
            fresh();
            source.Route((IntPtr)66,2,119,66,0);
            source.Route((IntPtr)66,0,119,66,0);
            VerifyRelease(enabled,"virtual power");
            edge(119,66,0);edge(119,66,0);
            VerifyRelease(!enabled,"first power only");edge(119,66,1);
            tap(119,66);VerifyRelease(enabled,"resume");
            for(int i=0;i<300;i++){
                int k=i%2==0?82:192;
                long t=clock.ElapsedMilliseconds;
                edge(k,19,0);
                VerifyRelease(repeat.Holding(k),"raw hold");
                foreach(int m in "WASD"){tap(m,18);VerifyRelease(!owners.Has(m),"movement filtered");}
                int mod=i%3==0?18:i%3==1?16:17, bits=mod==16?0:i%2*2;
                edge(mod,mod==16?54:56,bits);
                VerifyRelease(repeat.RequiredModifiers==ModifierFor(mod),"skill first");
                repeat.Tick(t+8,ModifierFor(mod),true);repeat.Tick(t+14,ModifierFor(mod),true);
                edge(mod,mod==16?54:56,bits|1);
                VerifyRelease(!repeat.HasChord && repeat.Holding(k),"back to single");
                edge(k,19,1);
                VerifyRelease(!repeat.Active && !physical.HasManual,"stop");
                edge(mod,42,bits);edge(k,19,0);
                VerifyRelease(repeat.Holding(k)&&repeat.HasChord,"modifier first");
                edge(k,19,1);edge(mod,42,bits|1);
                VerifyRelease(!repeat.Active && physical.Modifiers==Keys.None,"chord exit");
            }
            Console.WriteLine("300 raw cycles both modifier orders PASS");
            // Simulate OS Alt up before its raw break, at the final submit check.
            fresh();
            edge(18,56,0);edge(82,19,0);
            // This fixture has a synthetic IME sample and no worker loop.
            nextIme=imeExpires;
            int beforeSubmit=submittedDowns;
            repeat.SendEdge=SendEdge;
            var ts=clock.ElapsedMilliseconds;
            repeat.Tick(ts+5,Keys.Alt,true);
            repeat.Tick(ts+10,Keys.Alt,true);
            VerifyRelease(submittedDowns==beforeSubmit && !repeat.Active && waitingForProbe && physical.Armed(82),"no wrong modifier pulse");
            edge(18,56,1);
            fresh();RestoreManualHold(clock.ElapsedMilliseconds);
            VerifyRelease(repeat.Holding(82)&&!repeat.HasChord,"resume when modifiers agree");
            edge(82,19,1);
            VerifyRelease(!repeat.Active && !physical.HasManual,"release after racing modifier");
            repeat.SendEdge=(c,d)=>{if(d)downs++;return true;};
            Console.WriteLine("Modifier change in final submit window PASS");
            tap(84,20);
            VerifyRelease(repeat.Running(84),"auto");
            nextPoll=0;tap(9,15);
            VerifyRelease(repeat.Running(84),"tab targeting");
            edge(82,19,0);
            foreach(int button in new[]{1,2}){
                fresh();
                imeError=1;
                SuspendPulses(clock.ElapsedMilliseconds,"wait-ime");
                BeginGameClick(false,clock.ElapsedMilliseconds,button);
                EditorMayChange(true);
                tap(9,15);
                VerifyRelease(!repeat.Active && waitingForProbe && autoIntent.ContainsKey(84),"hold through click and tab pending IME");
                fresh();
                RestoreManualHold(clock.ElapsedMilliseconds);
                VerifyRelease(repeat.Running(84)&&repeat.Holding(82),"resume after click and tab");
            }
            VerifyRelease(repeat.Running(84)&&repeat.Holding(82),"auto plus hold");
            tap(84,20);
            VerifyRelease(!repeat.Running(84)&&repeat.Holding(82),"auto off manual stays");
            edge(82,19,1);
            tap(84,20);
            tap(13,28);
            VerifyRelease(!repeat.Active && estimate.Open==true,"chat pause");
            tap(82,19);tap(84,20);
            VerifyRelease(!repeat.Active,"typing blocked");
            tap(27,1);fresh();
            edge(82,19,0);
            VerifyRelease(repeat.Holding(82),"after chat");
            ForegroundChanged(IntPtr.Zero,3,(IntPtr)987,0,0,0,0);
            fresh();edge(82,19,0);
            VerifyRelease(!repeat.Active,"stale key after refocus");
            edge(82,19,1);edge(82,19,0);
            VerifyRelease(repeat.Holding(82),"fresh after refocus");
            source.Route(dev,1,255,255,0);
            VerifyRelease(!repeat.Active && !physical.HasManual,"device fault");
            edge(82,19,0);
            imeError=1;SuspendPulses(clock.ElapsedMilliseconds,"wait-ime");
            edge(192,41,0);edge(82,19,1);
            fresh();RestoreManualHold(clock.ElapsedMilliseconds);
            VerifyRelease(repeat.Holding(192)&&!repeat.Holding(82),"switch in IME gap");
            edge(192,41,1);
            fresh();
            tap(84,20);edge(16,42,0);tap(9,15);edge(16,42,1);
            VerifyRelease(repeat.Running(84),"shift tab restores");
            edge(18,56,0);edge(84,20,0);edge(18,56,1);edge(84,20,1);
            VerifyRelease(repeat.Running(84),"chord on auto key, modifier up first");
            edge(82,19,0);
            typeof(TextFocus).GetField("validUntil",flags).SetValue(textFocus,clock.ElapsedMilliseconds);
            tap(9,15);edge(192,41,0);edge(82,19,1);
            VerifyRelease(waitingForProbe && !repeat.Active && physical.Armed(192),"tab focus safe defer");
            fresh();RestoreManualHold(clock.ElapsedMilliseconds);
            VerifyRelease(repeat.Running(84)&&repeat.Holding(192)&&!repeat.Holding(82),"Tab and expired focus transfer");
            edge(192,41,1);
            DeviceLost((IntPtr)93);
            VerifyRelease(repeat.Running(84),"unrelated device removed");
            Console.WriteLine("Live raw Shift+Tab, Alt+toggle, stale focus handoff and unrelated removal PASS");
            tap(119,66);
            VerifyRelease(!enabled && !repeat.Active,"power stops auto");
            tap(119,66);
            var fixtureHandle=Handle;int p=profile;
            edge(120,67,0);edge(120,67,0);edge(120,67,1);
            VerifyRelease(profile!=p,"one plan switch");
            output=null;FlushSettings();
            Console.WriteLine("Raw fixture F8 F9 WASD Tab Enter Esc rollover repeat auto disconnect and IME switch PASS");
            foreach(int ms in new[]{10,2}){
                using(var fight=new KeyTap(Path.GetDirectoryName(path),true))
                    fight.RunFightTest(observed,observedPid,ms);
            }
            }finally{CloseStub(observed,0x10,IntPtr.Zero,IntPtr.Zero);panel.WaitForExit(1000);}
        }
    }
}
