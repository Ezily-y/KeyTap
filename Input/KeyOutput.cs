using System;
using System.IO;

namespace KeyInput
{
    [Flags]
    public enum KeyCapabilities
    {
        None = 0,
        Keyboard = 1,
        MouseButtons = 2
    }

    public enum KeyOutputState
    {
        Starting,
        Ready,
        Failed,
        Disposed
    }

    // One low-level key output channel. The application layer only talks to this
    // interface (through KeyOutputRouter), never to a driver or helper directly.
    public interface IKeyOutput : IDisposable
    {
        string Name { get; }

        KeyCapabilities Capabilities { get; }

        KeyOutputState State { get; }

        string LastError { get; }

        bool IsAvailable { get; }

        bool SupportsVirtualKey(int virtualKey);
        bool SendKey(int virtualKey, int scanCode, bool down);
        bool SendMouseButton(MouseButton button, bool down);
        void ReleaseAll();
    }

    // Primary channel first, fallback second. Mouse buttons never go to a channel
    // that does not advertise MouseButtons, so the win32u fallback stays keyboard only.
    public sealed class KeyOutputRouter : IDisposable
    {
        readonly IKeyOutput primary, fallback;
        bool disposed;
        public KeyOutputRouter(IKeyOutput primary, IKeyOutput fallback)
        {
            if (primary == null && fallback == null)
                throw new ArgumentNullException("primary");
            this.primary = primary;
            this.fallback = fallback;
        }

        // Raised just before a key event is written to the primary (virtual keyboard)
        // channel, so the hook can recognise its own hardware-like events.
        public event Action<int, bool> BeforePrimarySend;
        // Raised when the primary send failed and the event is being sent through
        // the fallback instead, so the hook can drop the unused self-event credit.
        public event Action<int, bool> PrimarySendFailed;
        public string ActiveName
        {
            get
            {
                if (CanUse(primary, KeyCapabilities.Keyboard))
                    return primary.Name;
                if (CanUse(fallback, KeyCapabilities.Keyboard))
                    return fallback.Name;
                return "none";
            }
        }

        // Until its release, each key belongs to the device that sent the down.
        readonly IKeyOutput[] owners = new IKeyOutput[256];
        public bool SendKey(int virtualKey, int scanCode, bool down)
        {
            if (disposed || virtualKey < 1 || virtualKey >= owners.Length)
                return false;
            var owner = owners[virtualKey];
            if (!down)
                owners[virtualKey] = null;
            if ((owner == null || owner != fallback) && Supports(primary, KeyCapabilities.Keyboard, virtualKey))
            {
                var before = BeforePrimarySend;
                // The first physical down is not a bit on the virtual device.
                // Its initial up does not emit a new HID transition.
                bool expect = down || owner == primary;
                if (expect && before != null)
                    before(virtualKey, down);
                if (primary.SendKey(virtualKey, scanCode, down))
                {
                    if (down)
                        owners[virtualKey] = primary;
                    return true;
                }

                var failed = PrimarySendFailed;
                if (expect && failed != null)
                    failed(virtualKey, down);
            }

            if (!down && owner != null && owner == primary)
            {
                // A fallback key-up cannot clear the original device.
                ReleaseAll();
                return false;
            }

            if (!Supports(fallback, KeyCapabilities.Keyboard, virtualKey) || !fallback.SendKey(virtualKey, scanCode, down))
                return false;
            if (down)
                owners[virtualKey] = fallback;
            return true;
        }

        public bool SendMouseButton(MouseButton button, bool down)
        {
            if (disposed)
                return false;
            if (!CanUse(primary, KeyCapabilities.MouseButtons))
                return false;
            return primary.SendMouseButton(button, down);
        }

        public void ReleaseAll()
        {
            Array.Clear(owners, 0, owners.Length);
            if (disposed)
                return;
            try
            {
                if (primary != null)
                    primary.ReleaseAll();
            }
            catch
            {
            }

            try
            {
                if (fallback != null)
                    fallback.ReleaseAll();
            }
            catch
            {
            }
        }

        bool CanUse(IKeyOutput output, KeyCapabilities need)
        {
            return output != null && output.IsAvailable && (output.Capabilities & need) == need;
        }

        bool Supports(IKeyOutput output, KeyCapabilities need, int virtualKey)
        {
            return CanUse(output, need) && output.SupportsVirtualKey(virtualKey);
        }

        public void Dispose()
        {
            if (disposed)
                return;
            disposed = true;
            try
            {
                if (primary != null)
                    primary.Dispose();
            }
            catch
            {
            }

            try
            {
                if (fallback != null)
                    fallback.Dispose();
            }
            catch
            {
            }
        }
    }

    public static class KeyOutputFactory
    {
        public static KeyOutputRouter CreateDefault(string baseDirectory)
        {
            if (string.IsNullOrEmpty(baseDirectory))
                baseDirectory = AppDomain.CurrentDomain.BaseDirectory;
            try
            {
                string vkDirectory = Path.Combine(baseDirectory, "vk");
                var virtualKeyboard = new VirtualKeyboardOutput(Path.Combine(vkDirectory, "dfy_hid.exe"), baseDirectory);
                return new KeyOutputRouter(virtualKeyboard, new Win32uOutput());
            }
            catch
            {
                // Even if the virtual keyboard channel cannot be constructed at all,
                // the win32u fallback still gives the application a keyboard path.
                return new KeyOutputRouter(null, new Win32uOutput());
            }
        }
    }
}
