using System;
using System.Diagnostics;
using System.Threading;

// Owned by the input loop. Only the raw counter read runs on a worker.
internal sealed class LoginLoad
{
    internal const long Enter = 2560L << 20, Leave = 1900L << 20;
    internal long enter=Enter, leave=Leave;
    internal const int MaxMiB=131072;
    internal static bool Valid(int high,int low) { return low>=1 && high>low && high<=MaxMiB; }
    internal const int MaxGap = 2500;
    internal bool Playing { get; private set; }
    long last=-1;
    internal bool HasSample { get { return last>=0; } }
    internal void Reset() { Playing=false; last=-1; }
    internal bool Expired(long now) { return last>=0 && now-last>=MaxGap; }
    internal void Sample(long now,long bytes,bool fresh)
    {
        if(!fresh || bytes<0) { Reset(); return; }
        if(Expired(now) || now<last) Reset();
        last=now;
        Playing=bytes >= (Playing ? leave : enter);
    }

    internal static long Read(uint pid)
    {
        try {
            string prefix="pid_"+pid+"_";
            var category=new PerformanceCounterCategory("GPU Process Memory");
            long max=-1;
            foreach(string name in category.GetInstanceNames())
            {
                if(!name.StartsWith(prefix,StringComparison.OrdinalIgnoreCase)) continue;
                using(var counter=new PerformanceCounter("GPU Process Memory","Dedicated Usage",name,true))
                    max=Math.Max(max,counter.RawValue);
            }
            return max;
        } catch(Exception) { return -1; }
    }
}

partial class KeyTap
{
    readonly LoginLoad loadGuard=new LoginLoad();
    bool readingLoad, counterWarm;
    long nextLoad;
    bool GuardEnabled { get { return bindings==null ? loginDetection : bindings.LoginDetection; } }
    void ResetLoad()
    {
        loadGuard.Reset();
        loginLocked=false;
        nextLoad=0;
    }
    void ApplyLoad(long time,long age,long bytes)
    {
        bool known=loadGuard.HasSample, playing=loadGuard.Playing;
        loadGuard.Sample(time,bytes,age>=0 && age<1000);
        if(!known || playing!=loadGuard.Playing || !loadGuard.HasSample)
        {
            nextPoll=nextStatus=0;
            if(!loadGuard.HasSample) TraceEvent("gpu-unavailable");
            else TraceEvent((loadGuard.Playing ? "game-mode" : "gpu-low")+" mib="+(bytes>>20));
        }
        if(loginLocked!=(!loadGuard.Playing)) ObserveLogin(!loadGuard.Playing);
    }
    void CheckLoad(long now)
    {
        if(loadGuard.Expired(now)) ApplyLoad(now,0,-1);
        if(readingLoad || now<nextLoad) return;
        var target=observed;
        uint pid=observedPid;
        int request=focusEpoch;
        readingLoad=true;
        nextLoad=now+1000;
        Action query=delegate {
            long bytes=LoginLoad.Read(pid);
            input.Post(delegate {
                readingLoad=false;
                long time=clock.ElapsedMilliseconds;
                if(request!=focusEpoch || !GuardEnabled || observed!=target || observedPid!=pid || !InGame()) return;
                ApplyLoad(time,time-now,bytes);
            });
        };
        // The first category lookup can take a second. Keep it off the focus/IME worker pool.
        if(!counterWarm)
        {
            counterWarm=true;
            new Thread(new ThreadStart(query)) { IsBackground=true, Name="Login GPU counter" }.Start();
        }
        else ThreadPool.QueueUserWorkItem(delegate { query(); });
    }
}
