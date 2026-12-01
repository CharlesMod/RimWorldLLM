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

        static bool _takenOver;
        static bool _digestWhileAway;   // a digest change came while no outside mind held /events

        /// <summary>
        /// Game thread. True while the built-in steward stands in for an absent outside mind: mindMode outside, stewardOn off,
        /// outsideTakeover on, a game loaded, and the outside mind not attached (no held GET /events, nor one within OutsideGapS)
        /// when a digest change landed. Keyed on that event, not on a length of time: before any outside mind came, the first digest
        /// change after the load counts. It hands back as soon as an outside mind holds /events again. Each change puts one
        /// "outside_mind" event in the ring and shows in /health (outside_mind.builtin_steward).
        /// </summary>
        public static bool TakeOver(RimWorldLLMSettings s)
        {
            bool want = false;
            try
            {
                var srv = RWLBridge.Runtime.Server;
                bool attached = srv != null && srv.OutsideAttached;
                if (attached) _digestWhileAway = false;
                if (s != null && Outside(s) && !s.stewardOn && s.outsideTakeover && Current.Game != null && RWLBridge.BuildState().GameLoaded)
                    want = _takenOver ? !(srv != null && srv.OutsideQuietS == 0) : !attached && _digestWhileAway;   // back the moment a held /events arrives
                else _digestWhileAway = false;
                if (srv != null) srv.BuiltinStandsIn = want;
                if (want != _takenOver)
                {
                    _takenOver = want;
                    string say = want ? "no outside mind attached at a digest change: the built-in steward takes over" : "an outside mind is back: the built-in steward hands over";
                    Log.Message("[RimWorldLLM] " + say);
                    RWLBridge.Events.Add(new JObject
                    {
                        ["tick"] = RWLBridge.BuildState().Tick, ["type"] = "outside_mind", ["map"] = JValue.CreateNull(), ["pawns"] = new JArray(),
                        ["summary"] = say, ["severity"] = 0, ["witnesses"] = new JArray(), ["ledger_id"] = JValue.CreateNull(),
                        ["data"] = new JObject { ["builtin_steward"] = want }
                    });
                }
            }
            catch (Exception e) { Log.ErrorOnce("[RimWorldLLM] outside takeover: " + e.Message, 7731021); }
            return _takenOver;
        }

        static bool _narratorHeld;

        /// <summary>
        /// Game thread, from MindHost.Tick. While an outside narrator holds GET /events?role=narrator (or held one within OutsideGapS) the
        /// built-in narrator voice stands down (commentary, chronicle, lore, recap, art); it is back the moment that lapses. Each change puts
        /// one "outside_mind" event {role: narrator, builtin_narrator} in the ring.
        /// </summary>
        public static void NarratorWatch()
        {
            try
            {
                bool held = RimWorldLLM.Bridge.OutsideRoles.NarratorHeld;
                if (held == _narratorHeld) return;
                _narratorHeld = held;
                string say = held ? "an outside narrator is attached: the built-in narrator stands down" : "no outside narrator: the built-in narrator speaks again";
                Log.Message("[RimWorldLLM] " + say);
                RWLBridge.Events.Add(new JObject
                {
                    ["tick"] = RWLBridge.BuildState().Tick, ["type"] = "outside_mind", ["map"] = JValue.CreateNull(), ["pawns"] = new JArray(),
                    ["summary"] = say, ["severity"] = 0, ["witnesses"] = new JArray(), ["ledger_id"] = JValue.CreateNull(),
                    ["data"] = new JObject { ["role"] = "narrator", ["builtin_narrator"] = !held }
                });
            }
            catch (Exception e) { Log.ErrorOnce("[RimWorldLLM] outside narrator watch: " + e.Message, 7731022); }
        }

        static bool _colonistsHeld;

        /// <summary>
        /// Game thread, from MindHost.Tick. While an outside colonist role holds GET /events?role=colonist (or held one within OutsideGapS) the
        /// built-in colonist minds stand down and /talk is left to it; they are back the moment that lapses. Each change puts one
        /// "outside_mind" event {role: colonist, builtin_colonists} in the ring.
        /// </summary>
        public static void ColonistWatch()
        {
            try
            {
                bool held = RimWorldLLM.Bridge.OutsideRoles.ColonistsHeld;
                if (held == _colonistsHeld) return;
                _colonistsHeld = held;
                string say = held ? "an outside colonist role is attached: the built-in colonist minds stand down" : "no outside colonist role: the built-in colonist minds act again";
                Log.Message("[RimWorldLLM] " + say);
                RWLBridge.Events.Add(new JObject
                {
                    ["tick"] = RWLBridge.BuildState().Tick, ["type"] = "outside_mind", ["map"] = JValue.CreateNull(), ["pawns"] = new JArray(),
                    ["summary"] = say, ["severity"] = 0, ["witnesses"] = new JArray(), ["ledger_id"] = JValue.CreateNull(),
                    ["data"] = new JObject { ["role"] = "colonist", ["builtin_colonists"] = !held }
                });
            }
            catch (Exception e) { Log.ErrorOnce("[RimWorldLLM] outside colonist watch: " + e.Message, 7731023); }
        }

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
                var sv = RWLBridge.Runtime.Server;
                if (sv == null || !sv.OutsideAttached) _digestWhileAway = true;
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
