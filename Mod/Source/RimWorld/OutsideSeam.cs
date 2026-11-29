using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Verse;

namespace RimWorldLLM
{
    /// <summary>
    /// The seam for a mind outside the mod (settings mindMode, outsideMindUrl, stewardOn, colonistMindsOn; all off by default).
    /// An outside mind finds the bridge in bridge.json (the game's config folder, RimWorldLLM/bridge.json: port, bind, token) or, on
    /// another machine, at bindAddress:bridgePort with the fixed sharedToken from the settings; every request carries
    /// "Authorization: Bearer &lt;token&gt;". It long-polls GET /events?since=N&amp;wait=S and reads GET /digest when a digest event says
    /// what changed. With mindMode "outside", colony events are also POSTed to outsideMindUrl (unless agentUrl is set).
    /// stewardOn / colonistMindsOn switch the built-in mind's roles off one by one (MindPlan).
    ///
    /// The digest event: every few real seconds while a game runs, the digest's top-level sections are hashed; when any changed, one
    /// event {"type": "digest", "data": {"changed": [section names], "sections": n}} goes into the event ring. "date" alone does not count.
    /// </summary>
    public static class OutsideSeam
    {
        const double EveryS = 5.0;
        static readonly HashSet<string> Volatile = new HashSet<string>(StringComparer.Ordinal) { "date", "tick", "time", "ts" };
        static readonly Dictionary<string, string> Last = new Dictionary<string, string>(StringComparer.Ordinal);
        static double _next;
        static int _epoch = -1;

        public static bool Outside(RimWorldLLMSettings s) { return s != null && string.Equals((s.mindMode ?? "").Trim(), "outside", StringComparison.OrdinalIgnoreCase); }

        /// <summary>Game thread, from MindHost.Tick.</summary>
        public static void Tick(RimWorldLLMSettings s, double now)
        {
            if (!Outside(s) || !s.enabled || Current.Game == null || now < _next) return;
            _next = now + EveryS;
            try
            {
                var st = RWLBridge.BuildState();
                if (!st.GameLoaded) return;
                if (st.SaveEpoch != _epoch) { _epoch = st.SaveEpoch; Last.Clear(); }
                var d = new VivariumHands().Digest();
                if (d == null) return;
                var changed = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var p in d.Properties())
                {
                    seen.Add(p.Name);
                    string h = Hash(p.Value.ToString(Formatting.None));
                    string old;
                    if (Last.TryGetValue(p.Name, out old) && old == h) continue;
                    Last[p.Name] = h;
                    if (!Volatile.Contains(p.Name)) changed.Add(p.Name);
                }
                foreach (var gone in Last.Keys.Where(k => !seen.Contains(k)).ToList()) { Last.Remove(gone); if (!Volatile.Contains(gone)) changed.Add(gone); }
                if (changed.Count == 0) return;
                RWLBridge.Events.Add(new JObject
                {
                    ["tick"] = st.Tick,
                    ["type"] = "digest",
                    ["map"] = JValue.CreateNull(),
                    ["pawns"] = new JArray(),
                    ["summary"] = "digest changed: " + string.Join(", ", changed),
                    ["severity"] = 0,
                    ["witnesses"] = new JArray(),
                    ["ledger_id"] = JValue.CreateNull(),
                    ["data"] = new JObject { ["changed"] = new JArray(changed), ["sections"] = seen.Count }
                });
            }
            catch (Exception e) { Log.ErrorOnce("[RimWorldLLM] outside seam: " + e.Message, 7731020); }
        }

        static string Hash(string s)
        {
            using (var sha = SHA1.Create()) return Convert.ToBase64String(sha.ComputeHash(Encoding.UTF8.GetBytes(s)));
        }
    }
}
