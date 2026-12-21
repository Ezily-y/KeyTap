using System;
using System.Collections.Generic;
using System.Windows.Forms;

static class TransitionTests
{
    static void Check(bool ok)
    {
        if (!ok) throw new InvalidOperationException("Transition test failed");
    }

    internal static void Run()
    {
        var held = new HashSet<int>{49,50,115};
        var events = new List<int>();
        var r = new Repeat { SendEdge=(key,on)=>{ events.Add(on ? key : -key); return true; } };
        r.Keys.UnionWith(held);
        r.Press(49,49,0);
        r.Press(50,50,5);
        r.Tick(5);
        r.Tick(10);
        Check(string.Join(",",events)=="-49,-50,49");
        r.Press(115,115,11);
        long t=12;
        foreach (var m in new[]{Keys.Alt,Keys.None,Keys.Control,Keys.Control|Keys.Shift,
                                Keys.Shift,Keys.None})
        {
            Check(r.ChangeModifiers(m,t,k=>held.Contains(k) && KeyTap.RepeatModifiers(k,m,true)));
            Check(r.WaitingForModifier(t,m^Keys.Alt));
            Check(!r.WaitingForModifier(t+1,m));
            events.Clear();
            for (int i=0;i<30;i++) Check(r.Tick(++t,m));
            Check(!r.Holding(115) && events.Contains(49) && events.Contains(50));
        }
        Check(r.Release(50) && r.Holding(49));
        events.Clear();
        for (int i=0;i<60000;i++) Check(r.Tick(++t));
        Check(events.Count==12000 && !events.Contains(50));
        Check(r.Release(49) && !r.Active);
        r.Press(49,49,0);
        r.Tick(5);
        r.Tick(10);
        // A short stall may release the pulse, but the next pulse must not need a new keydown.
        events.Clear();
        Check(r.Tick(170,Keys.None,true) && r.Holding(49));
        Check(string.Join(",",events)=="-49");
        Check(r.Tick(175,Keys.None,true) && events.Count==2 && events[1]==49);
        Check(r.Release(49) && !r.Active);
        r.Press(49,49,0); r.Tick(5); r.Tick(10);
        r.Press(50,50,168);
        Check(r.Tick(170) && !r.Holding(49) && r.Holding(50));
        r.Reset();
        r.Press(49,49,0);
        r.Tick(5);
        r.Tick(10);
        r.SendEdge=(key,on)=>false;
        Check(!r.Tick(170) && !r.Active);
        Console.WriteLine("Modifier transitions, independent edges, 60s hold, overdue release PASS");
    }
}
