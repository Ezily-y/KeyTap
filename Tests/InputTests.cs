using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using KeyInput;

sealed class FakeOutput : IKeyOutput
{
    public string Name { get; set; }
    public KeyCapabilities Capabilities { get; set; }
    public KeyOutputState State { get; set; }
    public string LastError { get; set; }

    public bool Available;
    public bool FailSend;
    public bool Supports = true;
    public readonly List<string> Calls = new List<string>();
    public FakeOutput()
    {
        State = KeyOutputState.Ready;
        LastError = "";
        Available = true;
    }

    public bool IsAvailable
    {
        get
        {
            return Available && State == KeyOutputState.Ready;
        }
    }

    public bool SupportsVirtualKey(int virtualKey)
    {
        return Supports;
    }

    public bool SendKey(int virtualKey, int scanCode, bool down)
    {
        Calls.Add("key:" + virtualKey + ":" + (down ? "D" : "U"));
        return !FailSend;
    }

    public bool SendMouseButton(MouseButton button, bool down)
    {
        Calls.Add("mouse:" + button + ":" + (down ? "D" : "U"));
        return !FailSend;
    }

    public void ReleaseAll()
    {
        Calls.Add("release");
    }

    public void Dispose()
    {
        State = KeyOutputState.Disposed;
    }
}

static class InputTests
{
    static void Check(bool ok, [CallerLineNumber] int line = 0)
    {
        if (!ok)
        {
            Console.WriteLine("FAILED input " + line);
            Environment.Exit(1);
        }
    }

    public static void Run()
    {
        RouterTests();
        GuardTests();
        ProtocolTests();
        FallbackTests();
        Console.WriteLine("Input PASS");
    }

    static void RouterTests()
    {
        var primary = new FakeOutput
        {
            Name = "primary",
            Capabilities = KeyCapabilities.Keyboard | KeyCapabilities.MouseButtons
        };
        var fallback = new FakeOutput
        {
            Name = "fallback",
            Capabilities = KeyCapabilities.Keyboard
        };
        var order = new List<string>();
        var failedCredits = new List<string>();
        using (var router = new KeyOutputRouter(primary, fallback))
        {
            router.BeforePrimarySend += (vk, down) => order.Add("before:" + vk + ":" + (down ? "D" : "U"));
            router.PrimarySendFailed += (vk, down) => failedCredits.Add(vk + ":" + (down ? "D" : "U"));
            Check(router.ActiveName == "primary");
            Check(router.SendKey(81, 16, true));
            Check(order.Count == 1 && order[0] == "before:81:D");
            Check(string.Join(",", primary.Calls.ToArray()) == "key:81:D");
            Check(fallback.Calls.Count == 0);
            Check(router.SendMouseButton(MouseButton.Middle, true));
            Check(string.Join(",", primary.Calls.ToArray()) == "key:81:D,mouse:Middle:D");
            Check(fallback.Calls.Count == 0);
            primary.Available = false;
            Check(router.ActiveName == "fallback");
            Check(!router.SendKey(81, 16, false));
            Check(primary.Calls.Contains("release"));
            primary.Calls.Clear();
            fallback.Calls.Clear();
            Check(router.SendKey(70, 33, true));
            primary.Available = true;
            Check(router.SendKey(81, 16, true));
            Check(router.SendKey(70, 33, false));
            Check(router.SendKey(81, 16, false));
            Check(string.Join(",", fallback.Calls) == "key:70:D,key:70:U");
            Check(string.Join(",", primary.Calls) == "key:81:D,key:81:U");
            primary.Calls.Clear();
            primary.FailSend = true;
            fallback.Calls.Clear();
            Check(router.SendKey(69, 18, true));
            Check(string.Join(",", primary.Calls.ToArray()) == "key:69:D");
            Check(string.Join(",", fallback.Calls.ToArray()) == "key:69:D");
            Check(string.Join(",", failedCredits.ToArray()) == "69:D");
            primary.FailSend = false;
            fallback.Supports = false;
            primary.Available = false;
            Check(!router.SendKey(4, 0, true));
            router.ReleaseAll();
            Check(primary.Calls.Contains("release") && fallback.Calls.Contains("release"));
        }

        Check(primary.State == KeyOutputState.Disposed && fallback.State == KeyOutputState.Disposed);
    }

    static void GuardTests()
    {
        long now = 0;
        var guard = new SelfKeyGuard(300, () => now);
        guard.Expect(81, true);
        guard.Expect(69, false);
        Check(!guard.ConsumeHook(81, true));
        Check(guard.ConsumeHook(69, true) && guard.ConsumeHook(81, false));
        Check(!guard.ConsumeHook(69, true));
        guard.Expect(81, true);
        guard.Expect(81, true);
        Check(guard.Consume(81, true));
        Check(guard.Consume(81, true));
        Check(!guard.Consume(81, true));
        Check(!guard.Consume(81, false));
        guard.Expect(81, false);
        now = 300;
        Check(guard.Consume(81, false));
        guard.Expect(81, false);
        now = 601;
        Check(!guard.Consume(81, false));
        guard.Expect(69, true);
        guard.Expect(69, false);
        Check(guard.Consume(69, false));
        Check(guard.Consume(69, true));
        guard.Expect(69, true);
        guard.Clear();
        Check(!guard.Consume(69, true));
        // A failed primary send cancels only its own newest credit.
        guard.Expect(81, true);
        guard.Expect(81, true);
        guard.Cancel(81, true);
        Check(guard.Consume(81, true));
        Check(!guard.Consume(81, true));
        guard.Cancel(81, true);
    }

    static void ProtocolTests()
    {
        Check(HelperProtocol.KeyCommand(0x51, true) == "D 51");
        Check(HelperProtocol.KeyCommand(0x51, false) == "U 51");
        Check(HelperProtocol.KeyCommand(0xC0, true) == "D C0");
        Check(HelperProtocol.MouseCommand(MouseButton.Left, true) == "MD left");
        Check(HelperProtocol.MouseCommand(MouseButton.X1, false) == "MU x1");
        Check(HelperProtocol.MouseTapCommand(MouseButton.Middle, 20) == "MT middle 20");
        Check(HelperProtocol.ReleaseAllCommand == "A" && HelperProtocol.QuitCommand == "Q");
        string error;
        Check(HelperProtocol.ParseLine("READY", out error) == HelperSignal.Ready);
        Check(error == null);
        Check(HelperProtocol.ParseLine("READY keyboard", out error) == HelperSignal.Ready);
        Check(HelperProtocol.ParseLine("MOUSE_READY", out error) == HelperSignal.MouseReady);
        Check(HelperProtocol.ParseLine("MOUSE_FAIL no mouse", out error) == HelperSignal.MouseFailed);
        Check(HelperProtocol.ParseLine("MOUSE_NO", out error) == HelperSignal.MouseFailed);
        Check(HelperProtocol.ParseLine("DRIVER_FAIL cert", out error) == HelperSignal.Fatal);
        Check(error == "DRIVER_FAIL cert");
        Check(HelperProtocol.ParseLine("log line", out error) == HelperSignal.None);
        bool threw = false;
        try
        {
            HelperProtocol.KeyCommand(256, true);
        }
        catch (ArgumentOutOfRangeException)
        {
            threw = true;
        }

        Check(threw);
    }

    static void FallbackTests()
    {
        using (var fallback = new Win32uOutput())
        {
            Check(fallback.SupportsVirtualKey(0x51));
            Check(fallback.SupportsVirtualKey(0x87));
            Check(!fallback.SupportsVirtualKey(0));
            Check(!fallback.SupportsVirtualKey(4));
            Check(!fallback.SupportsVirtualKey(5));
            Check(!fallback.SupportsVirtualKey(6));
            Check(!fallback.SendMouseButton(MouseButton.Middle, true));
            var down = Win32uOutput.BuildInput(0x87, true);
            Check(down.ScanCode != 0);
            Check(down.Flags == 0x0008);
            var up = Win32uOutput.BuildInput(0x87, false);
            Check(up.Flags == 0x000A);
            Check(up.ScanCode == down.ScanCode);
            var extended = Win32uOutput.BuildInput(33, true);
            Check(extended.Flags == 0x0009);
            // Harmless F24 press/release: checks the native call's success
            // convention on systems where the fallback export exists.
            if (fallback.IsAvailable && Environment.GetEnvironmentVariable("FROSTBELL_NATIVE_TEST") == "1")
            {
                Check(fallback.SendKey(0x87, 0, true));
                Check(fallback.SendKey(0x87, 0, false));
            }
        }
    }
}
