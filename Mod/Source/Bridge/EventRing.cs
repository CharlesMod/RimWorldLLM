using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace RimWorldLLM.Bridge
{
    /// <summary>Ring buffer of the last N events with increasing sequence numbers.</summary>
    public sealed class EventRing
    {
        readonly int _capacity;
        readonly LinkedList<JObject> _items = new LinkedList<JObject>();
        readonly object _lock = new object();
        long _lastSeq;
        System.Threading.ManualResetEventSlim _pulse = new System.Threading.ManualResetEventSlim(false);

        public EventRing(int capacity = Const.EventRingSize) { _capacity = capacity; }

        public long LastSeq { get { lock (_lock) return _lastSeq; } }
        public int Count { get { lock (_lock) return _items.Count; } }

        /// <summary>Stamps the event with the next seq, stores it, returns the seq.</summary>
        public long Add(JObject ev)
        {
            lock (_lock)
            {
                _lastSeq++;
                ev["seq"] = _lastSeq;
                _items.AddLast(ev);
                while (_items.Count > _capacity) _items.RemoveFirst();
                var p = _pulse; _pulse = new System.Threading.ManualResetEventSlim(false); p.Set();
                return _lastSeq;
            }
        }

        public sealed class Page
        {
            public List<JObject> Events = new List<JObject>();
            public long NextSeq;
            public bool Gap;
        }

        /// <summary>Events with seq greater than since, oldest first, at most max. Gap when since is older than the oldest kept event.</summary>
        public Page Since(long since, int max = Const.EventsPerCall)
        {
            lock (_lock)
            {
                var page = new Page { NextSeq = since < 0 ? 0 : since };
                if (since < 0) since = 0;
                long oldest = _items.Count > 0 ? (long)_items.First.Value["seq"] : _lastSeq + 1;
                // Events since+1 .. oldest-1 are gone when oldest > since+1.
                page.Gap = (oldest > since + 1 && _lastSeq > since) || since > _lastSeq; // since past the end: the mod restarted
                foreach (var e in _items)
                {
                    long s = (long)e["seq"];
                    if (s <= since) continue;
                    if (page.Events.Count >= max) break;
                    page.Events.Add((JObject)e.DeepClone());
                    page.NextSeq = s;
                }
                if (page.Events.Count == 0) page.NextSeq = since > _lastSeq ? _lastSeq : since;
                return page;
            }
        }

        /// <summary>The newest max events, newest first (copies).</summary>
        public List<JObject> Tail(int max)
        {
            lock (_lock)
            {
                var l = new List<JObject>();
                for (var n = _items.Last; n != null && l.Count < max; n = n.Previous) l.Add((JObject)n.Value.DeepClone());
                return l;
            }
        }

        /// <summary>Blocks (an HTTP thread, never the game's) until an event past since is stored, stop() is true, or maxMs passes.
        /// True when there is an event past since.</summary>
        public bool WaitPast(long since, int maxMs, System.Func<bool> stop)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            while (true)
            {
                System.Threading.ManualResetEventSlim p;
                lock (_lock) { if (_lastSeq > since) return true; if (since > _lastSeq) return false; p = _pulse; }   // a cursor past the end: the mod restarted, answer (gap) at once
                if (stop != null && stop()) return false;
                int left = maxMs - (int)clock.ElapsedMilliseconds;
                if (left <= 0) return false;
                p.Wait(System.Math.Min(left, 250));
            }
        }

        public void Clear() { lock (_lock) { _items.Clear(); } } // seq keeps counting so an agent cursor never repeats
    }
}
