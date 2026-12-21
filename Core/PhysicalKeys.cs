using System.Collections.Generic;
using System.Windows.Forms;

// Single writer: the raw input thread, after filtering by input device.
// A down edge and permission to repeat are distinct. A stop cancels permission,
// but OS typematic messages may not become fresh presses before the real up.
internal sealed class PhysicalKeys
{
    readonly HashSet<int> down = new HashSet<int>();
    readonly Dictionary<int,int> manual = new Dictionary<int,int>();
    internal bool HasManual { get { return manual.Count!=0; } }
    internal bool Armed(int key) { return manual.ContainsKey(key); }
    internal Dictionary<int,int>.Enumerator Holds() { return manual.GetEnumerator(); }
    internal bool Add(int key) { return down.Add(key); }
    internal bool Arm(int key,int scan)
    {
        if(!down.Contains(key) || scan==0 || manual.ContainsKey(key)) return false;
        manual.Add(key,scan);
        return true;
    }
    internal bool Remove(int key)
    {
        manual.Remove(key);
        return down.Remove(key);
    }
    internal void Disarm(int key) { manual.Remove(key); }
    internal void Cancel() { manual.Clear(); }
    internal void Clear() { down.Clear(); Cancel(); }
    internal static Keys ModifierFor(int k)
    {
        if (k==18 || k==164 || k==165) return Keys.Alt;
        if (k==17 || k==162 || k==163) return Keys.Control;
        if (k==16 || k==160 || k==161) return Keys.Shift;
        return Keys.None;
    }
    internal Keys Modifiers
    {
        get {
            Keys result=Keys.None;
            foreach (int key in down) result |= ModifierFor(key);
            return result;
        }
    }
}
