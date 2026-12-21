using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Text;
using KeyInput;
using Mods = System.Windows.Forms.Keys;

class Repeat
{
    class Stroke
    {
        public long Due;
        public int Scan;
        public bool Down = true, Initial = true, Auto;
    }

    readonly Dictionary<int, Stroke> held = new Dictionary<int, Stroke>();
    public HashSet<int> Keys = new HashSet<int>();
    public const int MinInterval = 2, MaxInterval = 500;
    public static int ClampInterval(int ms)
    {
        return Math.Max(MinInterval, Math.Min(MaxInterval, ms));
    }
    public int Interval = 10;
    Mods heldModifiers;
    long modifierDeadline;
    public Mods RequiredModifiers { get { return Active ? heldModifiers : Mods.None; } }
    public bool HasChord { get { return RequiredModifiers != Mods.None; } }
    public Func<int, bool, bool> SendEdge;
    internal Func<int,long,bool> CanPress;
    public bool Active
    {
        get
        {
            return held.Count > 0;
        }
    }

    readonly KeyValuePair<int, Stroke>[] work = new KeyValuePair<int, Stroke>[256];
    public bool HasAuto
    {
        get
        {
            foreach (var s in held.Values)
                if (s.Auto)
                    return true;
            return false;
        }
    }

    public bool Holding(int key)
    {
        return held.ContainsKey(key);
    }

    // A modifier may arrive between two pulses of an already held skill key.
    // Keep its down/up phase. Only the physical keyboard supplies modifiers.
    public bool ChangeModifiers(Mods next, long now, Func<int,bool> retain)
    {
        if (!Active || next == heldModifiers) return true;
        foreach (var pair in held.ToArray())
        {
            if (!pair.Value.Auto && retain(pair.Key)) continue;
            held.Remove(pair.Key);
            if (pair.Value.Down && !pair.Value.Initial && !SendEdge(pair.Value.Scan,false))
                return false;
        }
        heldModifiers = next;
        // Raw events and the async modifier snapshot may arrive in different orders.
        modifierDeadline = now + 35;
        return true;
    }

    public bool WaitingForModifier(long now, Mods observed)
    {
        if (observed == heldModifiers) modifierDeadline = 0;
        return Active && now < modifierDeadline;
    }

    public static bool Protected(int key)
    {
        return "WASD".Contains((char)key) || key == 16 || key == 17 || key == 18 || (key >= 160 && key <= 165);
    }

    int Dwell
    {
        get
        {
            return Math.Min(30, Interval / 2);
        }
    }

    public void Press(int key, int scan, long now, Mods mods = Mods.None)
    {
        if (!Protected(key) && Keys.Contains(key) && !Holding(key) && scan != 0)
        {
            if (Active && mods != heldModifiers) return;
            if (!Active) modifierDeadline = 0;
            heldModifiers = mods;
            held[key] = new Stroke
            {
                Due = now + Dwell,
                Scan = scan
            };
        }
    }

    internal void ContinueHold(int key,int scan,long now,Mods mods)
    {
        if (Holding(key)) return;
        Press(key,scan,now,mods);
        Stroke stroke;
        if (!held.TryGetValue(key,out stroke)) return;
        stroke.Initial=false;
        stroke.Down=false;
        stroke.Due=now;
    }

    public bool Running(int key)
    {
        Stroke s;
        return held.TryGetValue(key, out s) && s.Auto;
    }

    public bool ToggleAuto(int key, int scan, long now, bool physicalStart=false)
    {
        if (HasChord) return false;
        modifierDeadline = 0;
        heldModifiers = Mods.None;
        Stroke s;
        if (held.TryGetValue(key, out s))
        {
            if (!s.Auto)
                return false;
            held.Remove(key);
            return !s.Down || s.Initial || SendEdge(s.Scan, false);
        }

        if (Protected(key) || !Keys.Contains(key) || scan == 0)
            return false;
        held[key] = new Stroke
        {
            // A physical toggle already delivered its first down to the game.
            Due = physicalStart ? now+Dwell : now,
            Scan = scan,
            Down = physicalStart,
            Initial = physicalStart,
            Auto = true
        };
        return true;
    }

    public int AutoCount
    {
        get
        {
            int n = 0;
            foreach (var stroke in held.Values)
                if (stroke.Auto)
                    n++;
            return n;
        }
    }

    public bool Release(int key)
    {
        Stroke stroke;
        if (!held.TryGetValue(key, out stroke) || stroke.Auto)
            return true;
        held.Remove(key);
        return !stroke.Down || stroke.Initial || SendEdge(stroke.Scan, false);
    }

    // Called only after the router has already cleared the device.
    internal void ForgetReleased() { held.Clear(); modifierDeadline=0; }
    internal void RebaseAfterFlush(long now)
    {
        foreach(var stroke in held.Values){
            stroke.Down=false;
            stroke.Initial=false;
            stroke.Due=now+1;
        }
    }

    public bool Reset()
    {
        if (!Active)
            return true;
        var old = held.Values.ToArray();
        held.Clear();
        bool ok = true;
        foreach (var s in old)
            if (s.Down && !s.Initial)
                ok &= SendEdge(s.Scan, false);
        return ok;
    }

    public int DelayUntilNext(long now)
    {
        long due = now + 12;
        foreach (var stroke in held.Values)
            due = Math.Min(due, stroke.Due);
        return (int)Math.Max(1, due - now - 1);
    }

    public bool Tick(long now, Mods mods = Mods.None, bool keepManual = false)
    {
        if (!Active)
            return true;
        if (heldModifiers != mods) return Reset();
        int count = 0;
        // Freeze this tick's work. Dispatch releases before new presses.
        foreach (var pair in held)
            if (pair.Value.Down && now >= pair.Value.Due) work[count++] = pair;
        foreach (var pair in held)
            if (!pair.Value.Down && now >= pair.Value.Due) work[count++] = pair;
        for (int i = 0; i < count; i++)
        {
            var item = work[i];
            Stroke s;
            if (!held.TryGetValue(item.Key, out s) || s != item.Value || now < s.Due)
                continue;
            bool down = !s.Down;
            if (down && CanPress!=null && !CanPress(item.Key,now))
            {
                s.Due=now+1;
                continue;
            }
            if (!SendEdge(s.Scan, down))
            {
                Reset();
                return false;
            }

            // Limit an overdue synthetic down edge, never the total hold time.
            if (!down && !s.Initial && now - s.Due >= 150 &&
                (!keepManual || now-s.Due>350))
            {
                held.Remove(item.Key);
                continue;
            }
            s.Down = down;
            s.Initial = false;
            int delay = down ? Dwell : Interval - Dwell;
            s.Due = (now - s.Due <= 2 && now - s.Due < delay ? s.Due : now) + delay;
        }

        return true;
    }
}

