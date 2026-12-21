using System;
using System.Collections.Concurrent;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading;

// No file opens, formatting or waiting for storage on the input thread.
internal sealed class RunLog : IDisposable
{
    struct Entry { internal DateTime At; internal string Event; internal long Value; }
    readonly ConcurrentQueue<Entry> queue=new ConcurrentQueue<Entry>();
    readonly string dir;
    readonly Thread worker;
    readonly long limit;
    int queued, dropped;
    volatile bool done;
    internal RunLog(string dir,long limit=1048576)
    {
        this.dir=dir;
        this.limit=limit;
        worker=new Thread(WriteLoop){IsBackground=true,Name="KeyTap diagnostics",Priority=ThreadPriority.BelowNormal};
        worker.Start();
    }
    internal void Add(string eventName,long value=-1)
    {
        if(done) return;
        if(Interlocked.Increment(ref queued)>512)
        {
            Interlocked.Decrement(ref queued);
            Interlocked.Increment(ref dropped);
            return;
        }
        queue.Enqueue(new Entry{At=DateTime.UtcNow,Event=eventName,Value=value});
    }
    StreamWriter Open()
    {
        var parent=Directory.GetParent(dir);
        if(parent==null || (parent.Attributes&FileAttributes.ReparsePoint)!=0) throw new IOException();
        Directory.CreateDirectory(dir);
        if((File.GetAttributes(dir)&FileAttributes.ReparsePoint)!=0) throw new IOException();
        var files=new DirectoryInfo(dir).GetFiles("hold-*.log");
        Array.Sort(files,(a,b)=>b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc));
        int keep=0;
        foreach(var file in files){
            Guid id;
            if(file.Name.Length!=41 || !Guid.TryParseExact(file.Name.Substring(5,32),"N",out id) ||
               (file.Attributes&FileAttributes.ReparsePoint)!=0) continue;
            if(++keep>3) file.Delete();
        }
        var name=Path.Combine(dir,"hold-"+Guid.NewGuid().ToString("N")+".log");
        return new StreamWriter(new FileStream(name,FileMode.CreateNew,FileAccess.Write,FileShare.ReadWrite|FileShare.Delete),new UTF8Encoding(false));
    }
    void WriteLoop()
    {
        StreamWriter writer=null;
        long estimated=0;
        try{
            while(true){
                try{
                    Entry item;
                    int batch=0;
                    while(batch++<512 && queue.TryDequeue(out item)){
                        Interlocked.Decrement(ref queued);
                        if(writer==null) { writer=Open(); estimated=0; }
                        int lost=Interlocked.Exchange(ref dropped,0);
                        if(lost>0) writer.WriteLine("dropped="+lost);
                        writer.Write(item.At.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss.fff",CultureInfo.InvariantCulture));
                        writer.Write(" "); writer.Write(item.Event);
                        if(item.Value>=0) writer.Write(" ms="+item.Value);
                        writer.WriteLine();
                        estimated+=64+item.Event.Length;
                        if(estimated>=limit){writer.Dispose();writer=null;}
                    }
                    if(writer!=null && batch>1) writer.Flush();
                }catch(Exception){
                    try{if(writer!=null)writer.Dispose();}catch{}
                    writer=null;
                    if(done) break;
                    Thread.Sleep(1000);
                }
                if(done && queue.IsEmpty) break;
                if(!done) Thread.Sleep(250);
            }
        }finally{try{if(writer!=null) writer.Dispose();}catch{}}
    }
    public void Dispose(){done=true;worker.Join(600);}
}

partial class KeyTap
{
    RunLog diagnostics;
    void StartDiagnostics()
    {
        try{
            diagnostics=new RunLog(Path.Combine(Path.GetDirectoryName(path),"Logs"));
            TraceEvent("startup-raw-v6",configuredInterval);
            TraceEvent(loginDetection?"login-check-on":"login-check-off");
        }catch(Exception){diagnostics=null;}
    }
    void TraceEvent(string id,long ms=-1)
    {
        if(diagnostics!=null) diagnostics.Add(id,ms);
    }
}
