using Mods = System.Windows.Forms.Keys;
using System;
using System.Linq;
using System.Collections.Generic;
using KeyInput;

static class MultiKeyTests
{
    static void Verify(bool value)
    {
        if (!value)
            throw new Exception("Mixed key state mismatch");
    }

    internal static void Run()
    {
        CheckChords();
        CheckSkillFirst();
        // Two held keys + four independently latched keys, including a keypad digit.
        Verify(!KeyTap.ShortcutAllowed(86, System.Windows.Forms.Keys.Control, true));
        Verify(!KeyTap.ShortcutAllowed(69, System.Windows.Forms.Keys.Shift, true));
        Verify(KeyTap.ShortcutAllowed(119, System.Windows.Forms.Keys.None, true));
        var r = new Repeat();
        var down = new HashSet<int>();
        var keys = new[]
        {
            81,
            69,
            49,
            97,
            70,
            71
        };
        r.Keys.UnionWith(keys);
        r.SendEdge = (k, press) =>
        {
            if (press)
                Verify(down.Add(k));
            else
                down.Remove(k);
            return true;
        };
        foreach (int interval in new[]
        {
            2,
            5,
            10,
            11,
            25,
            100,
            500
        }

        )
        {
            r.Interval = interval;
            for (int pass = 0; pass < 100; pass++)
            {
                r.Press(81, 81, 0);
                r.Press(69, 69, 1);
                foreach (int k in keys.Skip(2))
                {
                    Verify(r.ToggleAuto(k, k, 2));
                    r.Release(k);
                }

                Verify(r.AutoCount == 4);
                for (int t = 2; t < 150; t++)
                {
                    if (t == 17)
                        r.Release(81);
                    if (t == 22)
                        r.ToggleAuto(49, 49, t);
                    if (t == 50)
                        Verify(!r.Holding(81) && !r.Running(49) && r.Running(97) && r.Holding(69) && r.AutoCount == 3);
                    Verify(r.Tick(t));
                }

                Verify(r.Reset() && down.Count == 0 && !r.Active);
            }
        }

        InputLoopTests.Run();

        var device = new FakeOutput
        {
            Capabilities = KeyCapabilities.Keyboard
        };
        var guard = new SelfKeyGuard(300);
        using (var router = new KeyOutputRouter(device, null))
        {
            router.BeforePrimarySend += guard.Expect;
            router.PrimarySendFailed += guard.Cancel;
            Verify(router.SendKey(81, 16, false) && !guard.ConsumeHook(81, true));
            foreach (var k in keys)
                Verify(router.SendKey(k, 16, true));
            foreach (var k in keys.Reverse())
                Verify(guard.ConsumeHook(k, false));
            foreach (var k in keys)
                Verify(router.SendKey(k, 16, false));
            foreach (var k in keys.Reverse())
                Verify(guard.ConsumeHook(k, true) && !guard.ConsumeHook(k, true));
        }

        r.SendEdge = (k, press) => press;
        r.ToggleAuto(81, 81, 10);
        r.Tick(10);
        Verify(!r.Reset() && !r.Active);
        Console.WriteLine("700 six-key runs, hook echo filter and release failure PASS");
    }

    static void CheckSkillFirst()
    {
        foreach (var first in new[] { Mods.Alt, Mods.Shift, Mods.Control })
        foreach (var ms in new[] {2,10,37,500})
        foreach (int phase in new[]{0,1,2})
        {
            var physical = new HashSet<int>{49};
            var r = new Repeat { Interval=ms };
            r.Keys.UnionWith(new[]{49,50,115});
            bool down=true;
            int chordPresses=0;
            r.SendEdge=(key,on)=>{
                Verify(key==49 && on!=down);
                down=on;
                if (on && r.HasChord) chordPresses++;
                return true;
            };
            r.Press(49,49,0);
            int now=phase==0 ? 0 : phase==1 ? Math.Min(ms/2,30) : ms;
            for(int t=0;t<=now;t++) Verify(r.Tick(t));
            Verify(r.ChangeModifiers(first,now,physical.Contains));
            Verify(r.WaitingForModifier(now,Mods.None));
            Verify(!r.WaitingForModifier(now+1,first));
            for(int t=now+1;t<=now+ms*3;t++) Verify(r.Tick(t,first));
            Verify(chordPresses>=2);
            Mods other=first==Mods.Control?Mods.Alt:Mods.Control;
            now+=ms*3;
            Verify(r.ChangeModifiers(first|other,now,physical.Contains));
            Verify(!r.WaitingForModifier(now,first|other));
            Verify(r.Tick(now+1,first|other) && r.Active);
            if (phase==1) Verify(r.Release(49));
            else Verify(r.Tick(now+2,first));
            Verify(!r.Active && !down);
            r.Press(50,50,0);
            Verify(r.ChangeModifiers(first,1,physical.Contains) && !r.Active);
            Verify(r.ToggleAuto(49,49,0) && r.ChangeModifiers(first,1,physical.Contains) && !r.Active);
            physical.Add(115);
            r.Press(115,115,0);
            Verify(r.ChangeModifiers(Mods.Alt,1,k=>physical.Contains(k) && KeyTap.RepeatModifiers(k,Mods.Alt,true)) && !r.Active);
            r.Press(49,49,0);
            Verify(r.ChangeModifiers(first,1,physical.Contains));
            Verify(!r.WaitingForModifier(36,Mods.None) && r.Tick(36) && !r.Active);
        }
        Console.WriteLine("Skill first: 36 cases, stacked modifiers, release, delayed state, no latch or Alt+F4 PASS");
    }

    static void CheckChords()
    {
        const Mods alt = Mods.Alt, ctrl = Mods.Control, shift = Mods.Shift;
        Verify(!KeyTap.RepeatModifiers(49, alt, false));
        Verify(!KeyTap.RepeatModifiers(49, ctrl, false));
        foreach (int k in new[] { 9, 18, 32, 97, 115, 164, 165, 87 })
            Verify(!KeyTap.RepeatModifiers(k, alt, true));
        foreach (var chord in new[] { alt,ctrl,shift,alt|ctrl,ctrl|shift,alt|shift,alt|ctrl|shift })
        foreach (int ms in new[] { 2, 10, 37, 500 })
        {
            Verify(KeyTap.RepeatModifiers(49,chord,true) && KeyTap.RepeatModifiers(81,chord,true));
            var r = new Repeat { Interval = ms };
            r.Keys.UnionWith(new[] { 49, 50, 16, 17, 18, 160, 161, 162, 163, 164, 165 });
            var held = new HashSet<int>();
            int presses = 0;
            r.SendEdge = (key, down) =>
            {
                Verify(key == 49 || key == 50);
                if (down) { Verify(held.Add(key)); presses++; }
                else held.Remove(key);
                return true;
            };
            foreach (int modifier in new[] { 16, 17, 18, 160, 161, 162, 163, 164, 165 })
            {
                r.Press(modifier, modifier, 0, chord);
                Verify(!r.Active && !r.ToggleAuto(modifier, modifier, 0));
            }
            for (int scenario = 0; scenario < 4; scenario++)
            {
                r.Press(49, 49, 0, chord);
                Verify(r.HasChord && !r.ToggleAuto(50, 50, 0));
                for (int t = 0; t <= ms; t++) Verify(r.Tick(t,chord));
                Verify(held.Contains(49));
                if (scenario == 0) Verify(r.Release(49));
                if (scenario == 1) Verify(r.Tick(ms+1,Mods.None));
                if (scenario == 2) Verify(r.Reset());
                if (scenario == 3)
                {
                    int before = presses;
                    for (int t = ms+1; t <= 60000; t++) Verify(r.Tick(t,chord));
                    Verify(r.Active && presses > before + 100);
                    r.Press(50,50,60000,chord);
                    Verify(r.Release(49) && r.Holding(50));
                    Verify(r.Tick(60001,chord ^ shift));
                }
                int count = presses;
                Verify(!r.Active && held.Count == 0 && r.Tick(61000,chord) && count == presses);
            }
            r.Press(49,49,0,chord);
            Verify(r.Tick(ms,chord));
            Verify(r.Tick(ms*2,chord));
            r.SendEdge = (key,down) => false;
            Verify(!r.Release(49) && !r.Active);
        }
        Console.WriteLine("7 modifier sets x 4 intervals: 60s simulated holds, key-up, modifier change, reset and failed release PASS");
    }
}
