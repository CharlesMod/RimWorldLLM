// Port of agent/rimworldllm_agent/core/steward_board.py: the steward's goals-board tools (game-agnostic): goals, the plan,
// standing orders, a chat note, do nothing. The board lives in the mod (GET/PUT /goals, saved with the game). During a cycle the
// tools only record edits; Edits.Apply replays them on a board and gives the fields of the one PUT /goals that ends the cycle.
// A stale revision (409) is handled by fetching the board again and replaying the same edits.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind.Py;
using RimWorldLLM.Mind.ToolLoop;

namespace RimWorldLLM.Mind
{
    /// <summary>One recorded board edit: the Python's (op, ...) tuple. add_goal: A = text, B = horizon; set_goal: A = goal id, B = status;
    /// set_plan / add_order: A = text; drop_order: A = order id.</summary>
    public sealed class EditOp
    {
        public readonly string Kind, A, B, C;
        public EditOp(string kind, string a = null, string b = null, string c = null) { Kind = kind; A = a; B = b; C = c; }
    }

    /// <summary>Recorded board edits, replayed on any board.</summary>
    public sealed class Edits
    {
        public List<EditOp> Ops = new List<EditOp>();
        public Edits() { }
        public Edits(IEnumerable<EditOp> ops) { Ops = ops.ToList(); }

        public bool Any { get { return Ops.Count > 0; } }

        private static List<JObject> Copy(JToken t)
        {
            return (t as JArray ?? new JArray()).Select(x => (JObject)((JObject)x).DeepClone()).ToList();
        }

        private static bool IdIs(JObject o, string id)
        {
            var t = o["id"];
            return t != null && t.Type == JTokenType.String && (string)t == id;
        }

        /// <summary>The PUT fields (goals / plan / orders, only the parts the edits touched) these edits make on board.
        /// Throws PyValueError for an edit the board cannot take (full, unknown id).</summary>
        public JObject Apply(JObject board)
        {
            var goals = Copy(PyJson.Truthy(board["goals"]) ? board["goals"] : null);
            var orders = Copy(PyJson.Truthy(board["orders"]) ? board["orders"] : null);
            var lessons = Copy(PyJson.Truthy(board["lessons"]) ? board["lessons"] : null);
            string plan = null, charter = null, foldText = null; int foldCount = 0;
            var touched = new HashSet<string>();
            foreach (var op in Ops)
            {
                switch (op.Kind)
                {
                    case "add_goal":
                        if (goals.Count >= StewardBoard.MaxGoals) goals = StewardBoard.DropOldestFinished(goals);
                        if (goals.Count >= StewardBoard.MaxGoals)
                            throw new PyValueError("the goals board is full (" + StewardBoard.MaxGoals + " open goals): mark some done or dropped first");
                        goals.Add(new JObject { ["text"] = op.A, ["horizon"] = op.B, ["status"] = "open" });
                        touched.Add("goals");
                        break;
                    case "set_goal":
                        {
                            var g = goals.FirstOrDefault(x => IdIs(x, op.A));
                            if (g == null) throw new PyValueError("no goal " + op.A);
                            g["status"] = op.B;
                            touched.Add("goals");
                            break;
                        }
                    case "set_plan":
                        plan = op.A;
                        touched.Add("plan");
                        break;
                    case "add_order":
                        if (orders.Count >= StewardBoard.MaxOrders)
                            throw new PyValueError("there are already " + StewardBoard.MaxOrders + " standing orders: drop one first");
                        {
                            var no = new JObject { ["text"] = op.A, ["by"] = "player" };
                            if (op.B == "task") no["kind"] = "task";          // the game's default is a standing order, active
                            orders.Add(no);
                        }
                        touched.Add("orders");
                        break;
                    case "set_order":
                        {
                            var od = orders.FirstOrDefault(x => IdIs(x, op.A));
                            if (od == null) throw new PyValueError("no order " + op.A);
                            od["status"] = op.B;
                            if (!string.IsNullOrEmpty(op.C)) od["note"] = op.C;
                            touched.Add("orders");
                            break;
                        }
                    case "set_charter":
                        charter = op.A;
                        touched.Add("charter");
                        break;
                    case "add_lesson":
                        if (lessons.Count >= StewardBoard.MaxLessons)
                            throw new PyValueError("there are already " + StewardBoard.MaxLessons + " lessons: drop one that no longer matters first (drop_lesson)");
                        lessons.Add(new JObject { ["text"] = op.A });
                        touched.Add("lessons");
                        break;
                    case "drop_lesson":
                        if (!lessons.Any(o => IdIs(o, op.A))) throw new PyValueError("no lesson " + op.A);
                        lessons = lessons.Where(o => !IdIs(o, op.A)).ToList();
                        touched.Add("lessons");
                        break;
                    case "fold_log":
                        {
                            int have = (board["log"] as JArray)?.Count ?? 0;
                            int n = int.Parse(op.B, System.Globalization.CultureInfo.InvariantCulture);
                            if (foldText != null) throw new PyValueError("the chronicle was already summarized this turn");
                            if (n < 2 || n > have) throw new PyValueError("the chronicle is too short to summarize");
                            foldText = op.A; foldCount = n;
                            touched.Add("fold");
                            break;
                        }
                    case "drop_order":
                        if (!orders.Any(o => IdIs(o, op.A))) throw new PyValueError("no order " + op.A);
                        orders = orders.Where(o => !IdIs(o, op.A)).ToList();
                        touched.Add("orders");
                        break;
                }
            }
            var res = new JObject();
            if (touched.Contains("goals")) res["goals"] = new JArray(goals);
            if (touched.Contains("plan")) res["plan"] = plan;
            if (touched.Contains("orders")) res["orders"] = new JArray(orders);
            if (touched.Contains("charter")) res["charter"] = charter;
            if (touched.Contains("lessons")) res["lessons"] = new JArray(lessons);
            if (touched.Contains("fold")) res["log_fold"] = new JObject { ["count"] = foldCount, ["text"] = foldText };
            return res;
        }

        /// <summary>Record op if the board can take it on top of the earlier edits; else the reason (null when recorded).</summary>
        public string TryAdd(JObject board, EditOp op)
        {
            var trial = new Edits(Ops.Concat(new[] { op }));
            try { trial.Apply(board); }
            catch (PyValueError e) { return e.Message; }
            Ops.Add(op);
            return null;
        }
    }

    public static class StewardBoard
    {
        public const int MaxGoals = 20;
        public const int MaxOrders = 20;
        public const int TextMax = 300;
        /// <summary>The key of a chronicle line's time on the bridge's board (the game's clock).</summary>
        public static readonly string LogTimeKey = "ti" + "ck";
        public const int MaxLessons = 24, LessonMax = 200, CharterMax = 600, FoldMax = 280, OrderNoteMax = 120;
        public static readonly string[] OrderStatuses = { "active", "in_progress", "done", "blocked" };
        public const string OrdersHeading = "=== WHAT THE PLAYER ASKED FOR (it overrides your own plans; keep each status true with set_order) ===";

        /// <summary>One order as the narrator reads it: "- o2 [task, in progress since day 2] text. Note: ...". With now and dayLen, a status not
        /// touched for over 2 days gets "(status last updated N days ago)": a fact that invites upkeep, not a choice.</summary>
        public static string OrderLine(JObject x, long now = -1, int dayLen = 0)
        {
            string kind = x["kind"] == null ? "standing" : PyJson.Str(x["kind"]);
            string status = (x["status"] == null ? "active" : PyJson.Str(x["status"])).Replace('_', ' ');
            bool Num(JToken t) => t != null && (t.Type == JTokenType.Integer || t.Type == JTokenType.Float);
            string since = dayLen > 0 && Num(x["since"]) ? " since day " + ((long)x["since"] / dayLen + 1) : "";
            string note = Plain(x["note"], OrderNoteMax);
            string s = "- " + G(x, "id", "?") + " [" + kind + ", " + status + since + "] " + Plain(x["text"]) + (note.Length > 0 ? " Note: " + note : "");
            JToken up = Num(x["updated"]) ? x["updated"] : x["since"];
            if (now >= 0 && dayLen > 0 && Num(up) && now - (long)up > 2L * dayLen) s += " (status last updated " + ((now - (long)up) / dayLen) + " days ago)";
            return s;
        }

        /// <summary>The ids of the orders whose status is one of these.</summary>
        public static List<string> OrderIds(JObject board, params string[] statuses)
        {
            return Ids(PyJson.Truthy(board["orders"]) ? board["orders"] : null, o => statuses.Contains(o["status"] == null ? "active" : PyJson.Str(o["status"])));
        }
        public static readonly string[] BoardToolNames = { "add_goal", "set_goal", "set_plan", "add_order", "set_order", "drop_order", "set_charter", "add_lesson", "drop_lesson", "summarize_chronicle", "check_back", "review", "note", "do_nothing" };
        /// <summary>The charter a new game starts with, until the narrator or the player's wishes rewrite it.</summary>
        public const string DefaultCharter = "Keep the people in your care alive, fed, housed and reasonably content. Play fair and steady; prefer safe choices over gambles.";

        /// <summary>The chronicle's size in the prompt, in characters, for a context of ctxTokens: about a quarter of the window, 6k to 60k.</summary>
        public static int ChronicleBudget(int ctxTokens) { return Math.Max(6000, Math.Min(40000, ctxTokens / 2)); }
        /// <summary>The room for earlier turns kept as real messages, in characters: about a third of the window.</summary>
        public static int HistoryBudget(int ctxTokens) { return Math.Max(8000, Math.Min(80000, ctxTokens)); }

        private static List<JObject> LogOf(JObject board)
        {
            return ((PyJson.Truthy(board["log"]) ? board["log"] : null) as JArray ?? new JArray()).OfType<JObject>().ToList();
        }

        private static int LogChars(List<JObject> log) { return log.Sum(x => PyStr.Len(Plain(x["text"], 400)) + 24); }

        /// <summary>How many of the oldest chronicle lines a summary would replace now (0: the chronicle is still small).</summary>
        public static int FoldCount(JObject board, int budget)
        {
            var log = LogOf(board);
            return log.Count >= 12 && LogChars(log) > budget * 7 / 10 ? log.Count / 2 : 0;
        }

        private static readonly Regex Control = new Regex("[\u0000-\u001f\u007f-\u009f]", RegexOptions.CultureInvariant);

        /// <summary>Player or steward text for a prompt or the board: control characters out, markup characters softened, one line.
        /// Not the game-data filter: this is the player's own voice and the steward's own notes.</summary>
        public static string Plain(object text, int cap = TextMax)
        {
            string s;
            if (text == null || (text is string ts && ts.Length == 0) || (text is bool tb && !tb)
                || (text is long tl && tl == 0) || (text is int ti && ti == 0) || (text is double td && td == 0)) s = "";
            else if (text is JToken tok) s = PyJson.Truthy(tok) ? PyJson.Str(tok) : "";
            else s = PyStr.StrOf(text);
            string t = Control.Replace(s, " ").Replace('<', '(').Replace('>', ')').Replace('{', '(').Replace('}', ')');
            t = PyStr.CollapseSpaces(Scrub(t));
            return PyStr.Len(t) <= cap ? t : PyStr.Head(t, cap - 1).TrimEnd(PyWhite) + "…";
        }

        private const string Uuid = "[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}";
        private static readonly System.Text.RegularExpressions.Regex IdBits = new System.Text.RegularExpressions.Regex(
            @",\s*""?op_id""?\s*[:=]\s*""?" + Uuid + @"""?|""?op_id""?\s*[:=]?\s*""?" + Uuid + @"""?\s*,?|\b" + Uuid + @"\b",
            System.Text.RegularExpressions.RegexOptions.Compiled);

        /// <summary>Takes out the "op_id uuid" fragments and bare uuids: the narrator has no tool that takes one, and each costs about 25 tokens.</summary>
        public static string Scrub(string s) => string.IsNullOrEmpty(s) || s.IndexOf('-') < 0 ? s : IdBits.Replace(s, "");

        private static readonly char[] PyWhite = Enumerable.Range(0, 0x10000).Select(i => (char)i).Where(PyStr.IsSpace).ToArray();

        private static List<string> Ids(JToken arr, Func<JObject, bool> keep)
        {
            var o = new List<string>();
            if (arr is JArray a)
                foreach (var x in a.OfType<JObject>())
                    if (keep(x) && PyJson.Truthy(x["id"])) o.Add(PyJson.Str(x["id"]));
            return o;
        }

        public static List<ToolSpec> BoardTools(JObject board, bool advisor = false, int foldCount = 0)
        {
            var openGoals = Ids(PyJson.Truthy(board["goals"]) ? board["goals"] : null,
                g => (g["status"] == null ? "open" : PyJson.Str(g["status"])) == "open");
            var orders = Ids(PyJson.Truthy(board["orders"]) ? board["orders"] : null, o => true);
            var o2 = new List<ToolSpec>();
            if (!advisor)
                o2.Add(new ToolSpec("review", "Your first call of a routine turn after your first. Check last turn against the state now: what its calls "
                    + "achieved, what did not work and why, then what you will do this turn. It is kept in your chronicle.",
                    new[] { new Param("worked", "text", "what last turn's calls achieved, as the state shows it now", maxLen: 200),
                            new Param("failed", "text", "what did not work and its cause (a refusal's reason, a blueprint still waiting); none if nothing", maxLen: 200),
                            new Param("now", "text", "what you will do this turn and why; say nothing new is needed if so", maxLen: 200) }));
            o2.AddRange(new List<ToolSpec>
            {
                new ToolSpec("add_goal", "Add a goal to your goals board: a long-term one or a short-term one.",
                    new[] { new Param("text", "text", "the goal, one sentence", maxLen: TextMax), new Param("horizon", "enum", "long or short term", choices: new[] { "short", "long" }) }),
            });
            if (openGoals.Count > 0)
                o2.Add(new ToolSpec("set_goal", "Mark one of your open goals done or dropped.",
                    new[] { new Param("goal_id", "enum", "the goal's id", choices: openGoals), new Param("status", "enum", "done or dropped", choices: new[] { "done", "dropped" }) }));
            o2.Add(new ToolSpec("set_plan", "Replace your current plan, a few sentences on what you will do next.", new[] { new Param("text", "text", "the plan", maxLen: TextMax) }));
            o2.Add(new ToolSpec("add_order", "Record what the player asked for, in their words, so it is kept and obeyed: standing for a rule that lasts, task for something that ends.",
                new[] { new Param("text", "text", "what the player asked for", maxLen: TextMax),
                        new Param("kind", "enum", "standing (a rule that lasts, the default) or task (something that ends)", choices: new[] { "standing", "task" }, required: false) }));
            if (orders.Count > 0)
            {
                o2.Add(new ToolSpec("set_order", "Keep an order's status true: in_progress while it is being done, done when it is met, blocked when it cannot be met now "
                    + "(say what blocks it in the note), active for a standing rule that holds.",
                    new[] { new Param("order_id", "enum", "the order's id", choices: orders),
                            new Param("status", "enum", "the order's status now", choices: OrderStatuses),
                            new Param("note", "text", "what was done or what blocks it, a few words", maxLen: OrderNoteMax, required: false) }));
                o2.Add(new ToolSpec("drop_order", "Remove an order the player has withdrawn.", new[] { new Param("order_id", "enum", "the order's id", choices: orders) }));
            }
            o2.Add(new ToolSpec("set_charter", "Rewrite your charter: who you are as the narrator of this game, what you value and how you play (careful, ruthless, peaceful, "
                + "greedy, harsh on your people, whatever is wanted). Rewrite it when the player asks for a different style or aim, or when you decide to change. "
                + "Everything you do afterwards should follow it.", new[] { new Param("text", "text", "the whole new charter, a few sentences", maxLen: CharterMax) }));
            o2.Add(new ToolSpec("add_lesson", "Keep a lesson for all later turns: something you learned about this game, its people or how the tools behave "
                + "(what failed and why, what worked, who is good at what). One fact per lesson.", new[] { new Param("text", "text", "the lesson, one sentence", maxLen: LessonMax) }));
            var lessonIds = Ids(PyJson.Truthy(board["lessons"]) ? board["lessons"] : null, o => true);
            if (lessonIds.Count > 0)
                o2.Add(new ToolSpec("drop_lesson", "Remove a lesson that is wrong or no longer matters.", new[] { new Param("lesson_id", "enum", "the lesson's id", choices: lessonIds) }));
            if (foldCount > 0)
                o2.Add(new ToolSpec("summarize_chronicle", "Your chronicle is getting long. Replace its oldest half with your own summary: what happened, what you tried, "
                    + "what worked and what did not, and anything you would want to remember in a season's time.", new[] { new Param("text", "text", "the summary of the oldest entries", maxLen: FoldMax) }));
            if (!advisor)
                o2.Add(new ToolSpec("check_back", "Choose when you next look at the game: in this many game hours, instead of waiting for the routine look. "
                    + "Use it after orders that should show results soon, or when something needs watching.",
                    new[] { new Param("hours", "int", "game hours from now, 1 to 24", lo: 1, hi: 24), new Param("why", "text", "what you will check", maxLen: 80) }));
            o2.Add(new ToolSpec("note", "Post a short action note in the chat now, such as 'set the cook to priority 1'. At most three per turn.",
                new[] { new Param("text", "text", "the note, a few words", maxLen: 120) }));
            o2.Add(new ToolSpec("do_nothing", "Do nothing this turn.", new Param[0], endsTurn: true));
            return o2;
        }

        internal static List<JObject> DropOldestFinished(List<JObject> goals)
        {
            for (int i = 0; i < goals.Count; i++)
            {
                var st = goals[i]["status"];
                if (st != null && st.Type == JTokenType.String && ((string)st == "done" || (string)st == "dropped"))
                {
                    var r = goals.Take(i).ToList();
                    r.AddRange(goals.Skip(i + 1));
                    return r;
                }
            }
            return goals;
        }

        private static string G(JObject o, string key, string dflt)
        {
            var t = o[key];
            return t == null ? dflt : PyJson.Str(t);
        }

        /// <summary>The long-lived part of the prompt, most stable first so the engine's prompt cache keeps it: the charter, the player's
        /// standing orders, the lessons, then the chronicle (append-only, oldest first). stamp turns a log time into a date.
        /// When the chronicle is over budget its oldest lines are left out in blocks of 20, so the start moves rarely.</summary>
        public static string RenderMemory(JObject board, Func<long, string> stamp, int budget, int hideLast = 0, long now = -1, int dayLen = 0)
        {
            var o = new List<string>();
            string charter = Plain(board["charter"], CharterMax);
            o.Add("=== YOUR CHARTER (who you are and how you play; rewrite it with set_charter) ===");
            o.Add(charter.Length > 0 ? charter : DefaultCharter);
            var orders = (PyJson.Truthy(board["orders"]) ? board["orders"] : null) as JArray ?? new JArray();
            o.Add("");
            o.Add(OrdersHeading);
            if (orders.Count == 0) o.Add("none");
            foreach (JObject x in orders) o.Add(OrderLine(x, now, dayLen));
            var lessons = (PyJson.Truthy(board["lessons"]) ? board["lessons"] : null) as JArray ?? new JArray();
            o.Add("");
            o.Add("=== LESSONS YOU KEPT ===");
            if (lessons.Count == 0) o.Add("none yet (add_lesson)");
            foreach (JObject x in lessons) o.Add("- " + G(x, "id", "?") + ": " + Plain(x["text"], LessonMax));
            var log = LogOf(board);
            if (hideLast > 0) log = log.Take(Math.Max(0, log.Count - hideLast)).ToList();    // those turns follow as real messages
            int from = 0;
            while (from < log.Count && LogChars(log.Skip(from).ToList()) > budget) from += 20;
            o.Add("");
            o.Add("=== YOUR CHRONICLE (your earlier turns, oldest first; the most recent ones follow in full when kept) ===");
            if (from >= log.Count) o.Add(log.Count == 0 ? "(none)" : "(older entries left out)");
            for (int i = Math.Min(from, log.Count); i < log.Count; i++)
            {
                JToken at = log[i][LogTimeKey];
                string when = stamp != null && at != null && (at.Type == JTokenType.Integer || at.Type == JTokenType.Float) ? stamp((long)at) + ": " : "";
                o.Add("- " + when + Plain(log[i]["text"], 400));
            }
            return string.Join("\n", o);
        }

        /// <summary>The goals and the plan: what changes from turn to turn, shown after the memory.</summary>
        public static string RenderGoals(JObject board)
        {
            var o = new List<string>();
            var goals = (PyJson.Truthy(board["goals"]) ? board["goals"] : null) as JArray ?? new JArray();
            o.Add("Goals: " + (goals.Count > 0 ? "" : "none yet"));
            foreach (JObject g in goals)
                o.Add("- " + G(g, "id", "?") + " [" + G(g, "horizon", "short") + ", " + G(g, "status", "open") + "] " + Plain(g["text"] ?? new JValue("")));
            string plan = Plain(board["plan"]);
            o.Add("Plan: " + (plan.Length > 0 ? plan : "none yet"));
            return string.Join("\n", o);
        }

        public static string RenderBoard(JObject board, int logLines = 6)
        {
            var o = new List<string>();
            var goals = (PyJson.Truthy(board["goals"]) ? board["goals"] : null) as JArray ?? new JArray();
            o.Add("Goals: " + (goals.Count > 0 ? "" : "none yet"));
            foreach (JObject g in goals)
                o.Add("- " + G(g, "id", "?") + " [" + G(g, "horizon", "short") + ", " + G(g, "status", "open") + "] " + Plain(g["text"] ?? new JValue("")));
            string plan = Plain(board["plan"]);
            o.Add("Plan: " + (plan.Length > 0 ? plan : "none yet"));
            var orders = (PyJson.Truthy(board["orders"]) ? board["orders"] : null) as JArray ?? new JArray();
            o.Add("Standing orders from the player (they override your own plans): " + (orders.Count > 0 ? "" : "none"));
            foreach (JObject x in orders) o.Add("- " + G(x, "id", "?") + ": " + Plain(x["text"]));
            var log = (PyJson.Truthy(board["log"]) ? board["log"] : null) as JArray ?? new JArray();
            var tail = Grounding.Tail(log.ToList(), logLines);
            if (tail.Count > 0)
            {
                o.Add("What you did lately:");
                foreach (var x in tail) o.Add("- " + Plain(((JObject)x)["text"], 200));
            }
            return string.Join("\n", o);
        }
    }
}
