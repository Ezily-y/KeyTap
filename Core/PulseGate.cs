using System;
using System.Collections.Concurrent;
using System.Reflection;
using KeyInput;

// Inspect only our own managed transport. Resolve the private references once
// when attaching; the input loop reads Count, never enumerates queued commands.
internal sealed partial class QueueView
{
    internal readonly IKeyOutput Primary;
    readonly BlockingCollection<string> queue;
    internal QueueView(KeyOutputRouter router)
    {
        try {
            const BindingFlags flags=BindingFlags.NonPublic|BindingFlags.Instance;
            Primary=(IKeyOutput)typeof(KeyOutputRouter).GetField("primary",flags).GetValue(router);
            if(Primary is VirtualKeyboardOutput)
                queue=(BlockingCollection<string>)typeof(VirtualKeyboardOutput).GetField("outgoing",flags).GetValue(Primary);
        } catch(Exception) { queue=null; }
    }
    internal int Depth {get{return queue==null ? -1 : queue.Count;}}
    internal int Capacity {get{return queue==null ? -1 : queue.BoundedCapacity;}}
    internal string Reason()
    {
        string s=Primary==null ? "" : Primary.LastError ?? "";
        if(s.Contains("队列"))return "queue-full-or-closed";
        if(s.Contains("写入失败"))return "pipe-write";
        if(s.Contains("已退出"))return "helper-exit";
        if(s.Contains("超时"))return "startup-timeout";
        if(s.Contains("启动失败"))return "start-failed";
        if(s.Length!=0)return "helper-error";
        return "unavailable";
    }
}

internal sealed class PulseGate
{
    readonly long[] until=new long[256], last=new long[256];
    internal int Missed,Delayed,Reported,Peak,Blocked,Flushes,PeakDelay,Slowdowns;
    internal int Floor {get; private set;}
    long adjustAfter, relaxAfter, blockedSince=-1;
    bool congested;
    internal bool Stalled(long now){return congested && now-blockedSince>=1000;}
    internal void Sample(int depth,long now)
    {
        if(depth>Peak) Peak=depth;
        if(depth>=8 && !congested){congested=true;blockedSince=now;}
        if(depth<=2){congested=false;blockedSince=-1;}
        if(depth>=4) Slow(now);
        else Relax(now);
    }
    void Slow(long now)
    {
        relaxAfter=now+250;
        if(now<adjustAfter)return;
        adjustAfter=now+20;
        int next=Math.Min(24,Math.Max(3,Floor+2));
        if(next>Floor)Slowdowns++;
        Floor=next;
    }
    void Relax(long now)
    {
        if(Floor>0 && now>=relaxAfter){
            Floor=Floor<=3?0:Floor-1;
            relaxAfter=now+250;
        }
    }
    internal void Sent(int key,long now){last[key]=now;until[key]=now+24;}
    internal void Report(int key,long now=-1)
    {
        if(until[key]==0)return;
        until[key]=0; Reported++;
        if(now<0)return;
        int lag=(int)Math.Min(60000,Math.Max(0,now-last[key]));
        PeakDelay=Math.Max(PeakDelay,lag);
        if(lag>=6)Slow(now);
    }
    internal bool Ready(int key,long now)
    {
        if(congested){Blocked++;return false;}
        if(until[key]!=0){
            if(now<until[key]){Delayed++;return false;}
            Missed++;until[key]=0;Slow(now);
        }
        if(Floor>0 && now-last[key]<Floor){Delayed++;return false;}
        return true;
    }
    internal void ClearPending()
    {
        Array.Clear(until,0,until.Length);
        Array.Clear(last,0,last.Length);
        congested=false;blockedSince=-1;
    }
    internal void Reset()
    {
        ClearPending();Floor=0;adjustAfter=relaxAfter=0;
    }
}

partial class KeyTap
{
    readonly PulseGate pressure=new PulseGate();
    QueueView queueView;
    int QueueDepth { get {return queueView==null ? -1 : queueView.Depth;} }
    void ExpectPulse(int key,bool down)
    {
        if(down)pressure.Sent(key,clock.ElapsedMilliseconds);
    }
    void VirtualReport(int key){pressure.Report(key,clock.ElapsedMilliseconds);}
    bool CanSubmitPulse(int key,long now)
    {
        pressure.Sample(QueueDepth,now);
        return pressure.Ready(key,now);
    }
    void LogPressure()
    {
        if(pressure.Reported+pressure.Delayed+pressure.Missed+pressure.Peak+pressure.Blocked+pressure.Flushes>0){
            TraceEvent("pulse-feedback seen="+pressure.Reported+" delayed-ticks="+pressure.Delayed+" expired="+pressure.Missed+" max-lag-ms="+pressure.PeakDelay);
            TraceEvent("queue sampled-peak="+pressure.Peak+" depth="+QueueDepth+" throttles="+pressure.Slowdowns+
                " gated-ticks="+pressure.Blocked+" min-ms="+Math.Max(pressure.Floor,repeat.Interval)+" flushes="+pressure.Flushes);
        }
        pressure.Reported=pressure.Delayed=pressure.Missed=pressure.Peak=pressure.PeakDelay=0;
        pressure.Blocked=pressure.Slowdowns=pressure.Flushes=0;
    }
    void FlushQueued()
    {
        output.ReleaseAll();
        pressure.Flushes++;
        pressure.ClearPending();
    }
}
