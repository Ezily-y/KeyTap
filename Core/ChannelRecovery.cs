using System;
using System.Threading;
using KeyInput;

partial class KeyTap
{
    // Only the input loop mutates the router. Dispose may wait for a process
    // exit, so it runs off that loop; replacement is serialized behind exit.
    Thread retiring;
    bool reconnecting;
    int retries;
    long nextRetry, healthySince=-1;
    bool primarySeen;
    Func<KeyOutputRouter> createRouter=()=>KeyOutputFactory.CreateDefault(AppDomain.CurrentDomain.BaseDirectory);

    void AttachChannel(KeyOutputRouter channel)
    {
        output=channel;
        queueView=new QueueView(channel);
        pressure.Reset();
        primarySeen=false;
        channel.BeforePrimarySend+=ExpectPulse;
        TraceEvent("queue-capacity="+queueView.Capacity);
    }

    bool HasRetiringChannel()
    {
        if(retiring==null)return false;
        if(retiring.IsAlive)return true;
        retiring=null;
        return false;
    }

    void Reconnect(string reason,long now)
    {
        if(output==null || closing)return;
        var old=output;
        TraceEvent("channel-lost reason="+reason+" depth="+QueueDepth);
        LogPressure();
        old.BeforePrimarySend-=ExpectPulse;
        old.ReleaseAll();
        repeat.ForgetReleased();
        output=null;
        queueView=null;
        pressure.Reset();
        if(autoIntent.Count>0 && (!watchingGame || BlockReason(now)!=null || LoginUnknown ||
            (!waitingForProbe && now-lastTick>350 && physical.Modifiers==System.Windows.Forms.Keys.None)))
            CancelAutos();
        primarySeen=false;
        healthySince=-1;
        retiring=new Thread(new ThreadStart(old.Dispose)){IsBackground=true,Name="KeyTap channel shutdown"};
        retiring.Start();
        if(retries>=3){
            reconnecting=false;
            StopRepeating(false,"retry-limit");
            failed=true;
            enabled=false;
            warning="通道重连失败，按 F8 重试";
            TraceEvent("reconnect-paused");
            return;
        }
        reconnecting=true;
        nextRetry=now+(250L<<retries);
        if((physical.HasManual || autoIntent.Count>0) && !waitingForProbe){
            if(watchingGame && BlockReason(now)==null && (now-lastTick<=350 || (!physical.HasManual && autoIntent.Count>0)))
                BeginProbeWait(now,"wait-channel");
            else {physical.Cancel();CancelAutos();}
        }
        nextPoll=0;
    }

    void OpenIfNeeded(long now,bool eligible)
    {
        if(closing || !enabled || failed || !eligible || output!=null || HasRetiringChannel())return;
        if(reconnecting){
            if(now<nextRetry)return;
            retries++;
            TraceEvent("reconnect-attempt="+retries);
        }
        AttachChannel(createRouter());
    }

    void CheckChannel()
    {
        if(output==null)return;
        long now=clock.ElapsedMilliseconds;
        pressure.Sample(QueueDepth,now);
        if(pressure.Stalled(now)){Reconnect("queue-stalled",now);return;}
        if(output.ActiveName=="virtual-keyboard"){
            primarySeen=true;
            if(healthySince<0)healthySince=now;
            if(now-healthySince>=30000)retries=0;
            if(reconnecting){
                reconnecting=false;
                TraceEvent("reconnect-ready");
            }
            return;
        }
        if(!primarySeen && queueView!=null && queueView.Primary!=null &&
           queueView.Primary.State==KeyOutputState.Starting)return;
        if(primarySeen || reconnecting || (queueView!=null && queueView.Primary!=null &&
           queueView.Primary.State==KeyOutputState.Failed))
            Reconnect(queueView==null?"unavailable":queueView.Reason(),now);
    }
}
