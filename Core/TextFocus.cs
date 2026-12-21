using System;
using System.Threading;
using System.Windows.Automation;

// Read only the focused element's capabilities, never the value of an editor.
// Providers may block, so no automation call runs on the UI or keyboard thread.
internal sealed class TextFocus
{
    int generation, busy;
    long nextCheck, validUntil, lastSafeUntil;
    internal bool RecentlySafe(long now)
    {
        long until=blocked ? lastSafeUntil : Math.Max(validUntil,lastSafeUntil);
        return until>0 && now<=until+350;
    }
    bool blocked = true;

    public void Reset(long earliest)
    {
        generation++;
        blocked = true;
        validUntil = lastSafeUntil = 0;
        nextCheck = earliest;
    }

    // Schedule a fresh sample without extending the last confirmed safe result.
    public void Recheck(long earliest)
    {
        // A click must not extend trust in a sample taken before the click.
        if(busy!=0) generation++;
        validUntil=Math.Min(validUntil,earliest+110);
        nextCheck=Math.Min(nextCheck,earliest);
    }

    public bool ConfirmedText(long now) { return blocked && now < validUntil; }

    public bool Blocked(long now) { return blocked || now >= validUntil; }

    public void Check(long now, Action<Action> post, Func<long> time, Action stop, Action<bool> completed = null)
    {
        if (now < nextCheck || Interlocked.CompareExchange(ref busy,1,0) != 0) return;
        int request = generation;
        nextCheck = now + 100;
        ThreadPool.QueueUserWorkItem(delegate
        {
            bool? result = Probe(IntPtr.Zero);
            try
            {
                post(delegate
                {
                    Interlocked.Exchange(ref busy,0);
                    if (request != generation) return;
                    validUntil = now + 280;
                    if(!result.HasValue) validUntil=0;
                    blocked = result!=false || time() >= validUntil;
                    if(result==true)lastSafeUntil=0;
                    else if(!blocked)lastSafeUntil=validUntil;
                    if (completed != null) completed(blocked);
                    if (result==true) stop();
                });
            }
            catch (InvalidOperationException) { Interlocked.Exchange(ref busy,0); }
        });
    }

    internal static bool IsText(ControlType type, bool password, bool writable, bool textPattern)
    {
        return type == null || type == ControlType.Edit || type == ControlType.Document ||
            password || writable || textPattern;
    }

    internal static bool Read(IntPtr target) { return Probe(target) != false; }

    static bool? Probe(IntPtr target)
    {
        try
        {
            var request = new CacheRequest();
            request.Add(AutomationElement.ControlTypeProperty);
            request.Add(AutomationElement.IsPasswordProperty);
            request.Add(AutomationElement.IsTextPatternAvailableProperty);
            request.Add(ValuePattern.IsReadOnlyProperty);
            using (request.Activate())
            {
                var element = target == IntPtr.Zero ? AutomationElement.FocusedElement : AutomationElement.FromHandle(target);
                if (element == null) return null;
                var readOnly = element.GetCachedPropertyValue(ValuePattern.IsReadOnlyProperty, true);
                return IsText(element.Cached.ControlType, element.Cached.IsPassword,
                    readOnly is bool && !(bool)readOnly,
                    (bool)element.GetCachedPropertyValue(AutomationElement.IsTextPatternAvailableProperty));
            }
        }
        catch (Exception) { return null; }
    }
}
