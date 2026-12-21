using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace KeyInput
{
    // Fallback channel: win32u!NtUserInjectKeyboardInput. No helper process and no
    // driver, but keyboard keys only. Mouse buttons are refused here on purpose.
    internal sealed class Win32uOutput : IKeyOutput
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct NativeKeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public IntPtr ExtraInfo;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        delegate IntPtr InjectKeyboardInputFn(ref NativeKeyboardInput input, uint count);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr LoadLibrary(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi, SetLastError = true)]
        static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll")]
        static extern bool FreeLibrary(IntPtr module);
        [DllImport("user32.dll")]
        static extern uint MapVirtualKey(uint code, uint mapType);
        const uint KeyEventExtendedKey = 0x0001;
        const uint KeyEventKeyUp = 0x0002;
        const uint KeyEventScanCode = 0x0008;
        static readonly HashSet<int> ExtendedKeys = new HashSet<int>
        {
            33,
            34,
            35,
            36,
            37,
            38,
            39,
            40,
            44,
            45,
            46,
            91,
            92,
            111,
            144,
            163,
            165
        };
        readonly object gate = new object ();
        readonly HashSet<int> downKeys = new HashSet<int>();
        IntPtr module;
        InjectKeyboardInputFn inject;
        bool resolved;
        bool disposed;
        KeyOutputState state = KeyOutputState.Starting;
        string lastError = "";
        public string Name
        {
            get
            {
                return "win32u";
            }
        }

        public KeyCapabilities Capabilities
        {
            get
            {
                return EnsureLoaded() ? KeyCapabilities.Keyboard : KeyCapabilities.None;
            }
        }

        public KeyOutputState State
        {
            get
            {
                EnsureLoaded();
                lock (gate)
                    return state;
            }
        }

        public string LastError
        {
            get
            {
                EnsureLoaded();
                lock (gate)
                    return lastError;
            }
        }

        public bool IsAvailable
        {
            get
            {
                if (!EnsureLoaded())
                    return false;
                lock (gate)
                    return !disposed && state == KeyOutputState.Ready && inject != null;
            }
        }

        bool EnsureLoaded()
        {
            lock (gate)
            {
                if (disposed)
                    return false;
                if (resolved)
                    return inject != null;
                resolved = true;
                try
                {
                    module = LoadLibrary("win32u.dll");
                    if (module == IntPtr.Zero)
                    {
                        lastError = "win32u.dll 加载失败";
                        state = KeyOutputState.Failed;
                        return false;
                    }

                    IntPtr address = GetProcAddress(module, "NtUserInjectKeyboardInput");
                    if (address == IntPtr.Zero)
                    {
                        lastError = "系统不支持 NtUserInjectKeyboardInput";
                        state = KeyOutputState.Failed;
                        return false;
                    }

                    inject = (InjectKeyboardInputFn)Marshal.GetDelegateForFunctionPointer(address, typeof(InjectKeyboardInputFn));
                    state = KeyOutputState.Ready;
                    return true;
                }
                catch (Exception ex)
                {
                    lastError = "win32u 初始化失败: " + ex.Message;
                    state = KeyOutputState.Failed;
                    inject = null;
                    return false;
                }
            }
        }

        // Mouse virtual keys (L/R/M/X1/X2) are not keyboard input and are not
        // available through this fallback channel.
        public bool SupportsVirtualKey(int virtualKey)
        {
            return virtualKey > 0 && virtualKey <= 0xFE && virtualKey != 1 && virtualKey != 2 && virtualKey != 4 && virtualKey != 5 && virtualKey != 6;
        }

        internal static NativeKeyboardInput BuildInput(int virtualKey, bool down)
        {
            ushort scan = (ushort)(MapVirtualKey((uint)virtualKey, 0) & 0xFF);
            uint flags = down ? KeyEventScanCode : (KeyEventScanCode | KeyEventKeyUp);
            if (ExtendedKeys.Contains(virtualKey))
                flags |= KeyEventExtendedKey;
            return new NativeKeyboardInput
            {
                VirtualKey = 0,
                ScanCode = scan,
                Flags = flags,
                Time = 0,
                ExtraInfo = IntPtr.Zero
            };
        }

        public bool SendKey(int virtualKey, int scanCode, bool down)
        {
            if (!SupportsVirtualKey(virtualKey))
                return false;
            if (!EnsureLoaded())
                return false;
            InjectKeyboardInputFn fn;
            lock (gate)
            {
                if (disposed || inject == null)
                    return false;
                fn = inject;
            }

            NativeKeyboardInput input = BuildInput(virtualKey, down);
            if (input.ScanCode == 0)
                return false;
            IntPtr result;
            try
            {
                result = fn(ref input, 1);
            }
            catch (Exception ex)
            {
                lock (gate)
                {
                    lastError = "win32u 注入调用失败: " + ex.Message;
                    state = KeyOutputState.Failed;
                    inject = null;
                }

                return false;
            }

            // Despite the Nt* name, this win32u export returns a BOOL-like value
            // (0 on failure, non-zero on success), not an NTSTATUS. Verified on
            // Windows 11: count=0 returns 0; a valid injection returns 1.
            bool ok = result != IntPtr.Zero;
            lock (gate)
            {
                if (disposed)
                    return ok;
                if (ok)
                {
                    if (down)
                        downKeys.Add(virtualKey);
                    else
                        downKeys.Remove(virtualKey);
                }
                else
                {
                    lastError = "win32u 注入未成功";
                }
            }

            return ok;
        }

        public bool SendMouseButton(MouseButton button, bool down)
        {
            return false;
        }

        public void ReleaseAll()
        {
            if (!EnsureLoaded())
                return;
            List<int> keys;
            lock (gate)
                keys = new List<int>(downKeys);
            for (int i = 0; i < keys.Count; i++)
                SendKey(keys[i], 0, false);
        }

        public void Dispose()
        {
            if (IsAvailable)
                ReleaseAll();
            IntPtr handle;
            lock (gate)
            {
                if (disposed)
                    return;
                disposed = true;
                state = KeyOutputState.Disposed;
                inject = null;
                downKeys.Clear();
                handle = module;
                module = IntPtr.Zero;
            }

            if (handle != IntPtr.Zero)
            {
                try
                {
                    FreeLibrary(handle);
                }
                catch
                {
                }
            }
        }
    }
}
