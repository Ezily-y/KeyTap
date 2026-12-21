using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Principal;
using System.Threading;
using HIDMaestro;

namespace DfyHid {
    // Virtual keyboard/mouse helper built on the upstream HIDMaestro SDK.
    // Protocol (one line per command on stdin, ASCII):
    //   D XX / U XX   key down/up, XX = Windows virtual-key code in hex
    //   P XX MS       press for MS milliseconds
    //   MD name / MU name / MT name MS   mouse button down/up/tap
    //                   name = left|right|middle|x1|x2
    //   A             release every held key and mouse button
    //   Q             release everything and quit
    // stdout: READY, MOUSE_READY, MOUSE_FAIL / MOUSE_NO
    // stderr: CTX_FAIL / DRIVER_FAIL / CREATE_FAIL / NO_PROFILE ...
    internal static class Program {
        const string KeyboardProfile = "hp-usb-keyboard";
        const string MouseProfile = "logitech-gaming-mouse-g502";

        static HMController keyboard;
        static HMController mouse;
        static readonly HashSet<HMKey> heldKeys = new HashSet<HMKey>();
        static HMKeyModifiers heldModifiers = HMKeyModifiers.None;
        static HMMouseButtons heldMouse = HMMouseButtons.None;

        static int Main(string[] args) {
            if (args.Length > 0 && args[0] == "--selftest") return SelfTest();
            try {
                if (!IsAdministrator()) {
                    Console.Error.WriteLine("CREATE_FAIL administrator privileges required");
                    return 1;
                }
                using (var ctx = new HMContext()) {
                    ctx.LoadDefaultProfiles();
                    HMProfile keyboardProfile = ctx.GetProfile(KeyboardProfile);
                    if (keyboardProfile == null) {
                        Console.Error.WriteLine("NO_PROFILE " + KeyboardProfile);
                        return 1;
                    }
                    try {
                        ctx.InstallDriver();
                    } catch (Exception ex) {
                        Console.Error.WriteLine("DRIVER_FAIL " + OneLine(ex.Message));
                        return 1;
                    }
                    try {
                        keyboard = ctx.CreateController(keyboardProfile);
                    } catch (Exception ex) {
                        Console.Error.WriteLine("CREATE_FAIL " + OneLine(ex.Message));
                        return 1;
                    }
                    using (keyboard) {
                        WriteOut("READY");
                        HMController mouseController = null;
                        try {
                            HMProfile mouseProfile = ctx.GetProfile(MouseProfile);
                            if (mouseProfile == null) {
                                WriteOut("MOUSE_NO");
                            } else {
                                mouseController = ctx.CreateController(mouseProfile);
                                mouse = mouseController;
                                WriteOut("MOUSE_READY");
                            }
                        } catch (Exception ex) {
                            WriteOut("MOUSE_FAIL " + OneLine(ex.Message));
                        }
                        try {
                            RunLoop();
                        } finally {
                            ReleaseAll();
                            mouse = null;
                            if (mouseController != null) {
                                try { mouseController.Dispose(); } catch { }
                            }
                        }
                    }
                }
                return 0;
            } catch (Exception ex) {
                Console.Error.WriteLine("CTX_FAIL " + OneLine(ex.Message));
                return 1;
            }
        }

        static void RunLoop() {
            while (true) {
                string raw = Console.ReadLine();
                if (raw == null) break;
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line == "Q") break;
                if (line == "A") {
                    ReleaseAll();
                    continue;
                }
                string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                if (parts.Length < 2) continue;
                try {
                    switch (parts[0]) {
                        case "D":
                        case "U":
                        case "P":
                            HandleKey(parts);
                            break;
                        case "MD":
                        case "MU":
                        case "MT":
                            HandleMouse(parts);
                            break;
                    }
                } catch (Exception ex) {
                    Console.Error.WriteLine("CTX_FAIL " + OneLine(ex.Message));
                    Console.Error.Flush();
                }
            }
        }

        static void HandleKey(string[] parts) {
            int vk;
            if (!int.TryParse(parts[1], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out vk)) return;
            if (parts[0] == "D") {
                KeyDown(vk);
            } else if (parts[0] == "U") {
                KeyUp(vk);
            } else {
                int ms = 20;
                if (parts.Length >= 3) int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ms);
                if (ms < 1) ms = 1;
                KeyDown(vk);
                Thread.Sleep(ms);
                KeyUp(vk);
            }
        }

        static void HandleMouse(string[] parts) {
            HMMouseButtons button;
            if (!TryMouseButton(parts[1], out button)) return;
            if (parts[0] == "MD") {
                MouseDown(button);
            } else if (parts[0] == "MU") {
                MouseUp(button);
            } else {
                int ms = 20;
                if (parts.Length >= 3) int.TryParse(parts[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out ms);
                if (ms < 1) ms = 1;
                MouseDown(button);
                Thread.Sleep(ms);
                MouseUp(button);
            }
        }

        static void KeyDown(int vk) {
            if (keyboard == null) return;
            HMKey key;
            HMKeyModifiers modifier;
            if (!TryResolveKey(vk, out key, out modifier)) return;
            if (modifier != HMKeyModifiers.None) {
                heldModifiers |= modifier;
            } else {
                heldKeys.Add(key);
            }
            SubmitKeyboard();
        }

        static void KeyUp(int vk) {
            if (keyboard == null) return;
            HMKey key;
            HMKeyModifiers modifier;
            if (!TryResolveKey(vk, out key, out modifier)) return;
            if (modifier != HMKeyModifiers.None) {
                heldModifiers &= ~modifier;
            } else {
                heldKeys.Remove(key);
            }
            SubmitKeyboard();
        }

        static void SubmitKeyboard() {
            if (keyboard == null) return;
            HMKey[] keys = new HMKey[heldKeys.Count];
            heldKeys.CopyTo(keys);
            Array.Sort(keys);
            keyboard.SubmitKeyboard(heldModifiers, keys);
        }

        static void MouseDown(HMMouseButtons button) {
            if (mouse == null) return;
            heldMouse |= button;
            SubmitMouse();
        }

        static void MouseUp(HMMouseButtons button) {
            if (mouse == null) return;
            heldMouse &= ~button;
            SubmitMouse();
        }

        static void SubmitMouse() {
            if (mouse == null) return;
            var state = new HMMouseState { Buttons = heldMouse, X = 0, Y = 0, Wheel = 0, Pan = 0 };
            mouse.SubmitMouse(in state);
        }

        static void ReleaseAll() {
            heldKeys.Clear();
            heldModifiers = HMKeyModifiers.None;
            heldMouse = HMMouseButtons.None;
            try { if (keyboard != null) keyboard.SubmitKeyboard(HMKeyModifiers.None, Array.Empty<HMKey>()); } catch { }
            try {
                if (mouse != null) {
                    var state = new HMMouseState { Buttons = HMMouseButtons.None };
                    mouse.SubmitMouse(in state);
                }
            } catch { }
        }

        static bool TryMouseButton(string name, out HMMouseButtons button) {
            switch (name) {
                case "left": button = HMMouseButtons.Left; return true;
                case "right": button = HMMouseButtons.Right; return true;
                case "middle": button = HMMouseButtons.Middle; return true;
                case "x1": button = HMMouseButtons.Back; return true;
                case "x2": button = HMMouseButtons.Forward; return true;
                default: button = HMMouseButtons.None; return false;
            }
        }

        static bool TryResolveKey(int vk, out HMKey key, out HMKeyModifiers modifier) {
            key = HMKey.None;
            modifier = HMKeyModifiers.None;

            if (vk >= 0x41 && vk <= 0x5A) { key = (HMKey)(0x04 + (vk - 0x41)); return true; }
            if (vk >= 0x31 && vk <= 0x39) { key = (HMKey)(0x1E + (vk - 0x31)); return true; }
            if (vk >= 0x70 && vk <= 0x7B) { key = (HMKey)(0x3A + (vk - 0x70)); return true; }
            if (vk >= 0x7C && vk <= 0x87) { key = (HMKey)(0x68 + (vk - 0x7C)); return true; }
            if (vk >= 0x60 && vk <= 0x69) {
                key = (HMKey)(vk == 0x60 ? 0x62 : 0x59 + (vk - 0x61));
                return true;
            }

            switch (vk) {
                case 0x30: key = (HMKey)0x27; return true; // 0
                case 0x20: key = (HMKey)0x2C; return true; // Space
                case 0x0D: key = (HMKey)0x28; return true; // Enter
                case 0x1B: key = (HMKey)0x29; return true; // Escape
                case 0x09: key = (HMKey)0x2B; return true; // Tab
                case 0x08: key = (HMKey)0x2A; return true; // Backspace
                case 0x14: key = (HMKey)0x39; return true; // CapsLock
                case 0x90: key = (HMKey)0x53; return true; // NumLock
                case 0x91: key = (HMKey)0x47; return true; // ScrollLock
                case 0x2C: key = (HMKey)0x46; return true; // PrintScreen
                case 0x13: key = (HMKey)0x48; return true; // Pause
                case 0x5D: key = (HMKey)0x65; return true; // Application

                case 0xBD: key = (HMKey)0x2D; return true; // -
                case 0xBB: key = (HMKey)0x2E; return true; // =
                case 0xDB: key = (HMKey)0x2F; return true; // [
                case 0xDD: key = (HMKey)0x30; return true; // ]
                case 0xDC: key = (HMKey)0x31; return true; // backslash
                case 0xBA: key = (HMKey)0x33; return true; // ;
                case 0xDE: key = (HMKey)0x34; return true; // '
                case 0xC0: key = (HMKey)0x35; return true; // `
                case 0xBC: key = (HMKey)0x36; return true; // ,
                case 0xBE: key = (HMKey)0x37; return true; // .
                case 0xBF: key = (HMKey)0x38; return true; // /

                case 0x21: key = (HMKey)0x4B; return true; // PageUp
                case 0x22: key = (HMKey)0x4E; return true; // PageDown
                case 0x23: key = (HMKey)0x4D; return true; // End
                case 0x24: key = (HMKey)0x4A; return true; // Home
                case 0x25: key = (HMKey)0x50; return true; // Left
                case 0x26: key = (HMKey)0x52; return true; // Up
                case 0x27: key = (HMKey)0x4F; return true; // Right
                case 0x28: key = (HMKey)0x51; return true; // Down
                case 0x2D: key = (HMKey)0x49; return true; // Insert
                case 0x2E: key = (HMKey)0x4C; return true; // Delete

                case 0x6A: key = (HMKey)0x55; return true; // keypad *
                case 0x6B: key = (HMKey)0x57; return true; // keypad +
                case 0x6D: key = (HMKey)0x56; return true; // keypad -
                case 0x6E: key = (HMKey)0x63; return true; // keypad .
                case 0x6F: key = (HMKey)0x54; return true; // keypad /

                case 0xA0: modifier = HMKeyModifiers.LeftShift; return true;
                case 0xA1: modifier = HMKeyModifiers.RightShift; return true;
                case 0xA2: modifier = HMKeyModifiers.LeftControl; return true;
                case 0xA3: modifier = HMKeyModifiers.RightControl; return true;
                case 0xA4: modifier = HMKeyModifiers.LeftAlt; return true;
                case 0xA5: modifier = HMKeyModifiers.RightAlt; return true;
                case 0x5B: modifier = HMKeyModifiers.LeftGui; return true;
                case 0x5C: modifier = HMKeyModifiers.RightGui; return true;
            }
            return false;
        }

        static int SelfTest() {
            using (var ctx = new HMContext()) {
                ctx.LoadDefaultProfiles();
                bool hasKeyboard = ctx.GetProfile(KeyboardProfile) != null;
                bool hasMouse = ctx.GetProfile(MouseProfile) != null;
                HMKey key;
                HMKeyModifiers mod;
                bool mapping = TryResolveKey(0x51, out key, out mod) && key == HMKey.Q &&
                               TryResolveKey(0xC0, out key, out mod) && key == HMKey.Grave &&
                               TryResolveKey(0x31, out key, out mod) && key == HMKey.D1 &&
                               TryResolveKey(0xA0, out key, out mod) && mod == HMKeyModifiers.LeftShift;
                HMMouseButtons button;
                bool mouseMap = TryMouseButton("middle", out button) && button == HMMouseButtons.Middle &&
                                TryMouseButton("x1", out button) && button == HMMouseButtons.Back &&
                                TryMouseButton("x2", out button) && button == HMMouseButtons.Forward;
                Console.WriteLine("profiles keyboard=" + hasKeyboard + " mouse=" + hasMouse + " mapping=" + mapping + " mouseMap=" + mouseMap);
                return hasKeyboard && hasMouse && mapping && mouseMap ? 0 : 1;
            }
        }

        static bool IsAdministrator() {
            try {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                    return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
            } catch {
                return false;
            }
        }

        static void WriteOut(string line) {
            Console.Out.WriteLine(line);
            Console.Out.Flush();
        }

        static string OneLine(string text) {
            if (string.IsNullOrEmpty(text)) return "";
            string one = text.Replace('\r', ' ').Replace('\n', ' ');
            return one.Length > 160 ? one.Substring(0, 160) : one;
        }
    }
}
