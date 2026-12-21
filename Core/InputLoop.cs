using System;
using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

// Raw keyboard input and the mouse hook share this message pump.
// Sleep until a message, a command, or the next input deadline. No UI callbacks.
internal sealed class InputLoop : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    struct Msg
    {
        public IntPtr hwnd;
        public uint message;
        public UIntPtr wParam;
        public IntPtr lParam;
        public uint time;
        public int x, y;
        public uint reserved;
    }
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern bool PeekMessage(out Msg msg, IntPtr hwnd, uint min, uint max, uint remove);
    [DllImport("user32.dll", CharSet=CharSet.Unicode)]
    static extern IntPtr DispatchMessage(ref Msg msg);
    [DllImport("user32.dll",SetLastError=true)]
    static extern uint MsgWaitForMultipleObjectsEx(uint count, ref WaitSet handles, uint ms, uint mask, uint flags);
    [DllImport("winmm.dll")] static extern uint timeBeginPeriod(uint ms);
    [DllImport("winmm.dll")] static extern uint timeEndPeriod(uint ms);
    // A one-shot waitable timer shares the same wait with WM_INPUT and wake.
    // Never Sleep/spin past an arriving key-up. Fall back on older systems.
    [DllImport("kernel32.dll",EntryPoint="CreateWaitableTimerExW")]
    static extern IntPtr NewTimer(IntPtr attributes,IntPtr name,uint flags,uint access);
    [DllImport("kernel32.dll")]
    static extern bool SetWaitableTimer(IntPtr timer,ref long due,int period,IntPtr cb,IntPtr arg,bool resume);
    [DllImport("kernel32.dll")]
    static extern bool CloseHandle(IntPtr handle);
    [StructLayout(LayoutKind.Sequential)]
    struct WaitSet { internal IntPtr command, timer; }
    readonly ConcurrentQueue<Action> commands = new ConcurrentQueue<Action>();
    readonly AutoResetEvent wake = new AutoResetEvent(false);
    readonly Thread thread;
    readonly Action start, finish;
    readonly Func<int> step;
    readonly Func<bool> active;
    readonly Action<Exception> fault;
    volatile bool quitting;
    public bool OnThread { get { return Thread.CurrentThread == thread; } }

    public InputLoop(Action start, Func<int> step, Func<bool> active, Action finish, Action<Exception> fault)
    {
        this.start=start;
        this.step=step;
        this.active=active;
        this.finish=finish;
        this.fault=fault;
        thread = new Thread(Run) { IsBackground=true, Name="FrostBell input" };
        // Give the input pump one scheduling step over ordinary render workers.
        thread.Priority=ThreadPriority.AboveNormal;
        thread.SetApartmentState(ApartmentState.STA);
    }

    public void Start() { thread.Start(); }

    public void Post(Action command)
    {
        lock (wake)
        {
            if (quitting) return;
            commands.Enqueue(command);
            wake.Set();
        }
    }

    void Run()
    {
        bool highRes=false;
        var handles=new WaitSet();
        try
        {
            handles.command=wake.SafeWaitHandle.DangerousGetHandle();
            try { handles.timer=NewTimer(IntPtr.Zero,IntPtr.Zero,2,0x100002); }
            catch(EntryPointNotFoundException) {}
            Msg msg;
            PeekMessage(out msg,IntPtr.Zero,0,0,0);
            start();
            while (!quitting)
            {
                Action work;
                for (int n=0; n<32 && !quitting && commands.TryDequeue(out work); n++) work();
                for (int n=0; n<64 && !quitting && PeekMessage(out msg,IntPtr.Zero,0,0,1); n++)
                {
                    if (msg.message==0x12) throw new InvalidOperationException("Input pump stopped");
                    DispatchMessage(ref msg);
                }
                if (quitting) break;
                int delay = step();
                bool needed = active();
                if (needed && handles.timer==IntPtr.Zero && !highRes) highRes=timeBeginPeriod(1)==0;
                else if (!needed && highRes) { timeEndPeriod(1); highRes=false; }
                if (!commands.IsEmpty) continue;
                // QS_ALLINPUT, MWMO_INPUTAVAILABLE
                uint count=1, timeout=(uint)Math.Max(1,delay);
                if(needed && handles.timer!=IntPtr.Zero){
                    long due=-(long)timeout*10000;
                    if(SetWaitableTimer(handles.timer,ref due,0,IntPtr.Zero,IntPtr.Zero,false)){
                        count=2;
                        timeout+=20; // bounded fallback if a timer signal is lost
                    } else { CloseHandle(handles.timer); handles.timer=IntPtr.Zero; }
                }
                if (MsgWaitForMultipleObjectsEx(count,ref handles,timeout,0x04ff,4)==uint.MaxValue)
                    throw new Win32Exception();
            }
        }
        catch (Exception ex) { fault(ex); }
        finally
        {
            lock (wake) quitting=true;
            try { finish(); }
            catch (Exception ex) { fault(ex); }
            if (highRes) timeEndPeriod(1);
            if(handles.timer!=IntPtr.Zero)CloseHandle(handles.timer);
            wake.Dispose();
        }
    }

    public void Dispose()
    {
        lock (wake)
        {
            if (!quitting) { quitting=true; wake.Set(); }
        }
        if (!OnThread) thread.Join();
    }
}
