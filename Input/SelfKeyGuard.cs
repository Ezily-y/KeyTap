using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace KeyInput
{
    // A virtual USB keyboard produces events that look like real hardware to a
    // low-level keyboard hook. Every pulse we send through the primary channel is
    // recorded here first; the hook consumes the matching credit and lets the event
    // pass through untouched instead of treating it as a physical key press.
    public sealed class SelfKeyGuard
    {
        readonly Dictionary<int, List<long>> credits = new Dictionary<int, List<long>>();
        readonly object gate = new object ();
        readonly long windowMs;
        readonly Func<long> now;
        readonly Stopwatch watch;
        public SelfKeyGuard(long windowMs) : this(windowMs, null)
        {
        }

        internal SelfKeyGuard(long windowMs, Func<long> nowMs)
        {
            this.windowMs = Math.Max(0, windowMs);
            if (nowMs == null)
            {
                watch = Stopwatch.StartNew();
                now = delegate
                {
                    return watch.ElapsedMilliseconds;
                };
            }
            else
            {
                now = nowMs;
            }
        }

        static int Slot(int virtualKey, bool down)
        {
            return (virtualKey << 1) | (down ? 1 : 0);
        }

        public void Expect(int virtualKey, bool down)
        {
            if (virtualKey <= 0)
                return;
            lock (gate)
            {
                long t = now();
                int slot = Slot(virtualKey, down);
                List<long> list;
                if (!credits.TryGetValue(slot, out list))
                {
                    list = new List<long>();
                    credits[slot] = list;
                }

                DropExpired(list, t);
                list.Add(t);
            }
        }

        // Remove the newest credit for this event. Used when the primary channel
        // was tried but the write failed and the fallback is used instead, so no
        // virtual-keyboard event is coming.
        public void Cancel(int virtualKey, bool down)
        {
            if (virtualKey <= 0)
                return;
            lock (gate)
            {
                long t = now();
                int slot = Slot(virtualKey, down);
                List<long> list;
                if (!credits.TryGetValue(slot, out list))
                    return;
                DropExpired(list, t);
                if (list.Count > 0)
                    list.RemoveAt(list.Count - 1);
                if (list.Count == 0)
                    credits.Remove(slot);
            }
        }

        public bool ConsumeHook(int virtualKey, bool isUp)
        {
            return Consume(virtualKey, !isUp);
        }

        public bool Consume(int virtualKey, bool down)
        {
            if (virtualKey <= 0)
                return false;
            lock (gate)
            {
                long t = now();
                int slot = Slot(virtualKey, down);
                List<long> list;
                if (!credits.TryGetValue(slot, out list))
                    return false;
                DropExpired(list, t);
                if (list.Count == 0)
                {
                    credits.Remove(slot);
                    return false;
                }

                list.RemoveAt(0);
                if (list.Count == 0)
                    credits.Remove(slot);
                return true;
            }
        }

        void DropExpired(List<long> list, long t)
        {
            int remove = 0;
            while (remove < list.Count && t - list[remove] > windowMs)
                remove++;
            if (remove > 0)
                list.RemoveRange(0, remove);
        }

        public void Clear()
        {
            lock (gate)
                credits.Clear();
        }
    }
}
