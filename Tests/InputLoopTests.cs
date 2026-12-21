using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

static class InputLoopTests
{
    // Exercise the same native message queue as the hook without injecting keys.
    sealed class MockInput : NativeWindow
    {
        internal Action Release;
        protected override void WndProc(ref Message msg)
        {
            if (msg.Msg == 0x8041) { Release(); return; }
            base.WndProc(ref msg);
        }
    }

    [DllImport("user32.dll",SetLastError=true)]
    static extern bool PostMessage(IntPtr hwnd,int msg,IntPtr w,IntPtr l);

    static void Assert(bool ok)
    {
        if (!ok) throw new Exception("Input loop test failed");
    }

    internal static void Run()
    {
        var watch = Stopwatch.StartNew();
        var r = new Repeat { Interval=10 };
        r.Keys.Add(49);
        int taps=0, owner=0, afterRelease=0;
        bool down=false;
        long sent=0, latency=0;
        Exception failure=null;
        var sink = new MockInput();
        using (var ready = new ManualResetEvent(false))
        using (var stopped = new ManualResetEvent(false))
        {
            r.SendEdge = (k,d) =>
            {
                Assert(Thread.CurrentThread.ManagedThreadId==owner && k==49);
                down=d;
                if (d) Interlocked.Increment(ref taps);
                return true;
            };
            sink.Release = delegate
            {
                latency = watch.ElapsedMilliseconds - Interlocked.Read(ref sent);
                Assert(r.Release(49));
                afterRelease=taps;
                stopped.Set();
            };
            using (var loop = new InputLoop(delegate {
                owner=Thread.CurrentThread.ManagedThreadId;
                sink.CreateHandle(new CreateParams { Parent=new IntPtr(-3) });
                ready.Set();
            }, delegate {
                long t=watch.ElapsedMilliseconds;
                Assert(r.Tick(t,Keys.Control|Keys.Shift));
                return r.Active ? r.DelayUntilNext(watch.ElapsedMilliseconds) : 1000;
            }, ()=>r.Active, delegate {
                r.Reset();
                sink.DestroyHandle();
            }, ex=>failure=ex))
            {
                loop.Start();
                Assert(ready.WaitOne(2000) && owner!=Thread.CurrentThread.ManagedThreadId);
                loop.Post(()=>r.Press(49,49,watch.ElapsedMilliseconds,Keys.Control|Keys.Shift));
                // No Application.DoEvents or UI callbacks throughout the hold and release.
                Thread.Sleep(2000);
                Interlocked.Exchange(ref sent,watch.ElapsedMilliseconds);
                Assert(PostMessage(sink.Handle,0x8041,IntPtr.Zero,IntPtr.Zero));
                Assert(stopped.WaitOne(500));
                Thread.Sleep(100);
                int count=Interlocked.CompareExchange(ref taps,0,0);
                Console.WriteLine("UI blocked 2s: {0} presses, native release {1} ms, extra presses {2}",count,latency,count-afterRelease);
                Assert(count>100 && count<=210 && afterRelease==count && !down);
                loop.Post(()=>r.Press(49,49,watch.ElapsedMilliseconds,Keys.Control|Keys.Shift));
                Thread.Sleep(120);
                Assert(Interlocked.CompareExchange(ref taps,0,0)>count);
            }
            if (failure!=null) throw failure;
            Assert(!down && !r.Active);
        }

        bool cleaned=false, faulted=false;
        using (var done=new ManualResetEvent(false))
        using (var loop=new InputLoop(()=>{},()=>{throw new InvalidOperationException();},
            ()=>false,()=>{cleaned=true;done.Set();},ex=>faulted=true))
        {
            loop.Start();
            Assert(done.WaitOne(2000));
            loop.Post(()=>{throw new Exception();});
        }
        Assert(cleaned && faulted);
        Console.WriteLine("Input wake, blocked UI, release, restart, forced fault and shutdown PASS");
    }
}
