using System;
using System.IO;
using System.Threading;
using System.Reflection;
using System.Diagnostics;
using System.Collections.Generic;
using KeyInput;
using Keys=System.Windows.Forms.Keys;
partial class KeyTap {
    void RunFightTest(IntPtr hwnd,uint pid,int ms)
    {
        var mock=FakeKeyboard();
        createRouter=()=>new KeyOutputRouter(mock,null);
        var plan=new Profile("Raid");
        plan.Keys.UnionWith(new[]{82,192,84});
        plan.Auto.Add(84);
        enabled=true;sound=false;
        observed=hwnd;observedPid=pid;appName="fixture";
        desktopReady=watchingGame=true;readyAfter=1;
        var device=(IntPtr)357;
        Exception failure=null;
        int last=0,manual=0,late=0,swaps=0,auto=0,extra=0;
        long lastAuto=0;
        var gaps=new List<long>();
        bool stopped=false;
        var fields=BindingFlags.NonPublic|BindingFlags.Instance;
        Action refresh=()=>{
            typeof(TextFocus).GetField("blocked",fields).SetValue(textFocus,false);
            typeof(TextFocus).GetField("validUntil",fields).SetValue(textFocus,long.MaxValue);
        };
        var loop=new InputLoop(delegate{
            ApplyBindings(new Bindings{Plans=new[]{plan},Interval=ms,GameOnly=true,Power=Keys.F8,Next=Keys.F9},false);
            AttachChannel(new KeyOutputRouter(mock,null));CheckChannel();
            repeat.CanPress=CanSubmitPulse;
            refresh();
            imeExpires=clock.ElapsedMilliseconds+160;
            lastClosedIme=clock.ElapsedMilliseconds;
        },delegate{
            int delay=InputStep();
            for(;last<mock.Calls.Count;last++){
                string cmd=mock.Calls[last];
                if(!cmd.EndsWith(":D"))continue;
                int k=int.Parse(cmd.Split(':')[1]);
                if(stopped)extra++;
                long now=clock.ElapsedMilliseconds;
                if(k==84){
                    if(lastAuto>0)gaps.Add(now-lastAuto);
                    lastAuto=now;auto++;
                }else{
                    if(!physical.Armed(k))late++;
                    manual++;
                }
                VirtualReport(k);
            }
            return delay;
        },()=>repeat.Active,()=>StopRepeating(false),ex=>failure=ex);
        input=loop;
        loop.Start();
        using(var done=new ManualResetEvent(false)){
            try{
                Thread.Sleep(300);
                Action<int,bool> edge=(k,up)=>DeviceKey(device,k,k==192?41:19,up);
                loop.Post(()=>{edge(84,false);edge(84,true);});
                for(int i=0;i<100;i++){
                    int k=i%2==0?82:192;
                    int prev=k==82?192:82;
                    int n=i;
                    loop.Post(()=>{
                        if(n%4==0)edge(prev,true);
                        edge(k,false);
                        edge(k,false);
                        if(n%4!=0)edge(prev,true);
                        if(physical.Armed(k))swaps++;
                        foreach(int m in "WASD"){edge(m,false);edge(m,true);}
                        if(n%3==0){edge(9,false);edge(9,true);}
                        if(n%2==0){BeginGameClick(false,clock.ElapsedMilliseconds,n%4==0?1:2);EditorMayChange(true);}
                        // Simulated successful non-text reply to mouse/tab recheck.
                        refresh();
                    });
                    Thread.Sleep(54);
                }
                loop.Post(()=>{
                    edge(82,true);edge(192,true);
                    if(!repeat.Running(84))failure=new Exception("lost auto");
                    edge(84,false);edge(84,true);
                    stopped=true;
                });
                Thread.Sleep(175);
                loop.Post(()=>done.Set());
                if(!done.WaitOne(1500))throw failure??new Exception("no response");
            }finally{loop.Dispose();output.Dispose();output=null;}
        }
        gaps.Sort();
        Console.WriteLine("Raid {0} ms swaps={1}/100 manual={2} auto={3} p95 gap={4} ms max gap={5} ms late={6} extra={7} imeError={8} fg={9}",ms,swaps,manual,auto,gaps.Count==0?-1:gaps[gaps.Count*95/100],gaps.Count==0?-1:gaps[gaps.Count-1],late,extra,imeError,InGame());
        if(failure!=null)throw failure;
        VerifyRelease(swaps==100 && manual>180 && auto>200 && late==0 && extra==0 && !repeat.Active,"raid fixture");
    }
}
