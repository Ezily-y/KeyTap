using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace KeyInput
{
    // Primary channel: starts vk/dfy_hid.exe, which creates a virtual USB keyboard
    // through HIDMaestro. The helper is started once in the background so its first
    // driver setup does not block the UI; until it is READY the router falls back.
    internal sealed class VirtualKeyboardOutput : IKeyOutput
    {
        const int StartupTimeoutMs = 90000;
        const int OutgoingCapacity = 256;
        readonly string helperPath, workingDirectory;
        readonly object gate = new object ();
        readonly ManualResetEvent readyEvent = new ManualResetEvent(false);
        readonly BlockingCollection<string> outgoing = new BlockingCollection<string>(OutgoingCapacity);
        Process process;
        Thread startThread, stdoutThread, stderrThread, writerThread;
        KeyOutputState state = KeyOutputState.Starting;
        KeyCapabilities capabilities = KeyCapabilities.None;
        string lastError = "";
        bool exitObserved;
        bool disposed;
        public VirtualKeyboardOutput(string helperPath, string workingDirectory)
        {
            this.helperPath = helperPath;
            this.workingDirectory = string.IsNullOrEmpty(workingDirectory) ? Path.GetDirectoryName(helperPath) : workingDirectory;
            writerThread = new Thread(WriterWorker);
            writerThread.IsBackground = true;
            writerThread.Name = "KeyTap virtual keyboard writer";
            writerThread.Start();
            startThread = new Thread(StartWorker);
            startThread.IsBackground = true;
            startThread.Name = "KeyTap virtual keyboard start";
            startThread.Start();
        }

        public string Name
        {
            get
            {
                return "virtual-keyboard";
            }
        }

        public KeyCapabilities Capabilities
        {
            get
            {
                lock (gate)
                    return capabilities;
            }
        }

        public KeyOutputState State
        {
            get
            {
                lock (gate)
                    return state;
            }
        }

        public string LastError
        {
            get
            {
                lock (gate)
                    return lastError;
            }
        }

        public bool IsAvailable
        {
            get
            {
                lock (gate)
                {
                    return !disposed && state == KeyOutputState.Ready && process != null && !exitObserved;
                }
            }
        }

        void StartWorker()
        {
            try
            {
                if (!File.Exists(helperPath))
                {
                    Fail("找不到虚拟键盘组件: " + helperPath);
                    return;
                }

                lock (gate)
                {
                    if (disposed)
                        return;
                }

                var info = new ProcessStartInfo(helperPath)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    WorkingDirectory = workingDirectory,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                Process p;
                try
                {
                    p = Process.Start(info);
                }
                catch (Exception ex)
                {
                    Fail("启动虚拟键盘助手失败: " + ex.Message);
                    return;
                }

                if (p == null)
                {
                    Fail("启动虚拟键盘助手失败");
                    return;
                }

                lock (gate)
                {
                    if (disposed)
                    {
                        try
                        {
                            if (!p.HasExited)
                                p.Kill();
                        }
                        catch
                        {
                        }

                        try
                        {
                            p.Dispose();
                        }
                        catch
                        {
                        }

                        return;
                    }

                    process = p;
                }

                p.EnableRaisingEvents = true;
                p.Exited += OnProcessExited;
                stdoutThread = StartReader(p.StandardOutput, HandleLine, "KeyTap virtual keyboard stdout", HandleOutputClosed);
                stderrThread = StartReader(p.StandardError, HandleErrorLine, "KeyTap virtual keyboard stderr", null);
                readyEvent.WaitOne(StartupTimeoutMs);
                bool ready;
                lock (gate)
                {
                    ready = !disposed && state == KeyOutputState.Ready;
                    if (!ready && state == KeyOutputState.Starting)
                    {
                        state = KeyOutputState.Failed;
                        if (string.IsNullOrEmpty(lastError))
                            lastError = "虚拟键盘助手启动超时";
                    }

                    if (!ready)
                        capabilities = KeyCapabilities.None;
                }

                if (!ready)
                {
                    try
                    {
                        if (!p.HasExited)
                            p.Kill();
                    }
                    catch
                    {
                    }
                }
            }
            catch (Exception ex)
            {
                Fail("虚拟键盘通道启动失败: " + ex.Message);
            }
        }

        void WriterWorker()
        {
            try
            {
                foreach (string line in outgoing.GetConsumingEnumerable())
                {
                    Process p;
                    lock (gate)
                        p = process;
                    if (p == null)
                        continue;
                    try
                    {
                        p.StandardInput.WriteLine(line);
                        p.StandardInput.Flush();
                    }
                    catch (Exception ex)
                    {
                        lock (gate)
                        {
                            if (!disposed)
                            {
                                lastError = "虚拟键盘写入失败: " + ex.Message;
                                state = KeyOutputState.Failed;
                                capabilities = KeyCapabilities.None;
                            }
                        }

                        return;
                    }

                    if (line == HelperProtocol.QuitCommand)
                        return;
                }
            }
            catch
            {
            }
        }

        static Thread StartReader(StreamReader reader, Action<string> onLine, string name, Action onClosed)
        {
            var thread = new Thread((ThreadStart)delegate
            {
                try
                {
                    string line;
                    while ((line = reader.ReadLine()) != null)
                        onLine(line);
                }
                catch
                {
                }

                if (onClosed != null)
                    onClosed();
            });
            thread.IsBackground = true;
            thread.Name = name;
            thread.Start();
            return thread;
        }

        void HandleOutputClosed()
        {
            lock (gate)
            {
                exitObserved = true;
                if (disposed)
                    return;
                if (state == KeyOutputState.Starting || state == KeyOutputState.Ready)
                {
                    state = KeyOutputState.Failed;
                    capabilities = KeyCapabilities.None;
                    if (string.IsNullOrEmpty(lastError))
                        lastError = "虚拟键盘助手已退出";
                }
            }

            readyEvent.Set();
        }

        void HandleLine(string raw)
        {
            string error;
            HelperSignal signal = HelperProtocol.ParseLine(raw, out error);
            bool wake = false;
            lock (gate)
            {
                if (disposed)
                    return;
                switch (signal)
                {
                    case HelperSignal.Ready:
                        if (state == KeyOutputState.Starting || state == KeyOutputState.Ready)
                        {
                            state = KeyOutputState.Ready;
                            capabilities |= KeyCapabilities.Keyboard;
                        }

                        wake = true;
                        break;
                    case HelperSignal.MouseReady:
                        capabilities |= KeyCapabilities.MouseButtons;
                        break;
                    case HelperSignal.MouseFailed:
                        capabilities &= ~KeyCapabilities.MouseButtons;
                        break;
                    case HelperSignal.Fatal:
                        lastError = error ?? raw.Trim();
                        capabilities = KeyCapabilities.None;
                        if (state == KeyOutputState.Starting || state == KeyOutputState.Ready)
                            state = KeyOutputState.Failed;
                        wake = true;
                        break;
                }
            }

            if (wake)
                readyEvent.Set();
        }

        void HandleErrorLine(string raw)
        {
            string line = raw == null ? "" : raw.Trim();
            if (line.Length == 0)
                return;
            string error;
            HelperSignal signal = HelperProtocol.ParseLine(line, out error);
            bool wake = false;
            lock (gate)
            {
                if (disposed)
                    return;
                if (signal == HelperSignal.Fatal)
                {
                    lastError = error ?? line;
                    capabilities = KeyCapabilities.None;
                    if (state == KeyOutputState.Starting || state == KeyOutputState.Ready)
                        state = KeyOutputState.Failed;
                    wake = true;
                }
                else if (string.IsNullOrEmpty(lastError))
                {
                    // Plain diagnostic text on stderr is recorded but does not kill
                    // a healthy helper; a fatal marker or process exit does.
                    lastError = line.Length > 200 ? line.Substring(0, 200) : line;
                }
            }

            if (wake)
                readyEvent.Set();
        }

        void OnProcessExited(object sender, EventArgs e)
        {
            lock (gate)
            {
                exitObserved = true;
                if (disposed)
                    return;
                if (state == KeyOutputState.Starting || state == KeyOutputState.Ready)
                {
                    state = KeyOutputState.Failed;
                    capabilities = KeyCapabilities.None;
                    if (string.IsNullOrEmpty(lastError))
                        lastError = "虚拟键盘助手已退出";
                }
            }

            readyEvent.Set();
        }

        void Fail(string message)
        {
            lock (gate)
            {
                if (disposed)
                    return;
                if (state == KeyOutputState.Starting || state == KeyOutputState.Ready)
                {
                    state = KeyOutputState.Failed;
                    capabilities = KeyCapabilities.None;
                }

                lastError = message;
            }

            readyEvent.Set();
        }

        public bool SupportsVirtualKey(int virtualKey)
        {
            return virtualKey > 0 && virtualKey <= 0xFF;
        }

        public bool SendKey(int virtualKey, int scanCode, bool down)
        {
            if (!SupportsVirtualKey(virtualKey))
                return false;
            lock (gate)
            {
                if (!IsAvailableLocked())
                    return false;
                return EnqueueLocked(HelperProtocol.KeyCommand(virtualKey, down));
            }
        }

        public bool SendMouseButton(MouseButton button, bool down)
        {
            if (!Enum.IsDefined(typeof(MouseButton), button))
                return false;
            lock (gate)
            {
                if (!IsAvailableLocked())
                    return false;
                if ((capabilities & KeyCapabilities.MouseButtons) != KeyCapabilities.MouseButtons)
                    return false;
                return EnqueueLocked(HelperProtocol.MouseCommand(button, down));
            }
        }

        bool EnqueueLocked(string command)
        {
            try
            {
                if (outgoing.TryAdd(command))
                    return true;
            }
            catch (InvalidOperationException)
            {
            }

            if (!disposed)
            {
                lastError = "虚拟键盘写入队列已满或已关闭";
                state = KeyOutputState.Failed;
                capabilities = KeyCapabilities.None;
            }

            return false;
        }

        bool IsAvailableLocked()
        {
            return !disposed && state == KeyOutputState.Ready && process != null && !exitObserved && !SafeHasExited(process);
        }

        static bool SafeHasExited(Process p)
        {
            try
            {
                return p.HasExited;
            }
            catch
            {
                return true;
            }
        }

        public void ReleaseAll()
        {
            lock (gate)
            {
                if (process == null || exitObserved || disposed)
                    return;
                // Discard queued presses before emergency release, even if the queue was full.
                string pending;
                while (outgoing.TryTake(out pending)) { }
                EnqueueLocked(HelperProtocol.ReleaseAllCommand);
            }
        }

        public void Dispose()
        {
            Process p;
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                state = KeyOutputState.Disposed;
                capabilities = KeyCapabilities.None;
                p = process;
            }

            if (p != null && !SafeHasExited(p))
            {
                try
                {
                    outgoing.TryAdd(HelperProtocol.ReleaseAllCommand);
                }
                catch
                {
                }

                try
                {
                    outgoing.TryAdd(HelperProtocol.QuitCommand);
                }
                catch
                {
                }
            }

            try
            {
                outgoing.CompleteAdding();
            }
            catch
            {
            }

            readyEvent.Set();
            if (p != null)
            {
                try
                {
                    if (!p.WaitForExit(3000))
                        p.Kill();
                }
                catch
                {
                }

                try
                {
                    p.StandardInput.Close();
                }
                catch
                {
                }

                try
                {
                    p.WaitForExit(1000);
                }
                catch
                {
                }
            }

            JoinQuietly(startThread);
            JoinQuietly(writerThread);
            JoinQuietly(stdoutThread);
            JoinQuietly(stderrThread);
            try
            {
                if (p != null)
                    p.Dispose();
            }
            catch
            {
            }
        }

        static void JoinQuietly(Thread thread)
        {
            if (thread == null || thread == Thread.CurrentThread)
                return;
            try
            {
                thread.Join(1000);
            }
            catch
            {
            }
        }
    }
}
