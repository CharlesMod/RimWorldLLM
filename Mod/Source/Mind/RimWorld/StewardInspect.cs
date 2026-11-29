// The narrator's read tools about the world (RimWorldLLM tools: inspect, find, survey, lookup). All GETs, none an action, so none is in
// Acting; a routine turn offers them when the digest has pawns, a combat turn offers survey + inspect.
//
//     inspect(target)               GET /inspect?target=<text>
//     find(what, near?, item?)      GET /find?what=<kind>&near=<text>&item=<text>
//     survey(what)                  GET /survey?what=stock|threats
//
// Each answers {"text": "..."} (the route caps it near 600 chars); a refusal carries the reason as {"refused": ...}. At most
// MaxReads of the three per turn (one StewardSession per turn holds the counter).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind.Py;
using RimWorldLLM.Mind.ToolLoop;

namespace RimWorldLLM.Mind.RimWorld
{
    public sealed class InspectKit
    {
        public static readonly string[] FindKinds =
        {
            "item", "wounded", "idle", "hostiles", "fires", "corpses", "forbidden", "bed_free", "door_out", "tameable",
            "rotting", "sick", "downed", "prisoners", "animals", "guests", "building",
        };
        public static readonly string[] SurveyKinds = { "stock", "threats" };
        public static readonly string[] Names = { "inspect", "find", "survey", "lookup" };
        public const int MaxReads = 4;
        public const string NoMore = "no more reads this turn; act now";
        public const int TextMax = 700;
        /// <summary>Words for the default origin of find (the base centre): the tool says "default home", so "home" must read as it.</summary>
        public static readonly string[] HomeWords = { "home", "base", "the base", "home area", "colony", "the colony", "here" };

        public readonly bool Has;
        public readonly List<ToolSpec> Tools;
        private int _reads;
        /// <summary>The reads answered or tried this turn.</summary>
        public int Reads => _reads;

        public InspectKit(JObject digest)
        {
            Has = DigestJson.Items(DigestJson.G(digest, "pawns")).Any();
            Tools = Has ? BuildTools() : new List<ToolSpec>();
        }

        private static List<ToolSpec> BuildTools() => new List<ToolSpec>
        {
            new ToolSpec("inspect", "Read details of one colonist, animal, prisoner, room, building, item or zone (not an action).",
                new[] { new Param("target", "text", "a name, room label, or #id", maxLen: 40) }),
            new ToolSpec("find", "List matching things with #ids and where they are (not an action).",
                new[]
                {
                    new Param("what", "enum", "kind of thing", choices: FindKinds),
                    new Param("near", "text", "pawn, room or #id to measure from; default home", maxLen: 40, required: false),
                    new Param("item", "text", "item or building label, for what=item or building", maxLen: 40, required: false),
                }),
            new ToolSpec("survey", "Overview of the colony (not an action): stock = resources and days of food; threats = hostiles, fires, hazards.",
                new[] { new Param("what", "enum", "stock or threats", choices: SurveyKinds) }),
            new ToolSpec("lookup", "How the game works (not an action): a building, work type, research, recipe or crop by name, or a topic like stockpile or trade.",
                new[] { new Param("topic", "text", "a name or a topic", maxLen: 40) }),
        };

        private static string Opt(JObject v, string k)
        {
            string s = ArgText.Loose(PyStr.Strip(v.TryGetValue(k, out JToken t) && PyJson.Truthy(t) ? PyJson.Str(t) : ""));
            return s.Equals("none", StringComparison.OrdinalIgnoreCase) ? "" : s;
        }

        /// <summary>(path, query) of a read call; PyValueError for arguments that do not read.</summary>
        public (string path, List<KeyValuePair<string, string>> query) Request(string tool, JObject v)
        {
            var q = new List<KeyValuePair<string, string>>();
            switch (tool)
            {
                case "inspect":
                {
                    string target = Opt(v, "target");
                    if (target.Length == 0) throw new PyValueError("inspect needs a target: a name, a room label or #id");
                    q.Add(new KeyValuePair<string, string>("target", target));
                    return ("/inspect", q);
                }
                case "find":
                {
                    string what = Opt(v, "what").ToLowerInvariant();
                    if (Array.IndexOf(FindKinds, what) < 0) throw new PyValueError("what is one of: " + string.Join(", ", FindKinds));
                    q.Add(new KeyValuePair<string, string>("what", what));
                    string near = Opt(v, "near"), item = Opt(v, "item");
                    if (HomeWords.Contains(near.ToLowerInvariant())) near = "";
                    if (near.Length > 0) q.Add(new KeyValuePair<string, string>("near", near));
                    if (item.Length > 0) q.Add(new KeyValuePair<string, string>("item", item));
                    return ("/find", q);
                }
                case "survey":
                {
                    string what = Opt(v, "what").ToLowerInvariant();
                    if (Array.IndexOf(SurveyKinds, what) < 0) throw new PyValueError("what is stock or threats");
                    q.Add(new KeyValuePair<string, string>("what", what));
                    return ("/survey", q);
                }
                case "lookup":
                {
                    string topic = Opt(v, "topic");
                    if (topic.Length == 0) throw new PyValueError("lookup needs a topic: a building, work type, research project, recipe or crop, or one of: " + string.Join(", ", StewardCards.Topics));
                    q.Add(new KeyValuePair<string, string>("topic", topic));
                    return ("/lookup", q);
                }
                default: throw new PyValueError("unknown tool " + tool);
            }
        }

        /// <summary>lookup: a card named exactly; else the game's definitions; else a card named inside the topic; else the nearest names.</summary>
        private async Task<JObject> LookupAsync(JObject v, IBridge bridge)
        {
            string topic;
            List<KeyValuePair<string, string>> q;
            try { (_, q) = Request("lookup", v); topic = q[0].Value; }
            catch (PyValueError e) { return new JObject { ["error"] = e.Message }; }
            _reads++;
            string card = StewardCards.Exact(topic);
            if (card != null) return new JObject { ["result"] = card };
            string why;
            try
            {
                JObject r = await bridge.LookAsync("/lookup", q).ConfigureAwait(false);
                string text = r != null && r.TryGetValue("text", out JToken t) && t.Type == JTokenType.String ? PyStr.Strip((string)t) : "";
                if (text.Length > 0) return new JObject { ["result"] = PyStr.Len(text) > TextMax ? PyStr.Head(text, TextMax - 3) + "..." : text };
                why = "nothing found for " + topic;
            }
            catch (BridgeError e) { why = e.Code == "refused" && e.Detail.Length > 0 ? e.Detail : "no topic \"" + topic + "\""; }
            string inside = StewardCards.Contained(topic);
            if (inside != null) return new JObject { ["result"] = inside };
            return new JObject { ["refused"] = PyStr.Head(why, 420) + ". Topics: " + string.Join(", ", StewardCards.Nearest(topic, 5)) };
        }

        /// <summary>Run one read: {"result": text}, {"refused": reason} or {"error": ...}. The fifth read of a turn is an error.</summary>
        public async Task<JObject> RunAsync(string tool, JObject v, IBridge bridge)
        {
            if (_reads >= MaxReads) return new JObject { ["error"] = NoMore };
            if (tool == "lookup") return await LookupAsync(v, bridge).ConfigureAwait(false);
            try
            {
                var (path, q) = Request(tool, v);
                _reads++;
                JObject r = await bridge.LookAsync(path, q).ConfigureAwait(false);
                string text = r != null && r.TryGetValue("text", out JToken t) && t.Type == JTokenType.String ? PyStr.Strip((string)t) : "";
                if (text.Length == 0) text = "nothing to report";
                if (PyStr.Len(text) > TextMax) text = PyStr.Head(text, TextMax - 3) + "...";
                return new JObject { ["result"] = text };
            }
            catch (PyValueError e) { return new JObject { ["error"] = e.Message }; }
            catch (BridgeError e)
            {
                if (e.Code == "refused") return new JObject { ["refused"] = e.Detail.Length > 0 ? e.Detail : e.Code };
                return new JObject { ["error"] = PyStr.Head((e.Code + ": " + e.Detail).Trim(':', ' '), 160) };
            }
        }
    }
}
