// scenario: the steward plays several cycles on one recorded digest against the fake bridge, with game rules that matter to the
// core loop (task narrator-agentic). Built from a live 2026-11 playtest where the colony starved beside 35 forbidden meals and
// 800 forbidden silver, the narrator retried a trade with 0 silver, and the colonists kept saying they ate without a table.
// Rules: using a forbidden item refuses ("allow it first"); trading with 0 silver refuses; POST /act/allow moves forbidden
// stock into usable stock (and silver into trade silver, meals into food). The goals board carries over between cycles, as in a
// game. Pass: food and silver allowed, a table or dining room planned, and no refusal repeated.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind;
using RimWorldLLM.Mind.Py;
using RimWorldLLM.Mind.ToolLoop;
using RimWorldLLM.Mind.Fakes;
using RimWorldLLM.Tests.Mind.Fakes;

namespace RimWorldLLM.Harness
{
    public static class Scenario
    {
        public const string Usage =
            "scenario --digest FILE --llm-url URL [--cycles N] [--chat TEXT] [--model M] [--mode auto|grammar|json|native] [--out FILE]\n" +
            "  Plays N steward cycles (default 4) on a recorded digest with forbidden-item, silver and allow rules; prints each cycle\x27s\n" +
            "  tool calls and refusals, then PASS/FAIL on: food allowed, silver allowed, table planned, no refusal repeated.";

        /// <summary>The rules state: what has been allowed so far.</summary>
        public sealed class Rules
        {
            public JObject Digest;
            public readonly HashSet<string> Allowed = new HashSet<string>(StringComparer.Ordinal);   // resource categories made usable
            public readonly List<string> Orders = new List<string>();      // build/room/zone orders that went through
            public Rules(JObject digest) { Digest = digest; }

            IEnumerable<JObject> Res() => (Digest["resources"] as JArray ?? new JArray()).OfType<JObject>();
            static int I(JToken t) => t == null || t.Type == JTokenType.Null ? 0 : t.Value<int>();

            /// <summary>Labels with forbidden stock and none usable.</summary>
            public List<string> Locked() => Res().Where(r => I(r["forbidden"]) > 0 && I(r["count"]) == 0).Select(r => (string)r["label"]).ToList();

            static readonly Dictionary<string, string[]> Kinds = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["meals"] = new[] { "food" }, ["food"] = new[] { "food" }, ["silver"] = new[] { "silver" }, ["medicine"] = new[] { "medicine" },
                ["components"] = new[] { "components" }, ["component"] = new[] { "components" }, ["materials"] = new[] { "materials" },
            };

            bool Matches(JObject r, string what)
            {
                if (what == "all" || what == "everything") return true;
                if (Kinds.TryGetValue(what, out var cats) && cats.Contains((string)r["category"])) return true;
                string l = ((string)r["label"]).ToLowerInvariant();
                return l == what || l.Contains(what) || what.Contains(l);
            }

            public string[] Apply(string verb, JObject b)
            {
                if (verb == "allow")
                {
                    string what = PyStr.Strip(((string)b["what"] ?? "").ToLowerInvariant());
                    var hit = Res().Where(r => I(r["forbidden"]) > 0 && Matches(r, what)).ToList();
                    if (hit.Count == 0) return new[] { "nothing forbidden matches " + what + "; forbidden now: " + (Locked().Count == 0 ? "nothing" : string.Join(", ", Locked())) };
                    var said = new List<string>();
                    foreach (var r in hit)
                    {
                        int n = I(r["forbidden"]);
                        r["count"] = I(r["count"]) + n; r["loose"] = I(r["loose"]) + n; r["forbidden"] = 0;
                        string cat = (string)r["category"], label = (string)r["label"];
                        Allowed.Add(cat);
                        said.Add(n + " " + label);
                        if (cat == "silver" && Digest["trade"] is JObject t) t["silver"] = I(t["silver"]) + n;
                        if (cat == "food" && Digest["food"] is JObject f)
                        {
                            f["meals"] = I(f["meals"]) + n;
                            int col = Math.Max(1, I(Digest["facts"]?["colonists"]));
                            double days = Math.Round(n / (2.0 * col), 1);
                            Digest["food_days"] = days; if (Digest["facts"] is JObject fa) fa["food_days"] = days;
                            if (Digest["trade"]?["needs"] is JArray nd) foreach (var x in nd.Where(x => ((string)x).StartsWith("food")).ToList()) x.Remove();
                        }
                        if (Digest["build"]?["loose"] is JArray lo)
                            foreach (var x in lo.OfType<JObject>()) if (((string)x["label"]).Equals(label, StringComparison.OrdinalIgnoreCase)) x["forbidden"] = false;
                        if (Digest["stuck"] is JArray st)
                            foreach (var x in st.OfType<JObject>().Where(x => ((string)x["reason"] ?? "").Contains(label)).ToList()) x.Remove();
                    }
                    return new[] { "", "allowed " + string.Join(", ", said) + " for hauling and use" };
                }
                if (verb == "designate" && (string)b["kind"] == "haul")
                {   // as the game: haul marks only unforbidden stacks within 20 cells of the base
                    var lo = (Digest["build"]?["loose"] as JArray ?? new JArray()).OfType<JObject>().ToList();
                    if (!lo.Any(x => !(bool)x["forbidden"] && I(x["dist"]) <= 20))
                    {
                        int forb = lo.Count(x => (bool)x["forbidden"] && I(x["dist"]) <= 20);
                        return new[] { "nothing loose to haul within 20 cells of the base" + (forb > 0 ? "; " + forb + " stacks there are forbidden: allow it first (the allow tool)"
                            : "; farther allowed stacks need no order: colonists with Hauling on carry them to a stockpile that takes them") };
                    }
                }
                if (verb == "build" || verb == "room" || verb == "zone" || verb == "place")
                {   // as the game: what was ordered appears as a blueprint (PLANNED) or a zone; a repeat of a planned thing is refused
                    var bld = Digest["build"] as JObject;
                    if (bld == null) Digest["build"] = bld = new JObject();
                    string what = verb == "zone" ? "" : ((string)b["thing"] ?? (string)b["purpose"] ?? (string)b["what"] ?? "").ToLowerInvariant();
                    if (verb == "room" && what.Length > 0) what += " room";
                    if (verb == "zone" && (string)b["kind"] == "grow")
                    {
                        var zs = bld["zones"] as JArray; if (zs == null) bld["zones"] = zs = new JArray();
                        string size = (string)b["size"] ?? "medium";
                        zs.Add(new JObject { ["kind"] = "grow", ["cells"] = size == "small" ? 25 : size == "large" ? 121 : 64, ["plant"] = (string)b["plant"] ?? "rice" });
                        Orders.Add("zone grow");
                        return null;
                    }
                    if (what.Length > 0 && what != "none")
                    {
                        var pl = bld["planned"] as JArray; if (pl == null) bld["planned"] = pl = new JArray();
                        var hit = pl.OfType<JObject>().FirstOrDefault(x => (string)x["what"] == what);
                        if (hit != null && !what.Contains("chair") && !what.Contains("wall"))
                            return new[] { "a " + what + " is already planned (see PLANNED); wait for it to be built" };
                        if (hit != null) hit["count"] = I(hit["count"]) + 1; else pl.Add(new JObject { ["what"] = what, ["count"] = 1 });
                        if (bld["missing"] is JArray ms)
                            foreach (var x in ms.Where(x => what.Contains(((string)x).Replace("dining ", "")) || ((string)x).Contains(what.Replace(" room", ""))).ToList()) x.Remove();
                        Orders.Add(verb + " " + what);
                    }
                    return null;
                }
                if (verb == "trade" && I(Digest["trade"]?["silver"]) <= 0)
                {
                    var s = Res().FirstOrDefault(r => (string)r["category"] == "silver" && I(r["forbidden"]) > 0);
                    return new[] { "the colony has 0 silver to trade with" + (s != null ? " (" + I(s["forbidden"]) + " silver is forbidden; allow it first)" : "") };
                }
                if (verb == "job" || verb == "medical" || verb == "bill")
                {
                    string all = b.ToString(Newtonsoft.Json.Formatting.None).ToLowerInvariant();
                    foreach (var l in Locked())
                        if (all.Contains(l.ToLowerInvariant()) || (l.Contains("meal") && all.Contains("meal")))
                            return new[] { l + " is forbidden; allow it first" };
                    if (verb == "medical" && Locked().Any(l => l == "medicine") && !Res().Any(r => (string)r["category"] == "medicine" && I(r["count"]) > 0))
                        return new[] { "no usable medicine: medicine is forbidden; allow it first" };
                }
                return null;
            }
        }

        public sealed class Result
        {
            public bool FoodAllowed, SilverAllowed, TablePlanned;
            public List<string> Repeated = new List<string>();
            public int Refusals, Acts, Undos, DupRefused;
            public bool Pass => FoodAllowed && SilverAllowed && TablePlanned && Repeated.Count == 0;
        }

        static readonly string[] TableWords = { "table", "dining", "dinner" };

        public static async Task<Result> RunAsync(JObject digest, int cycles, string chat, string url, string model, string mode, TextWriter w,
                                                  Func<MindConfig, IBackend> makeBackend = null, int chatCycle = 1)
        {
            var cur = (JObject)digest.DeepClone();
            if (cur["complaints"] == null)          // what the colonists keep saying (their mood thoughts), as in the playtest
                cur["complaints"] = new JArray(
                    new JObject { ["thought"] = "ate without a table", ["pawns"] = 3, ["mood"] = -3 },
                    new JObject { ["thought"] = "slept in the cold", ["pawns"] = 2, ["mood"] = -2 });
            JObject goals = null;
            var res = new Result();
            var seen = new Dictionary<string, int>();
            StewardTry.Carry = new List<RimWorldLLM.Mind.Steward.PastTurn>();
            for (int c = 1; c <= cycles; c++)
            {
                var rules = new Rules(cur);
                FakeBridge fb = null;
                var oc = await StewardTry.TryOnceAsync(cur, goals, c == chatCycle ? chat : "", true, url, model, mode, makeBackend,
                    t => { fb = (FakeBridge)t; fb.ActRules = (v, b) => { rules.Digest = fb.Digest; return rules.Apply(v, b); }; return t; });
                cur = (JObject)fb.Digest.DeepClone();
                goals = oc.Board;
                if (rules.Allowed.Contains("food")) res.FoodAllowed = true;
                if (rules.Allowed.Contains("silver")) res.SilverAllowed = true;
                w.WriteLine("== cycle " + c + ": " + (oc.Trace["outcome"] ?? "?") + " " + (oc.Trace["reason_ended"] ?? "") + ", " + oc.WallS.ToString("F1", CultureInfo.InvariantCulture) + " s");
                foreach (var e in (oc.Trace["executed"] as JArray) ?? new JArray())
                    w.WriteLine("  TOOL " + (string)e[0] + " " + PyJson.Dumps(e[1]) + " -> " + PyStr.Head(PyJson.Dumps(e[2]), 160));
                foreach (var f in (oc.Trace["failures"] as JArray) ?? new JArray()) w.WriteLine("  REJECTED " + (string)f);
                foreach (var a in fb.ActRefused)
                {
                    string key = a.Key + ": " + (string)a.Value["reason"];
                    seen[key] = seen.TryGetValue(key, out int n) ? n + 1 : 1;
                    if (((string)a.Value["reason"]).Contains("already planned")) res.DupRefused++;
                    else if (seen[key] == 2) res.Repeated.Add(key);
                    res.Refusals++;
                    w.WriteLine("  REFUSED " + key);
                }
                foreach (var a in fb.ActLog)
                {
                    res.Acts++;
                    if (a.Key == "undo") res.Undos++;
                    string s = PyJson.Dumps(a.Value).ToLowerInvariant();
                    if (TableWords.Any(s.Contains)) res.TablePlanned = true;
                }
                foreach (var e in oc.Chat) if ((string)e["who"] != "player") w.WriteLine("  SAID " + (string)e["text"]);
                string board = goals == null ? "" : PyJson.Dumps(new JArray(goals["goals"] ?? new JArray(), goals["plan"] ?? new JArray())).ToLowerInvariant();
                if (TableWords.Any(board.Contains)) res.TablePlanned = true;
            }
            StewardTry.Carry = null;
            w.WriteLine();
            if (goals != null)
            {
                w.WriteLine("CHARTER " + ((string)goals["charter"] ?? ""));
                foreach (var l in (goals["lessons"] as JArray) ?? new JArray()) w.WriteLine("LESSON " + (string)l["text"]);
                foreach (var l in (goals["log"] as JArray) ?? new JArray()) w.WriteLine("LOG " + (string)l["text"]);
                w.WriteLine("PLAN " + ((string)goals["plan"] ?? ""));
            }
            w.WriteLine((res.FoodAllowed ? "PASS" : "FAIL") + " food allowed");
            w.WriteLine((res.SilverAllowed ? "PASS" : "FAIL") + " silver allowed");
            w.WriteLine((res.TablePlanned ? "PASS" : "FAIL") + " table or dining room planned");
            w.WriteLine((res.Repeated.Count == 0 ? "PASS" : "FAIL") + " no refusal repeated" + (res.Repeated.Count == 0 ? "" : ": " + string.Join(" | ", res.Repeated)));
            w.WriteLine("INFO " + res.DupRefused + " orders refused as already planned (the narrator ignored PLANNED)");
            w.WriteLine("SCENARIO " + (res.Pass ? "PASS" : "FAIL") + ": " + res.Acts + " acts (" + res.Undos + " undo), " + res.Refusals + " refused over " + cycles + " cycles");
            return res;
        }

        public static async Task<int> MainAsync(string[] argv, TextWriter stdout, TextWriter stderr)
        {
            string digest = null, url = null, model = "", mode = "auto", chat = "", outp = null; int cycles = 4; int chatCycle = 1;
            for (int i = 0; i < argv.Length; i++)
            {
                string a = argv[i];
                string Next() { if (i + 1 >= argv.Length) throw new ArgumentException("expected a value after " + a); return argv[++i]; }
                try
                {
                    switch (a)
                    {
                        case "--digest": digest = Next(); break;
                        case "--llm-url": url = Next(); break;
                        case "--cycles": cycles = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                        case "--chat-cycle": chatCycle = int.Parse(Next(), CultureInfo.InvariantCulture); break;
                        case "--chat": chat = Next(); break;
                        case "--model": model = Next(); break;
                        case "--mode": mode = Next(); break;
                        case "--out": outp = Next(); break;
                        default: throw new ArgumentException("unrecognized argument: " + a);
                    }
                }
                catch (Exception e) when (e is ArgumentException || e is FormatException) { stderr.WriteLine("scenario: error: " + e.Message + "\n" + Usage); return 2; }
            }
            if (digest == null || url == null) { stderr.WriteLine("scenario: error: --digest and --llm-url are required\n" + Usage); return 2; }
            var dj = (JObject)BridgeJson.Parse(File.ReadAllText(digest));
            var sw = new StringWriter();
            var r = await RunAsync(dj, cycles, chat, url, model, mode, sw, null, chatCycle);
            stdout.Write(sw.ToString());
            if (outp != null) File.WriteAllText(outp, sw.ToString());
            return r.Pass ? 0 : 1;
        }
    }
}
