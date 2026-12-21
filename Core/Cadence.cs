using System;

// Count intervals between consecutive accepted downs of the same stroke.
// Never write key identities, coordinates, or text to diagnostics.
internal sealed class Cadence
{
    readonly long[] last=new long[256];
    readonly int[] hist=new int[1001];
    long total;
    int count,peak;
    internal void End(int k){last[k]=0;}
    internal void ResetKeys(){Array.Clear(last,0,last.Length);}
    internal void Down(int k,long now)
    {
        long prev=last[k];last[k]=now+1;
        if(prev==0)return;
        int gap=(int)Math.Min(60000,Math.Max(0,now+1-prev));
        peak=Math.Max(gap,peak);total+=gap;count++;
        hist[Math.Min(1000,gap)]++;
    }
    internal string Take()
    {
        if(count==0)return null;
        int p=0,n=0;
        while(p<1000 && (n+=hist[p])*100<count*95)p++;
        string line="cadence samples="+count+" mean-us="+(1000*total/count)+" p95-ms="+p+" max-ms="+peak;
        count=peak=0;total=0;Array.Clear(hist,0,hist.Length);
        return line;
    }
}
partial class KeyTap
{
    readonly Cadence cadence=new Cadence();
    void LogCadence(){
        string line=cadence.Take();
        if(line!=null)TraceEvent(line);
    }
}