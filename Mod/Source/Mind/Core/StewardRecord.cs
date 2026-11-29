// The narrator's record of its own calls that keep failing: refused or changing nothing, counted across turns.
// Game free: the tool names and reasons arrive as data. Kept in memory only (lost on reload, as the replayed turns are).
using System;
using System.Collections.Generic;
using System.Linq;

namespace RimWorldLLM.Mind
{
    public sealed class CallRecord
    {
        public string Key = "", Reason = "", Kind = "refused";   // Kind: "refused" or "no change"
        public int Count;
        public long FirstAt, LastAt;                             // game time
    }

    public sealed class CallRecords
    {
        public const int MaxShown = 6, ShowFrom = 2;
        public const double ForgetDays = 3.0;
        public const string Heading = "=== CALLS OF YOURS THAT KEEP FAILING ===";
        private readonly Dictionary<string, CallRecord> _m = new Dictionary<string, CallRecord>(StringComparer.Ordinal);

        public int Count => _m.Count;
        public CallRecord Get(string key) => _m.TryGetValue(key, out var r) ? r : null;

        /// <summary>Counts one more failure of this call. A change of kind (refused, then no change) starts the count again.</summary>
        public CallRecord Bump(string key, string kind, string reason, long now)
        {
            if (!_m.TryGetValue(key, out var r) || r.Kind != kind) { r = new CallRecord { Key = key, Kind = kind, FirstAt = now }; _m[key] = r; }
            r.Count++;
            r.LastAt = now;
            r.Reason = reason ?? "";
            return r;
        }

        /// <summary>The call worked: its record goes.</summary>
        public void Clear(string key) { _m.Remove(key); }

        /// <summary>Drops records not touched for ForgetDays game days (day = game time units per day).</summary>
        public void Age(long now, long day)
        {
            if (day <= 0) return;
            foreach (var k in _m.Where(kv => now - kv.Value.LastAt > (long)(ForgetDays * day)).Select(kv => kv.Key).ToList()) _m.Remove(k);
        }

        public void Reset() { _m.Clear(); }

        /// <summary>"this same call has now been refused 4 times since day 9 8h", or "" for a first failure.</summary>
        public static string Again(CallRecord r, Func<long, string> stamp)
            => r == null || r.Count < 2 ? "" : "this same call has now " + (r.Kind == "refused" ? "been refused " : "changed nothing ") + r.Count + " times since " + stamp(r.FirstAt);

        /// <summary>The block for the turn prompt: records failing ShowFrom times or more, most repeated first; "" when none.</summary>
        public string Render(Func<long, string> stamp)
        {
            var rows = _m.Values.Where(r => r.Count >= ShowFrom).OrderByDescending(r => r.Count).ThenByDescending(r => r.LastAt).Take(MaxShown).ToList();
            if (rows.Count == 0) return "";
            var lines = rows.Select(r => "- " + r.Key + ": " + (r.Kind == "refused" ? "refused " : "no change ") + r.Count + " times, first " + stamp(r.FirstAt)
                + ", last " + stamp(r.LastAt) + (r.Reason.Length > 0 ? ": " + r.Reason : ""));
            return Heading + "\n" + string.Join("\n", lines) + "\n";
        }
    }
}
