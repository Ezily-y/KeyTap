using System;
using System.Globalization;

namespace KeyInput
{
    public enum MouseButton
    {
        Left,
        Right,
        Middle,
        X1,
        X2
    }

    public enum HelperSignal
    {
        None,
        Ready,
        MouseReady,
        MouseFailed,
        Fatal
    }

    // Line protocol spoken by vk/dfy_hid.exe over stdin/stdout.
    // Keeping it in one place makes the helper replaceable without touching the router.
    public static class HelperProtocol
    {
        public const string ReleaseAllCommand = "A";
        public const string QuitCommand = "Q";
        static readonly string[] FatalPrefixes =
        {
            "CTX_FAIL",
            "DRIVER_FAIL",
            "CREATE_FAIL",
            "NO_PROFILE"
        };
        static readonly string[] edgeText = CacheKeyCommands();
        static string[] CacheKeyCommands()
        {
            var values = new string[512];
            for (int i = 1; i <= 255; i++)
            {
                values[i] = "U " + i.ToString("X2", CultureInfo.InvariantCulture);
                values[i + 256] = "D " + i.ToString("X2", CultureInfo.InvariantCulture);
            }

            return values;
        }

        public static string KeyCommand(int virtualKey, bool down)
        {
            if (virtualKey < 0 || virtualKey > 0xFF)
                throw new ArgumentOutOfRangeException("virtualKey");
            return edgeText[virtualKey + (down ? 256 : 0)];
        }

        public static string MouseCommand(MouseButton button, bool down)
        {
            return (down ? "MD " : "MU ") + MouseName(button);
        }

        public static string MouseTapCommand(MouseButton button, int milliseconds)
        {
            if (milliseconds < 1)
                milliseconds = 1;
            return "MT " + MouseName(button) + " " + milliseconds.ToString(CultureInfo.InvariantCulture);
        }

        public static string MouseName(MouseButton button)
        {
            switch (button)
            {
                case MouseButton.Left:
                    return "left";
                case MouseButton.Right:
                    return "right";
                case MouseButton.Middle:
                    return "middle";
                case MouseButton.X1:
                    return "x1";
                case MouseButton.X2:
                    return "x2";
                default:
                    throw new ArgumentOutOfRangeException("button");
            }
        }

        public static HelperSignal ParseLine(string raw, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(raw))
                return HelperSignal.None;
            string line = raw.Trim();
            if (line.Length == 0)
                return HelperSignal.None;
            if (line.StartsWith("READY", StringComparison.Ordinal))
                return HelperSignal.Ready;
            if (line.StartsWith("MOUSE_READY", StringComparison.Ordinal))
                return HelperSignal.MouseReady;
            if (line.StartsWith("MOUSE_FAIL", StringComparison.Ordinal) || line.StartsWith("MOUSE_NO", StringComparison.Ordinal))
                return HelperSignal.MouseFailed;
            for (int i = 0; i < FatalPrefixes.Length; i++)
            {
                if (line.StartsWith(FatalPrefixes[i], StringComparison.Ordinal))
                {
                    error = line;
                    return HelperSignal.Fatal;
                }
            }

            return HelperSignal.None;
        }
    }
}
