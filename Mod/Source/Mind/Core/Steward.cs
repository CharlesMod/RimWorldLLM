// Port of agent/rimworldllm_agent/core/steward.py: the steward: the narrator plays the game (docs/VIVARIUM.md).
//
// Owned by the Director; Steward.StepAsync runs every director step and costs one GET /vivarium when idle. When something wakes it, one
// cycle runs as a task: read the digest and the goals board, run the tool loop on the narrator slot (slot 0) with the game's tools plus
// the board tools, then post the final line, batch the board edits into one PUT /goals, and add one log line. While a cycle runs the
// narrator's idle jobs yield (LeaseManager.NarratorOwner).
//
// Wakes (one cycle at a time; a chat that arrives mid-cycle is answered by the next cycle at once):
//   chat       a new player line addressed to the narrator (to == 0): at once, ignores the real-time floor, works in advisor mode (the
//              narrator is not playing) and while the game is paused
//   event      while playing and unpaused: what the adapter calls urgent
//   heartbeat  while playing and unpaused: heartbeat_hours of game time since the last cycle
//   paused     while playing: the narrator's own emergency pause is on (once per pause), so it can resume
//   switched on  the player just handed the game over (only after a first look)
//
// NEW (not in the Python): an optional IChatLive sink (Steward.Live). When set, the cycle's tool loop streams through IStreamingBackend
// and the sink shows the narrator thinking / typing and the partial final line; the final line is still posted to /chat, with the
// stream's id so the panel does not show it twice. With no sink, behaviour and request bytes are exactly the Python's.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind.Py;
using RimWorldLLM.Mind.ToolLoop;

namespace RimWorldLLM.Mind
{
    /// <summary>What a game tool did (the steward only reads these).</summary>
    public sealed class StewardOutcome
    {
        public JObject Result;
        public string Verb = "";
        public string Note = "";
        public bool Ok;
    }

    /// <summary>One cycle's game tools (steward.kit.session(...)).</summary>
    public interface IStewardSession
    {
        IReadOnlyList<ToolSpec> Tools { get; }
        ISet<string> Acting { get; }
        Task<StewardOutcome> RunAsync(string tool, JObject values);
    }

    /// <summary>What the steward asks of the game adapter (adapter.steward_kit).</summary>
    public interface IStewardKit
    {
        string EventLine(JObject e);
        string Wake(JObject e);
        string DefaultStrategy();
        string SystemPrompt(bool advisor);
        IStewardSession Session(JObject digest, IBridge bridge, bool advisor);
        /// <summary>The playbook's alert section; null when the kit has no playbook.</summary>
        string PlaybookAlerts(JObject digest);
        string RenderDigest(JObject digest);
        /// <summary>Notes that only some runs need (the kit decides from the digest); "" for none. Joined to the strategy text.</summary>
        string StrategyExtra(JObject digest);
    }

    /// <summary>A kit that helps the narrator judge its own record: verbs that are housekeeping (left out of the chronicle's "Did"),
    /// the read tools a day review may use, and the day's headline numbers as ordered (label, value) pairs.</summary>
    public interface IStewardReviewKit
    {
        IReadOnlyCollection<string> QuietVerbs { get; }
        IReadOnlyCollection<string> ReadTools { get; }
        IList<KeyValuePair<string, string>> ReviewFacts(JObject digest);
    }

    /// <summary>NEW (prefix-stable prompts): a kit that declares a fixed tool list, whatever the digest holds. The system text and the native
    /// request carry the declared tools; the turn's last message opens with the AVAILABLE NOW line for what is callable.</summary>
    public interface IStewardCatalogKit
    {
        /// <summary>The fixed declared tools of a routine turn (advisor false) or an advisor turn; withLook false leaves the look tool out.</summary>
        IReadOnlyList<ToolSpec> Declared(bool advisor, bool withLook);
        /// <summary>The "AVAILABLE NOW: ..." line for the callable tools: their names, then the values of the declared params that depend on the game.</summary>
        string AvailableNow(IEnumerable<ToolSpec> callable, IReadOnlyList<ToolSpec> declared);
    }

    /// <summary>NEW (the Python's hasattr(kit, "trade_session")): a kit that has the trade turn, a small turn for each new trader.</summary>
    public interface IStewardTradeKit
    {
        /// <summary>trade_tools: what a trade turn may use.</summary>
        IReadOnlyCollection<string> TradeTools { get; }
        IStewardSession TradeSession(JObject digest, IBridge bridge);
        string TradeSystemPrompt();
        /// <summary>Why no trade turn now (food is critical, ...), or "" to go on.</summary>
        string TradeSkip(JObject digest);
        /// <summary>The trade view for the new traders and a food line ("" for none).</summary>
        (string View, string Food) RenderTrade(JObject digest, IList<string> arrived);
    }

    /// <summary>NEW (the Python's hasattr(kit, "combat_session")): a kit that has the combat loop. core/steward.py reads these members
    /// only through this interface, so a kit without combat is untouched.</summary>
    public interface IStewardCombatKit
    {
        /// <summary>COMBAT_TOOLS: what a combat turn may use.</summary>
        IReadOnlyCollection<string> CombatTools { get; }
        /// <summary>kit.session(digest, bridge, advisor, after_fight=True): the "combat over" cycle keeps squad for undraft and rescue.</summary>
        IStewardSession SessionAfterFight(JObject digest, IBridge bridge, bool advisor);
        /// <summary>The tools of a combat turn: built from the combat view alone, no digest.</summary>
        IStewardSession CombatSession(JObject view, IBridge bridge);
        string CombatSystemPrompt();
        string RenderCombat(JObject view);
    }

    /// <summary>The idle scheduler as the steward sees it (d.idle).</summary>
    public interface IStewardIdle
    {
        bool Active();
        string Kind { get; }
        void Preempt(string who);
    }

    /// <summary>NEW: the live chat line for the narrator (the panel's "Narrator is thinking / typing" line). One Begin per cycle; the
    /// implementation maps these to POST /chat/status and /chat/partial (docs/BRIDGE-API.md). Calls must not block.</summary>
    public interface IChatLive
    {
        /// <summary>Start a live line (thinking); returns its stream id. pawnId is null for the narrator.</summary>
        string Begin(string who, int? pawnId, string name);
        /// <summary>Prefill progress 0..1 (thinking). A negative figure: refresh the thinking state without a figure.</summary>
        void Progress(string id, double progress);
        /// <summary>The first token arrived: typing.</summary>
        void Typing(string id);
        /// <summary>The whole text so far (not a delta).</summary>
        void Partial(string id, string wholeText);
        /// <summary>The line is final (it has been posted to /chat with this stream id). A null finalText ends with no line.</summary>
        void End(string id, string finalText);
        /// <summary>An error or a cancelled answer: no line.</summary>
        void Cancel(string id);
    }

    /// <summary>The director members steward.py reads.</summary>
    public interface IStewardHost
    {
        IBridge Bridge { get; }
        MindConfig Cfg { get; }
        IGameAdapter Adapter { get; }
        LeaseManager Leases { get; }
        /// <summary>d.tool_backend: null when the model cannot run tools (the steward stays idle).</summary>
        IBackend ToolBackend { get; }
        /// <summary>d.tool_mode: auto | grammar | json | native.</summary>
        string ToolMode { get; }
        IStewardIdle Idle { get; }
        GateStats Gate { get; }
        IList<(int Actor, string Reason)> Dropped { get; }
        int Day { get; }
        /// <summary>d.clock(): monotonic seconds.</summary>
        double Clock();
        /// <summary>d._spawn(coro): run the cycle as a director-tracked task.</summary>
        Task Spawn(Func<Task> work);
        HashSet<string> MinorTokens();
    }

    public sealed class StewardStats
    {
        public int Cycles;
        public Dictionary<string, int> ByReason = new Dictionary<string, int>();
        public int Acts, Refused, Lines, Notes, Failed;
        /// <summary>One object per cycle, newest last (200 at most).</summary>
        public List<JObject> Trace = new List<JObject>();
    }

    public sealed class Steward
    {
        public const int MaxEventLines = 15;
        public const int MaxChatLines = 10;
        public const int CatchUpLines = 3;                // at most this many unanswered player lines are answered on first sight
        public const int MaxNotes = 3;
        public const int Steps = 9;
        public const double BudgetS = 120.0, StepTimeoutS = 60.0;
        public const int FinalMax = 300;
        // a combat turn is small: the combat view and the plan line, the combat tools only, three steps (the last is the closing line)
        public const int CombatSteps = 3, CombatMaxTokens = 160, CombatFinalMax = 120;
        public const double CombatBudgetS = 40.0, CombatStepTimeoutS = 30.0;
        // a trade turn (a trader arrived): the trade view, the trade tools, a few steps (the last is the closing line)
        public const int TradeSteps = 4, TradeMaxTokens = 300, TradeFinalMax = 120;
        public const double TradeBudgetS = 60.0, TradeStepTimeoutS = 30.0;
        public const int TicksPerGameS = 60;
        public const int CombatStartSteps = 5;            // the "combat started" cycle: draft, place, flee, one defence, the line; the combat turns follow
        public const string EnvStrategy = "RIMWORLDLLM_STEWARD_STRATEGY";
        public const string StrategyHeading = "## Strategy notes";
        public const string PausedNote = "Paused: a game is running on that machine";
        private static readonly HashSet<string> NoLine = new HashSet<string> { "", "done", "nothing", "nothing to say", "none", "n/a", "ok" };

        public readonly IStewardHost D;
        public readonly IStewardKit Kit;
        public bool Disabled;
        public Task Task;
        public readonly StewardStats Stats = new StewardStats();
        public JObject Vv = new JObject();
        /// <summary>NEW: the live chat sink; null keeps the Python behaviour (a /chat/status thinking and idle around the call).</summary>
        public IChatLive Live;
        /// <summary>NEW: how often the live line is refreshed during a long wait (the mod drops a stream silent for 90 s).</summary>
        public TimeSpan LiveRefresh = TimeSpan.FromSeconds(30);
        /// <summary>NEW: the least gap between two partial posts (at most 8 a second).</summary>
        public double PartialMinGapS = 0.125;
        /// <summary>NEW (the look tool): can the model read pictures? Null: built from the tool backend's endpoint on first use.</summary>
        public IVisionGate Vision;
        /// <summary>NEW: gate + picture preparation behind one seam (ILookClient). Null: a DirectLookClient over <see cref="Vision"/>.</summary>
        public ILookClient Look;
        /// <summary>NEW: the game's "narrator may look" setting (GET /config vision_allowed; missing is allowed). The director sets it.</summary>
        public Func<bool> VisionAllowed = () => true;
        /// <summary>NEW: the engine look's own id_slot (never the conversation's). Null: one past the highest narrator/actor slot.</summary>
        public int? LookSlot;
        /// <summary>NEW: the wait between two polls of a pending picture (the look tool); replaceable for tests.</summary>
        public Func<int, Task> VisionDelay;
        private int _streams;
        private string _strategyNote;

        public int? Cursor;
        public List<JObject> PendingChat = new List<JObject>();
        public List<string> Events = new List<string>();
        public List<string> Urgent = new List<string>();
        public int? LastGame;
        public double? LastReal;
        public bool WasPlaying;                           // the switch was on at the last step (an off to on flip wakes at once)
        public bool SwitchedOn;
        public bool PauseWoken;
        /// <summary>Fast play: turns taken while the game is held by the narrator (the hold runs out after MaxHeldTurns).</summary>
        public int HeldTurns;
        public const int MaxHeldTurns = 4;
        /// <summary>Fast play: why the game could not be resumed after a hold (a window keeps it paused), or null. While set, a
        /// paused game wakes no turns; chat, a dialog or the game running again clear the wait.</summary>
        public string ResumeBlocked;
        /// <summary>Fast play: how fast game time ran between the last two turn starts (game hours per real second), and how long the last turn took.</summary>
        public double PaceHoursPerS;
        public double LastTurnS;
        private int? _startGame;
        private double? _startReal;
        public bool DialogPending;                        // a choice window opened: wakes even while the game is paused
        /// <summary>The last turn acted or was refused: look again sooner (CheckHours of game time) to see whether it worked.</summary>
        public bool FollowUp;
        /// <summary>The narrator asked to look again at this game time (check_back); null when it did not.</summary>
        public int? CheckAt;
        /// <summary>After the first turn, the first call must be review (on by default; scripted test rigs turn it off).</summary>
        public bool RequireReview = true;
        private bool _needReview;
        private string _turnIntent;
        /// <summary>One earlier routine turn, kept as it happened: what woke it, then its own calls, their results and its line.</summary>
        public sealed class PastTurn
        {
            public string Head; public List<JObject> Msgs; public bool Logged; public int Chars;
            /// <summary>In an open epoch: the "now" message as it was sent and the turn's messages as they were sent; the replay then repeats them
            /// byte for byte. Null once the epoch is cut: the head and the trimmed Msgs are replayed.</summary>
            public string Now; public List<JObject> Raw;
        }
        private readonly StewardNow _now = new StewardNow();
        private string _epochStable;                  // the start of the prompt this epoch was opened with
        private bool _snapNext;                       // a picture was sent: the next turn opens a new epoch
        private int _turnSeq;

        private static int CharsOf(IEnumerable<JObject> msgs) => msgs.Sum(m => (m["content"]?.ToString() ?? "").Length + (m["tool_calls"]?.ToString().Length ?? 0));

        /// <summary>Cuts the open epoch: every kept turn goes back to its head and trimmed messages, and the next look is whole.</summary>
        private void Snap()
        {
            foreach (var h in History) if (h.Now != null) { h.Now = null; h.Raw = null; h.Chars = h.Head.Length + CharsOf(h.Msgs); }
            _now.Reset(); _epochStable = null; _snapNext = false;
        }
        /// <summary>The recent turns replayed to the model as real messages (oldest first). Lost on a reload; the chronicle remains.</summary>
        public List<PastTurn> History = new List<PastTurn>();
        public const int HistoryMsgMax = 700, HistoryDropBlock = 6, ReplayRefusedMax = 200;
        private string _lastWhy = "";                       // this turn's review "now" text, kept in the chronicle line
        /// <summary>The narrator slot's context in tokens (the host sets it from the engine's shape); sizes the chronicle.</summary>
        public int ContextTokens = 65536;
        /// <summary>Set by the host: the context the engine actually gave each slot (0 when unknown).</summary>
        public static Func<int> ContextProbe;
        /// <summary>The size the server itself reported, when the host's probe knows none (a server the game does not run).</summary>
        private int _ctxAsked;
        private double _ctxAskedAt = double.NegativeInfinity;
        public const double ContextAskEveryS = 300.0;
        /// <summary>The context a server said it has, when a request overflowed it (0 until then). Never raised again by the probe.</summary>
        public int ContextLearned;
        /// <summary>The last turn overflowed the context: look again soon with the smaller memory.</summary>
        private bool _overflowRetry;
        private int _chronBudget = 6000;
        /// <summary>Characters per token assumed when sizing the memory: low on purpose (English prose is about 4).</summary>
        public const double CharsPerToken = 3.0;
        /// <summary>What a turn adds after its prompt (its calls, their results, the reply), in characters.</summary>
        public const int TurnGrowthChars = 14000;
        private static readonly System.Text.RegularExpressions.Regex Overflow =
            new System.Text.RegularExpressions.Regex(@"available context size \((\d+) tokens\)", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

        /// <summary>The memory's room in characters (chronicle, history) for a context of ctx tokens, given the fixed parts of the prompt.</summary>
        public static (int Chronicle, int History) MemoryBudget(int ctx, int fixedChars)
        {
            int total = (int)(ctx * CharsPerToken) - fixedChars - TurnGrowthChars;
            if (total < 4000) return (2000, 0);
            int chron = Math.Max(2000, Math.Min(40000, total * 2 / 5));
            return (chron, Math.Max(0, Math.Min(StewardBoard.HistoryBudget(ctx), total - chron)));
        }
        private int _checks;
        public const double CheckHours = 2.0;
        public const int MaxChecks = 2;
        /// <summary>This turn's refusals, "verb args: the reason", for the board log.</summary>
        private readonly List<string> _turnRefusals = new List<string>();
        /// <summary>This turn's calls that changed nothing (the world already matched), "verb args: note".</summary>
        private readonly List<string> _turnNoops = new List<string>();
        public const int MaxLoggedRefusals = 3;
        /// <summary>The calls of the narrator's that keep failing, across turns (memory only).</summary>
        public readonly CallRecords Record = new CallRecords();
        /// <summary>The last chronicle "Did" part and how many turns in a row it was the same (loops show here).</summary>
        private string _lastDid = "";
        public int SameTurns;
        /// <summary>What the last routine turn's calls came to: changed something, changed nothing, refused (null before the first).</summary>
        private (int Acts, int Noops, int Refused)? _lastCounts;
        /// <summary>The game day of the last day review (null until the first sight sets it).</summary>
        public long? LastReviewDay;
        private List<KeyValuePair<string, string>> _reviewFacts;
        private string _dayReview = "";
        /// <summary>The player's last lines, their game time and the chronicle line of the turn that answered them (memory only).</summary>
        private sealed class SaidLine { public string Text; public long At; public string Record; }
        private readonly List<SaidLine> _said = new List<SaidLine>();
        public const int SaidKeep = 10;
        private string _lastLine = "";
        public const string ChatClose = "The player is waiting for your answer. If they asked for something, do it now with the tools; record it with add_order if it should "
            + "last or will take time; then answer in one or two short sentences: what you did, what was refused and why, what happens next. If they only asked a "
            + "question, answer it and change nothing. If the request could mean two things and a wrong guess would cost a lot, ask one short question; otherwise act "
            + "and say what you assumed.";
        public bool CombatOn;                             // a fight is running and the combat loop owns the cadence
        public bool CombatStart;                          // the "combat started" cycle is due
        public bool CombatOver;                           // the "combat over" cycle is due
        public HashSet<string> TradeSeen = new HashSet<string>(StringComparer.Ordinal);   // trader ids already given their trade turn (one per visit)
        public List<string> TradeNew = new List<string>();                                  // the ids the due trade turn is for
        public bool Slowed;                               // we put the game on 1x for the fight

        public Steward(IStewardHost d)
        {
            D = d;
            object k = d.Adapter.StewardKit;
            Kit = k as IStewardKit;
            Disabled = Kit == null || !d.Cfg.Steward;
            Reset();
        }

        // ---- the strategy file -----------------------------------------------------------
        /// <summary>The strategy section text and a note for the log ("" when fine). Order: env path, config path, the shipped text.
        /// A chosen file that is missing, unreadable or empty leaves the section out; a long one is cut at steward_strategy_max_bytes.</summary>
        public static (string Text, string Note) LoadStrategy(MindConfig cfg, string defaultText)
        {
            string path = (Environment.GetEnvironmentVariable(EnvStrategy) ?? "").Trim();
            if (path.Length == 0) path = (cfg.StewardStrategyPath ?? "").Trim();
            string note = "";
            string text;
            if (path.Length > 0)
            {
                try { text = new UTF8Encoding(false, false).GetString(File.ReadAllBytes(ExpandUser(path))).Replace("\r\n", "\n").Replace("\r", "\n"); }   // Python text mode: universal newlines
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is NotSupportedException || e is ArgumentException)
                {
                    return ("", "strategy file " + path + " not read (" + (e is IOException ? "OSError" : e is UnauthorizedAccessException ? "PermissionError" : PyNames.Of(e)) + "): section left out");
                }
            }
            else text = defaultText;
            text = PyStr.Strip(text);
            if (text.Length == 0) return ("", "strategy file " + (path.Length > 0 ? path : "(shipped)") + " is empty: section left out");
            int cap = cfg.StewardStrategyMaxBytes;
            byte[] raw = Encoding.UTF8.GetBytes(text);
            if (raw.Length > cap)
            {
                var ignore = Encoding.GetEncoding("utf-8", EncoderFallback.ReplacementFallback, new DecoderReplacementFallback(""));
                string cut = ignore.GetString(raw, 0, Math.Max(0, cap));
                int nl = cut.LastIndexOf('\n');
                text = nl >= 0 ? RStrip(cut.Substring(0, nl)) : cut;
                note = "strategy cut to " + cap + " bytes (was " + raw.Length + ")";
            }
            return (text, note);
        }

        private static string ExpandUser(string p)
        {
            if (p == "~" || p.StartsWith("~/", StringComparison.Ordinal))
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), p.Length > 2 ? p.Substring(2) : "");
            return p;
        }

        private static string RStrip(string s)
        {
            int b = s.Length;
            while (b > 0 && PyStr.IsSpace(s[b - 1])) b--;
            return s.Substring(0, b);
        }

        // ---- state -------------------------------------------------------------------------
        /// <summary>A new world (the save epoch changed): forget the chat cursor, the queued wakes and the cycle clocks.</summary>
        public void Reset()
        {
            Cursor = null;
            PendingChat = new List<JObject>();
            Events = new List<string>();
            Urgent = new List<string>();
            LastGame = null;
            History.Clear();
            LastReal = null;
            WasPlaying = false;
            SwitchedOn = false;
            PauseWoken = false;
            HeldTurns = 0;
            CombatOn = false;
            CombatStart = false;
            CombatOver = false;
            Slowed = false;
            TradeSeen = new HashSet<string>(StringComparer.Ordinal);
            TradeNew = new List<string>();
            DialogPending = false;
            Record.Reset();
            _said.Clear(); _lastLine = "";
            _lastDid = ""; SameTurns = 0; _lastCounts = null; LastReviewDay = null; _reviewFacts = null;
            Vv = new JObject();
            if (D.Leases.NarratorOwner == "steward") D.Leases.NarratorOwner = null;
        }

        public bool Active() { return Task != null && !Task.IsCompleted; }

        // ---- inputs ------------------------------------------------------------------------
        /// <summary>Director.ingest hands every event here. Only while the narrator plays does the steward collect them.</summary>
        public void Observe(JObject e)
        {
            if (Disabled || !PyJson.Truthy(JobsJson.Get(Vv, "playing") ?? JValue.CreateNull())) return;
            string line = Kit.EventLine(e);
            if (!string.IsNullOrEmpty(line))
            {
                Events.Add(line);
                KeepLast(Events, MaxEventLines);
            }
            string why = Kit.Wake(e);
            if (why == "dialog") DialogPending = true;        // modal windows pause the game: handled in Wake, not as an urgent event
            else if (!string.IsNullOrEmpty(why))
            {
                Urgent.Add(why);
                KeepLast(Urgent, MaxEventLines);
            }
        }

        private static void KeepLast<T>(List<T> l, int n) { if (l.Count > n) l.RemoveRange(0, l.Count - n); }

        private static bool Truthy(JToken t) { return t != null && PyJson.Truthy(t); }

        /// <summary>Stress play with speed control: top speed, and the narrator holds the game while it plans.</summary>
        private bool FastPlay() => Truthy(JobsJson.Get(JobsJson.Get(Vv, "settings") as JObject ?? new JObject(), "fast_play"));
        private static int IntOr0(JToken t) { return Truthy(t) ? (int)JobsJson.PyInt(t) : 0; }

        private static bool IsPlayerLine(JObject e)
        {
            return JobsJson.Str(e, "who", null) == "player" && IntOr0(JobsJson.Get(e, "to")) == 0 && PyStr.Strip(JobsJson.Str(e, "text", "")).Length > 0;
        }

        private static IEnumerable<JObject> Entries(JObject b)
        {
            JToken t = JobsJson.Get(b, "entries");
            return Truthy(t) ? ((IEnumerable<JToken>)t).OfType<JObject>() : Enumerable.Empty<JObject>();
        }

        public async Task StepAsync()
        {
            var d = D;
            if (Disabled || d.ToolBackend == null) return;
            JObject vv;
            try { vv = await d.Bridge.VivariumAsync().ConfigureAwait(false); }
            catch (BridgeError e)
            {
                if (e.Status == 404)
                {
                    Disabled = true;
                    LlmLog.Info("rimworldllm.steward", "the mod has no /vivarium (older mod): the steward stays off");
                }
                return;
            }
            Vv = vv;
            bool playing = Truthy(JobsJson.Get(vv, "playing"));
            if (playing && !WasPlaying) SwitchedOn = true;      // the player just handed over: look at the world now
            WasPlaying = playing;
            int seq = IntOr0(JobsJson.Get(vv, "chat_seq"));
            if (Cursor == null || seq < Cursor)
            {
                Cursor = seq;                                    // first sight (or a new log): old history is not answered,
                await CatchUpAsync(seq).ConfigureAwait(false);   // but recent player lines nobody answered yet are
            }
            else if (seq > Cursor)
            {
                JObject b;
                try { b = await d.Bridge.ChatSinceAsync(Cursor.Value).ConfigureAwait(false); }
                catch (BridgeError e)
                {
                    LlmLog.Warning("rimworldllm.steward", "steward: chat not read: " + e.Message);
                    return;
                }
                foreach (var e in Entries(b)) if (IsPlayerLine(e)) PendingChat.Add(e);
                KeepLast(PendingChat, MaxChatLines);
                JToken ns = JobsJson.Get(b, "next_seq");
                int next = ns == null ? seq : (Truthy(ns) ? (int)JobsJson.PyInt(ns) : seq);
                Cursor = Math.Max(Cursor.Value, next);
            }
            if (!playing)
            {
                Events.Clear();
                Urgent.Clear();
                DialogPending = false;
            }
            await CombatStateAsync(playing).ConfigureAwait(false);
            if (!Truthy(JobsJson.Get(vv, "paused_by_narrator"))) PauseWoken = false;
            if (!d.Bridge.Env.Paused) { HeldTurns = 0; ResumeBlocked = null; }
            if (Active()) return;
            if (FastPlay() && HeldTurns >= MaxHeldTurns && d.Bridge.Env.Paused && !DialogPending)
            {   // the hold ran out: the game goes on, and the narrator hears why
                HeldTurns = 0;
                try
                {
                    await d.Bridge.ActAsync("time", new JObject { ["speed"] = 4 }).ConfigureAwait(false);
                    Events.Add("the game was paused for " + MaxHeldTurns + " of your turns; it resumed at top speed on its own");
                }
                catch (BridgeError e)
                {   // refused: something outside the narrator's reach keeps it paused; stop spending turns on it
                    ResumeBlocked = e.Detail.Length > 0 ? e.Detail : e.Message;
                    Events.Add("the game was paused for " + MaxHeldTurns + " of your turns and could not be resumed: " + ResumeBlocked
                        + ". You are woken again when it runs, a choice opens or the player writes.");
                }
                catch (Exception e) { LlmLog.Warning("rimworldllm.steward", "steward: resuming after the hold failed: " + e.Message); }
                return;
            }
            string reason = Wake(playing);
            if (reason != null) Start(reason, playing);
        }

        /// <summary>Follow GET /vivarium combat.active: a fight starting (speed rule in code, a full cycle), ending (a full cycle, the
        /// speed put back). Only while the narrator plays and the kit has combat; advisor mode has no combat loop.</summary>
        private async Task CombatStateAsync(bool playing)
        {
            if (!(Kit is IStewardCombatKit)) return;
            bool active = playing && Truthy(JobsJson.Get(JobsJson.Get(Vv, "combat") as JObject ?? new JObject(), "active"));
            if (active && !CombatOn)
            {
                CombatOn = true; CombatStart = true; CombatOver = false;
                SwitchedOn = false;                              // the combat cycle is the first look
                var st = JobsJson.Get(Vv, "settings") as JObject ?? new JObject();
                var env = D.Bridge.Env;
                if (Truthy(JobsJson.Get(st, "slow_for_combat")) && env.Speed > 1 && !Slowed)
                {
                    try
                    {
                        await D.Bridge.ActAsync("time", new JObject { ["speed"] = 1, ["combat"] = true }).ConfigureAwait(false);
                        Slowed = true;
                    }
                    catch (BridgeError e) { LlmLog.Info("rimworldllm.steward", "steward: speed not slowed for the fight: " + e.Message); }
                }
            }
            else if (!active && CombatOn)
            {
                CombatOn = false; CombatStart = false;
                CombatOver = playing;                            // a fight that ended because the player took over needs no cycle
                await RestoreSpeedAsync().ConfigureAwait(false);
            }
        }

        /// <summary>Put the speed back if we slowed it and the player has not changed it since (still 1x).</summary>
        private async Task RestoreSpeedAsync()
        {
            if (!Slowed) return;
            Slowed = false;
            if (D.Bridge.Env.Speed != 1) return;                 // the player changed it: leave it
            try { await D.Bridge.ActAsync("time", new JObject { ["combat"] = true, ["restore"] = true }).ConfigureAwait(false); }
            catch (BridgeError e) { LlmLog.Info("rimworldllm.steward", "steward: speed not restored after the fight: " + e.Message); }
        }

        /// <summary>First sight of a chat log: queue the player's lines after the last narrator line (typed while the agent was starting,
        /// restarting or away), so they get an answer. Lines the narrator already answered stay history.</summary>
        private async Task CatchUpAsync(int seq)
        {
            if (seq <= 0) return;
            JObject b;
            try { b = await D.Bridge.ChatSinceAsync(Math.Max(0, seq - MaxChatLines)).ConfigureAwait(false); }
            catch (BridgeError) { return; }
            var tail = new List<JObject>();
            foreach (var e in Entries(b))
            {
                string who = JobsJson.Str(e, "who", null);
                if (who == "narrator") tail = new List<JObject>();     // answered up to here
                else if (IsPlayerLine(e)) tail.Add(e);
            }
            PendingChat.AddRange(tail.Skip(Math.Max(0, tail.Count - CatchUpLines)));
        }

        private string Wake(bool playing)
        {
            var d = D;
            var env = d.Bridge.Env;
            if (PendingChat.Count > 0) return "chat";
            if (!playing || (env.Paused && !Truthy(JobsJson.Get(Vv, "paused_by_narrator")) && !DialogPending && !FastPlay())) return null;
            if (SwitchedOn)
            {
                SwitchedOn = false;
                if (LastGame != null) return "switched on";      // never looked yet: the heartbeat below fires anyway
            }
            if (DialogPending && (CombatOn || CombatOver) && (LastReal == null || d.Clock() - LastReal.Value >= d.Cfg.StewardCombatGapRealS))
            {
                DialogPending = false;
                return "dialog";                                 // a choice in a fight (a ransom, a joiner) is not starved by the combat turns
            }
            if (!env.Paused)
            {
                string fight = CombatWake();
                if (fight != null) return fight.Length > 0 ? fight : null;
            }
            bool heldFast = env.Paused && FastPlay();
            if (LastReal != null && d.Clock() - LastReal.Value < (heldFast ? d.Cfg.StewardCombatGapRealS : d.Cfg.StewardMinGapRealS)) return null;
            if (DialogPending)
            {
                DialogPending = false;
                return "dialog";                                 // also while paused: the window is why the game is paused
            }
            if (Urgent.Count > 0 && !env.Paused) return "event";
            if (env.Paused)
            {
                if (FastPlay())
                {   // fast play: the narrator holds the game to plan, or the game paused itself (a threat); each look while paused counts toward the limit
                    if (ResumeBlocked != null) return null;      // it could not be resumed: wait for a change, not another turn
                    HeldTurns++;
                    return "paused";
                }
                if (!PauseWoken)
                {
                    PauseWoken = true;
                    return "paused";
                }
                return null;
            }
            if (Kit is IStewardTradeKit)
            {
                var fresh = TraderIds().Where(x => !TradeSeen.Contains(x)).OrderBy(x => x, StringComparer.Ordinal).ToList();
                if (fresh.Count > 0)
                {
                    TradeNew = fresh;
                    return "trade";
                }
            }
            var st = JobsJson.Get(Vv, "settings") as JObject;
            JToken hh = st == null ? null : JobsJson.Get(st, "heartbeat_hours");
            double hours = Truthy(hh) ? Convert.ToDouble(hh.Type == JTokenType.String ? (object)double.Parse((string)hh, System.Globalization.CultureInfo.InvariantCulture) : (double)hh) : 6.0;
            double hb = hours * d.Day / 24;
            if (LastGame == null || env.Game < LastGame || env.Game - LastGame.Value >= hb) return "heartbeat";
            if (Kit is IStewardReviewKit && d.Day > 0)
            {   // one turn a game day to judge, not to act (never in a fight: the combat wake returned above)
                long today = env.Game / d.Day;
                if (LastReviewDay == null) LastReviewDay = today;
                else if (today > LastReviewDay.Value) { LastReviewDay = today; return "day review"; }
            }
            if (_overflowRetry && (LastReal == null || d.Clock() - LastReal.Value >= 5)) return "check";   // the last turn overflowed: retry with less
            if (CheckAt != null && env.Game >= CheckAt.Value) return "check";                     // the narrator chose this moment
            if (FollowUp && CheckAt == null && _checks < MaxChecks && hours > CheckHours && env.Game - LastGame.Value >= CheckHours * d.Day / 24) return "check";
            return null;
        }

        /// <summary>The ids of the traders the vivarium lists (GET /vivarium traders).</summary>
        private HashSet<string> TraderIds()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            if (JobsJson.Get(Vv, "traders") is JArray a)
                foreach (var x in a.OfType<JObject>())
                    if (Truthy(JobsJson.Get(x, "id"))) ids.Add(PyJson.Str(JobsJson.Get(x, "id")));
            return ids;
        }

        /// <summary>The combat wakes. "" = a fight is on and nothing is due (nothing else wakes); null = not in a fight, carry on.</summary>
        private string CombatWake()
        {
            var d = D;
            var env = d.Bridge.Env;
            if (!(CombatOn || CombatOver)) return null;
            if (LastReal != null && d.Clock() - LastReal.Value < d.Cfg.StewardCombatGapRealS) return "";
            if (CombatStart)
            {
                CombatStart = false;
                return "combat started";
            }
            if (CombatOver)
            {
                CombatOver = false;
                return "combat over";
            }
            double gap = d.Cfg.StewardCombatGapGameS * TicksPerGameS;
            if (LastGame == null || env.Game < LastGame || env.Game - LastGame.Value >= gap) return "combat";
            return "";
        }

        private void Start(string reason, bool playing)
        {
            var d = D;
            var chat = PendingChat;
            PendingChat = new List<JObject>();
            List<string> events;
            if (reason == "trade") TradeSeen.UnionWith(TraderIds());     // once per visit, whatever the turn does
            if (reason == "combat" || reason == "trade") events = new List<string>();   // a combat or trade turn leaves the events for the full cycle that follows the fight
            else
            {
                events = playing ? Events : new List<string>();
                Events = new List<string>();
                Urgent = new List<string>();
            }
            d.Leases.NarratorOwner = "steward";                  // idle narrator work yields from here on
            if (d.Idle != null && d.Idle.Active() && (d.Idle.Kind == "chronicle" || d.Idle.Kind == "art"))
                d.Idle.Preempt("steward");                       // a running slot-0 job is cancelled; nothing it made is applied
            if (_startGame != null && _startReal != null && d.Clock() - _startReal.Value >= 1.0 && d.Day > 0)
                PaceHoursPerS = Math.Max(0, d.Bridge.Env.Game - _startGame.Value) * 24.0 / d.Day / (d.Clock() - _startReal.Value);
            _startGame = d.Bridge.Env.Game; _startReal = d.Clock();
            if (reason != "trade" && reason != "day review") LastGame = d.Bridge.Env.Game;        // a trade turn or a day review does not push the routine look back
            LastReal = d.Clock();
            Task = d.Spawn(() => CycleAsync(reason, chat, events, playing));
        }

        // ---- a cycle -----------------------------------------------------------------------
        internal async Task CycleAsync(string reason, List<JObject> chat, List<string> events, bool playing)
        {
            var d = D;
            var t = new JObject
            {
                ["reason"] = reason, ["playing"] = playing,
                ["chat"] = new JArray(chat.Select(c => (object)(Truthy(JobsJson.Get(c, "text")) ? JobsJson.Str(c, "text") : JobsJson.Str(c, "text", ""))).ToArray()),
                ["events"] = new JArray(events.Cast<object>().ToArray()),
            };
            try { await RunAsync(reason, chat, events, playing, t).ConfigureAwait(false); }
            catch (OperationCanceledException) { throw; }
            catch (Exception e)                                  // a cycle never takes the director down
            {
                Stats.Failed++;
                t["error"] = PyNames.Describe(e);
                LlmLog.Warning("rimworldllm.steward", "steward cycle failed: " + e);
            }
            finally
            {
                if (d.Leases.NarratorOwner == "steward") d.Leases.NarratorOwner = null;
                LastReal = d.Clock();
                Stats.Cycles++;
                Stats.ByReason[reason] = (Stats.ByReason.TryGetValue(reason, out int n) ? n : 0) + 1;
                t["ts"] = DateTimeOffset.UtcNow.ToString("o");
                WriteTurnLog(t);
                t.Remove("user");                                // the in-memory trace stays small
                Stats.Trace.Add(t);
                KeepLast(Stats.Trace, 200);
            }
        }

        public const string TurnLogName = "narrator-turns.jsonl";
        public const long TurnLogMaxBytes = 16L * 1024 * 1024;
        private static readonly object TurnLogGate = new object();

        /// <summary>Appends the turn (why it woke, the whole prompt it read, every call and result, refusals, board edits, its line)
        /// to narrator-turns.jsonl in the mind's data folder; one old copy is kept. Never throws.</summary>
        private void WriteTurnLog(JObject t)
        {
            try
            {
                string dir = D.Cfg.DataDir;
                if (string.IsNullOrEmpty(dir)) return;
                string path = System.IO.Path.Combine(dir, TurnLogName);
                lock (TurnLogGate)
                {
                    System.IO.Directory.CreateDirectory(dir);
                    var fi = new System.IO.FileInfo(path);
                    if (fi.Exists && fi.Length > TurnLogMaxBytes) CallLog.RotateFile(path, 1);
                    System.IO.File.AppendAllText(path, PyJson.Dumps(t, ensureAscii: false) + "\n", new System.Text.UTF8Encoding(false));
                }
            }
            catch (Exception e) { LlmLog.Debug("rimworldllm.steward", "steward: turn log not written: " + e.Message); }
        }

        private async Task<bool> SayAsync(string who, string text, string streamId = null)
        {
            try
            {
                await D.Bridge.PostChatAsync(who, text, null, streamId).ConfigureAwait(false);
                return true;
            }
            catch (BridgeError e)
            {
                LlmLog.Warning("rimworldllm.steward", "steward: chat line not posted: " + e.Message);
                return false;
            }
        }

        /// <summary>A narrator line made safe to post, or null: empty, "done", or romantic/sexual with a minor.</summary>
        private string CleanLine(string text, int cap = 500)
        {
            string t = StewardBoard.Plain(text, cap);
            if (NoLine.Contains(t.Trim(' ', '.', '!').ToLowerInvariant()) || !HasLetter(t)) return null;     // "done", or a scrap with no words in it
            if (AgeGate.Violation(t, false, D.MinorTokens()))
            {
                D.Gate.SkippedEvents++;
                D.Dropped.Add((-1, "steward_line:age_gate"));
                return null;
            }
            return t;
        }

        private static bool HasLetter(string t)
        {
            foreach (var r in t.EnumerateRunes()) if (Rune.IsLetter(r)) return true;
            return false;
        }

        /// <summary>Tell the game's chat the narrator is thinking / idle. Best effort: never breaks or stalls a cycle.</summary>
        private async Task StatusAsync(string state, string streamId)
        {
            try
            {
                var call = D.Bridge.PostChatStatusAsync("narrator", state, streamId);
                var first = await Task.WhenAny(call, Task.Delay(3000)).ConfigureAwait(false);
                if (first != call) { var _ = call.ContinueWith(c => { var ex = c.Exception; }, TaskContinuationOptions.OnlyOnFaulted); throw new TimeoutException(); }
                await call.ConfigureAwait(false);
            }
            catch (Exception e)                                  // older mod (not_found), network, timeout
            {
                LlmLog.Debug("rimworldllm.steward", "steward: chat status " + state + " not posted: " + e.Message);
            }
        }

        /// <summary>A chat completion refused with 400 images_not_offered (a remote caller may not send images in chat).</summary>
        public static bool IsImagesNotOffered(Exception e)
            => e != null && e.Message != null && e.Message.Contains("HTTP 400") && e.Message.Contains("images_not_offered");

        /// <summary>The vision gate: the game's setting allows it and the model reads pictures. A failing probe is a closed gate, never a failed turn.</summary>
        private async Task<bool> VisionOpenAsync()
        {
            try
            {
                if (!VisionAllowed()) return false;
                if (Look == null)
                {
                    if (Vision == null && D.ToolBackend is OpenAIBackend ob)
                    {
                        var probe = new VisionProbe(ob.Http, ob.Base, ob.ApiKey);
                        int slot = LookSlot ?? (D.Cfg.ActorSlots.Concat(new[] { D.Cfg.NarratorSlot }).Max() + 1);
                        Vision = probe;
                        Look = new RoutedLookClient(probe, new EngineLookClient(ob.Http, ob.Base, probe, ob.ApiKey, slot) { CallLog = ob.CallLog });
                    }
                    if (Vision == null) return false;
                    if (Look == null) Look = new DirectLookClient(Vision);
                }
                return await Look.OpenAsync().ConfigureAwait(false);
            }
            catch (Exception e)
            {
                LlmLog.Debug("rimworldllm.steward", "steward: vision gate failed: " + e.Message);
                return false;
            }
        }

        private static string Need(JObject v, string key)
        {
            JToken t = JobsJson.Get(v, key);
            if (t == null) throw new PyKeyError(key);
            return PyJson.Str(t);
        }

        private async Task RunAsync(string reason, List<JObject> chat, List<string> events, bool playing, JObject t)
        {
            var d = D;
            var kit = Kit;
            bool advisor = !playing;
            if (reason == "combat") { await RunCombatAsync(t).ConfigureAwait(false); return; }
            if (reason == "trade") { await RunTradeAsync(t).ConfigureAwait(false); return; }
            JObject digest, board;
            try
            {
                digest = await d.Bridge.DigestAsync().ConfigureAwait(false);
                board = await d.Bridge.GoalsAsync().ConfigureAwait(false);
            }
            catch (BridgeError e)
            {
                t["error"] = "read failed: " + e.Message;
                Stats.Failed++;
                if (chat.Count > 0) await SayAsync("narrator", "I can't read the game state right now, so I can't act on that yet. Ask me again in a moment.").ConfigureAwait(false);
                return;
            }
            var (strategy, snote) = LoadStrategy(d.Cfg, kit.DefaultStrategy());
            if (snote != _strategyNote)
            {
                _strategyNote = snote;
                if (snote.Length > 0) LlmLog.Info("rimworldllm.steward", "steward: " + snote);
            }
            string extra = kit.StrategyExtra(digest) ?? "";                // notes that only some games need (the adapter decides)
            if (extra.Length > 0) strategy = strategy.Length > 0 ? strategy + "\n\n" + extra : extra;
            string system = kit.SystemPrompt(advisor) + (strategy.Length > 0 ? "\n\n" + StrategyHeading + "\n" + strategy : "") + "\n\n" + GameData.DataRule;
            var session = reason == "combat over" && kit is IStewardCombatKit afterKit ? afterKit.SessionAfterFight(digest, d.Bridge, advisor) : kit.Session(digest, d.Bridge, advisor);
            int probed = 0;
            try { probed = ContextProbe == null ? 0 : ContextProbe(); } catch (Exception) { }
            if (probed < 4096 && d.ToolBackend is OpenAIBackend cb && d.Clock() - _ctxAskedAt >= ContextAskEveryS)
            {   // the host knows no size: ask the server (an engine's shape, a llama-server's props)
                _ctxAskedAt = d.Clock();
                try { _ctxAsked = await RimWorldLLM.Mind.Llm.ContextSize.ProbeAsync(cb.Http, cb.Base, cb.ApiKey).ConfigureAwait(false); }
                catch (Exception) { }
            }
            if (probed < 4096) probed = _ctxAsked;
            if (probed >= 4096) ContextTokens = probed;
            if (ContextLearned >= 2048 && ContextLearned < ContextTokens) ContextTokens = ContextLearned;
            _overflowRetry = false;
            int budget = StewardBoard.ChronicleBudget(ContextTokens);
            var tools = session.Tools.Concat(StewardBoard.BoardTools(board, advisor, StewardBoard.FoldCount(board, budget))).ToList();
            CheckAt = null;                                               // this turn is the look; the narrator may ask for the next one
            bool reviewed = false;
            _turnIntent = null;
            // after the first turn the narrator says what is already done and what it means to do before it acts (not mid-fight, not as an advisor)
            bool needReview = RequireReview && !advisor && reason != "combat started" && reason != "chat" && reason != "day review" && ((board["log"] as JArray)?.Count ?? 0) > 0;
            bool reviewAsked = false;                                      // the gate asks once: a model that will not review still gets its turn
            _needReview = needReview;
            int? checkHours = null;
            IVisionLook vision = null;                                     // the look tool: routine turns only, when the setting allows it and the model reads pictures
            bool visionGate = kit is IStewardVisionKit && await VisionOpenAsync().ConfigureAwait(false);     // the look tool is declared whenever the gate is open
            if (visionGate && reason != "combat started" && reason != "combat over" && kit is IStewardVisionKit vk)
            {
                vision = vk.NewLook(digest, d.Bridge, VisionDelay, Look);
                if (vision != null) tools.Add(vision.Spec);
            }
            HashSet<string> allowed = advisor
                ? new HashSet<string>(session.Tools.Select(x => x.Name)) { "note", "add_order", "set_order", "set_charter", "add_lesson", "do_nothing" }
                : new HashSet<string>(tools.Select(x => x.Name));
            _dayReview = "";
            if (reason == "day review" && kit is IStewardReviewKit rk)
            {   // judge, do not act: the board tools and the read tools only
                var board2 = new HashSet<string>(StewardBoard.BoardTools(board, false, StewardBoard.FoldCount(board, budget)).Select(x => x.Name)) { "note", "do_nothing" };
                board2.Remove("review");
                allowed.RemoveWhere(x => !board2.Contains(x) && !rk.ReadTools.Contains(x));
                _dayReview = DayReviewText(rk, digest, board);
            }
            if (vision != null) allowed.Add(vision.ToolName);
            // the fixed declared list (system text / native request) and the AVAILABLE NOW line for what is callable this turn
            IReadOnlyList<ToolSpec> declared = null;
            string available = "";
            if (kit is IStewardCatalogKit ck)
            {
                declared = ck.Declared(advisor, visionGate);
                available = ck.AvailableNow(tools.Where(x => allowed.Contains(x.Name)), declared);
            }
            string alerts = "";
            try { alerts = kit.PlaybookAlerts(digest) ?? ""; }
            catch (Exception e) { LlmLog.Warning("rimworldllm.steward", "steward: playbook alerts failed: " + e); }     // the playbook never takes a cycle down
            // the stable start: settings, charter, orders, lessons, the older chronicle; then the recent turns as real messages; then this turn
            string digestText = kit.RenderDigest(digest);
            var (chronB, hbudget) = MemoryBudget(ContextTokens, PyStr.Len(system) + PyStr.Len(digestText) + PyStr.Len(alerts) + PyStr.Len(available) + 6000
                + (declared == null ? 0 : declared.Sum(x => x.Description.Length + 200)));
            _chronBudget = chronB;
            while (History.Count > 0 && History.Sum(h => h.Chars) > hbudget) History.RemoveRange(0, Math.Min(HistoryDropBlock, History.Count));
            int histCap = d.Cfg.StewardHistoryTurns;
            if (histCap > 0 && History.Count >= histCap)   // high-water mark: a block at a time keeps the cached prefix
            {
                int keepLow = d.Cfg.StewardDeltaNow ? Math.Min(d.Cfg.StewardHistoryKeep, histCap - 1) : 0;   // low-water mark: the newest few stay
                History.RemoveRange(0, keepLow > 0 ? Math.Max(0, History.Count - keepLow) : Math.Min(History.Count, Math.Max(1, histCap / 2)));
            }
            t["memory_budget"] = new JObject { ["context"] = ContextTokens, ["chronicle"] = chronB, ["history"] = hbudget };
            bool deltaOn = d.Cfg.StewardDeltaNow;
            string stable = StableText(board, advisor, History.Count(h => h.Logged));
            // the epoch goes on while the start of the prompt is the one it was opened with; otherwise this look opens a new one (the snap)
            bool cont = deltaOn && !advisor && History.Count > 0 && History[History.Count - 1].Now != null && !_snapNext && _now.Has && stable == _epochStable;
            if (!advisor && !cont) { Snap(); _epochStable = stable; }
            string user = UserText(reason, chat, events, board, digestText, advisor, alerts, available, cont && !advisor);
            string nowText = user;
            var past = new List<JObject>();
            for (int i = 0; i < History.Count; i++)
            {
                bool live = History[i].Now != null && !advisor;
                past.Add(new JObject { ["role"] = "user", ["content"] = (i == 0 ? stable + "\n" : "") + (live ? History[i].Now : History[i].Head) });
                past.AddRange(live ? History[i].Raw : History[i].Msgs);
            }
            if (past.Count == 0) user = stable + "\n" + user;
            t["history_turns"] = History.Count;
            t["system_chars"] = PyStr.Len(system);
            t["user_chars"] = PyStr.Len(user);
            t["user"] = user;                                             // exactly what the narrator read (turn log only)
            t["game"] = d.Bridge.Env.Game;
            t["context_tokens"] = ContextTokens;
            t["chronicle_lines"] = (board["log"] as JArray)?.Count ?? 0;
            t["board_rev"] = board["rev"]?.DeepClone();
            t["callable"] = new JArray(allowed.OrderBy(x => x, StringComparer.Ordinal).Cast<object>().ToArray());

            var edits = new Edits();
            var acts = new List<(string Verb, string Note)>();           // (verb, note) of every success
            int notesUsed = 0, posted = 0, refused = 0, firstRefusals = 0, repeats = 0;
            _turnRefusals.Clear();
            _turnNoops.Clear();
            int dayLen = Math.Max(1, d.Day);
            Func<long, string> stamp = tk => "day " + (tk / dayLen + 1) + " " + (tk % dayLen * 24 / dayLen) + "h";
            Record.Age(d.Bridge.Env.Game, dayLen);

            Task<string> validator(string tool, JObject v)
            {
                if (needReview && !reviewed && tool != "review")
                {
                    if (!reviewAsked)
                    {
                        reviewAsked = true;
                        return Task.FromResult("call review first (worked: what last turn's calls achieved, as the state shows now; failed: what did not work and why; now: what you will do this turn), then " + tool);
                    }
                    reviewed = true;
                    t["review_skipped"] = true;
                }
                if (advisor && session.Acting.Contains(tool) && acts.Count > 0) return Task.FromResult("advisor mode allows one task only; say what you did");
                if (tool == "note" && notesUsed >= MaxNotes) return Task.FromResult("at most " + MaxNotes + " notes per turn");
                int gate = d.Cfg.StewardRepeatGate;                       // off (0) by default: the count is reported, not enforced
                if (gate > 0 && Record.Get(CallKey(tool, v)) is CallRecord seen && seen.Kind == "refused" && seen.Count >= gate)
                    return Task.FromResult("this exact call was refused " + seen.Count + " times since " + stamp(seen.FirstAt) + " (last reason: "
                        + StewardBoard.Plain(seen.Reason, 120) + "); it is not sent again this turn");
                string text = string.Join(" ", v.Properties().Where(p => p.Value.Type == JTokenType.String).Select(p => (string)p.Value));
                bool minorBad = tool == "note" ? AgeGate.Violation(text, false, d.MinorTokens()) : AgeGate.ActionViolation(text, d.MinorTokens());     // a note is speech
                if (minorBad) return Task.FromResult("not allowed: nothing romantic or sexual involving a minor");
                return Task.FromResult<string>(null);
            }

            async Task<JToken> executor(string tool, JObject v)
            {
                if (tool == "do_nothing") return null;
                if (vision != null && tool == vision.ToolName) return await vision.RunAsync(v).ConfigureAwait(false);
                if (tool == "note")
                {
                    string line = CleanLine(Need(v, "text"), 160);
                    if (line == null) return new JObject { ["error"] = "empty note" };
                    notesUsed++;
                    if (await SayAsync("note", line).ConfigureAwait(false))
                    {
                        Stats.Notes++;
                        posted++;
                    }
                    return new JObject { ["done"] = "note posted" };
                }
                if (tool == "review")
                {
                    reviewed = true;
                    _turnIntent = StewardBoard.Plain(JobsJson.Str(v, "now", ""), 200);
                    t["review"] = new JObject { ["worked"] = JobsJson.Str(v, "worked", ""), ["failed"] = JobsJson.Str(v, "failed", ""), ["now"] = _turnIntent };
                    if (FastPlay() && !d.Bridge.Env.Paused)
                        return new JObject { ["done"] = "noted. The game is still running at top speed while you work: if what you will do needs care "
                            + "(a layout, a defence, a fight, several steps), hold it first with set_time pause yes. Then do it, and do not repeat what worked" };
                    return new JObject { ["done"] = "noted; now do it, and do not repeat what worked" };
                }
                if (tool == "check_back")
                {
                    JToken ht = JobsJson.Get(v, "hours");
                    int h = ht != null && (ht.Type == JTokenType.Integer || ht.Type == JTokenType.Float) ? (int)(double)ht : 0;
                    if (h < 1 || h > 24) return new JObject { ["error"] = "hours must be 1 to 24" };
                    checkHours = h;
                    return new JObject { ["done"] = "you will look again in " + h + " game hours" };
                }
                if (Array.IndexOf(StewardBoard.BoardToolNames, tool) >= 0)
                {
                    EditOp op;
                    switch (tool)
                    {
                        case "add_goal": op = new EditOp("add_goal", StewardBoard.Plain(Need(v, "text")), Need(v, "horizon")); break;
                        case "set_goal": op = new EditOp("set_goal", Need(v, "goal_id"), Need(v, "status")); break;
                        case "set_plan": op = new EditOp("set_plan", StewardBoard.Plain(Need(v, "text"))); break;
                        case "add_order":
                            {
                                string kd = JobsJson.Str(v, "kind", "standing");
                                op = new EditOp("add_order", StewardBoard.Plain(Need(v, "text")), kd == "task" ? "task" : "standing");
                                break;
                            }
                        case "set_order":
                            {
                                string os = Need(v, "status");
                                if (Array.IndexOf(StewardBoard.OrderStatuses, os) < 0) return new JObject { ["error"] = "status must be active, in_progress, done or blocked" };
                                op = new EditOp("set_order", Need(v, "order_id"), os, StewardBoard.Plain(JobsJson.Str(v, "note", ""), StewardBoard.OrderNoteMax));
                                break;
                            }
                        case "drop_order": op = new EditOp("drop_order", Need(v, "order_id")); break;
                        case "set_charter": op = new EditOp("set_charter", StewardBoard.Plain(Need(v, "text"), StewardBoard.CharterMax)); break;
                        case "add_lesson": op = new EditOp("add_lesson", StewardBoard.Plain(Need(v, "text"), StewardBoard.LessonMax)); break;
                        case "drop_lesson": op = new EditOp("drop_lesson", Need(v, "lesson_id")); break;
                        case "summarize_chronicle":
                            op = new EditOp("fold_log", "Earlier: " + StewardBoard.Plain(Need(v, "text"), StewardBoard.FoldMax),
                                StewardBoard.FoldCount(board, budget).ToString(System.Globalization.CultureInfo.InvariantCulture));
                            break;
                        default: throw new PyKeyError(tool);
                    }
                    string err = edits.TryAdd(board, op);
                    if (err != null) return new JObject { ["error"] = err };
                    if (op.Kind == "set_order" && (op.B == "done" || op.B == "blocked")) return new JObject { ["done"] = "recorded. Tell the player in your closing line." };
                    return new JObject { ["done"] = "recorded; it is saved to the board at the end of the turn" };
                }
                var outc = await session.RunAsync(tool, v).ConfigureAwait(false);
                string key = CallKey(tool, v);
                long now = d.Bridge.Env.Game;
                if (outc.Result.TryGetValue("unchanged", out JToken un) && Truthy(un))
                {   // the world already matched: neither an act nor a refusal
                    string what = PyJson.Str(outc.Result["done"] ?? new JValue(""));
                    _turnNoops.Add(RefusalLine(tool, v, what));
                    string again = CallRecords.Again(Record.Bump(key, "no change", what, now), stamp);
                    if (again.Length > 0) outc.Result["again"] = again;
                }
                else if (outc.Ok)
                {
                    acts.Add((outc.Verb, outc.Note));
                    Stats.Acts++;
                    Record.Clear(key);
                }
                else if (outc.Result.ContainsKey("refused"))
                {
                    refused++;
                    Stats.Refused++;
                    string why = PyJson.Str(outc.Result["refused"]);
                    _turnRefusals.Add(RefusalLine(tool, v, why));
                    var rec = Record.Bump(key, "refused", why, now);
                    if (rec.Count == 1) firstRefusals++; else repeats++;
                    string again = CallRecords.Again(rec, stamp);
                    if (again.Length > 0) outc.Result["again"] = again;
                }
                return outc.Result;
            }

            var harness = new ToolHarness(d.ToolBackend, tools, d.ToolMode, null, reason == "combat started" ? CombatStartSteps : Steps, 2, BudgetS, StepTimeoutS) { Kind = "steward" };
            _streams++;
            string streamId = "steward-" + Environment.ProcessId + "-" + _streams;
            StewardLiveSink sink = null;
            CancellationTokenSource refreshCts = null;
            Task refresher = null;
            if (Live == null) await StatusAsync("thinking", streamId).ConfigureAwait(false);
            else
            {
                sink = new StewardLiveSink(Live, d.Clock, PartialMinGapS, text => LivePartialOk(text));
                sink.EnsureBegun();
                refreshCts = new CancellationTokenSource();
                refresher = RefreshLoop(sink, refreshCts.Token);
            }
            LoopResult res;
            string idPrefix = "g" + d.Bridge.Env.Game + "t" + (++_turnSeq) + "_";     // tool call ids stay unique across turns
            try
            {
                var allowedSorted = allowed.OrderBy(x => x, StringComparer.Ordinal).ToList();
                res = await harness.RunAsync(system, user, executor, validator, null, o =>
                {
                    o.Allowed = allowedSorted;
                    if (past.Count > 0) o.History = past;
                    o.IdPrefix = idPrefix;
                    o.Declared = declared;
                    o.Slot = d.Cfg.NarratorSlot; o.RepeatEndsDone = true;
                    o.FinalMax = FinalMax;
                    o.MaxTokens = 220;
                    if (sink != null) o.CallOptions = new CallOptions { Sink = sink };
                    if (vision != null) o.TakeAttachment = vision.TakeAttachment;
                    if (reason == "chat")
                        o.FinalCheck = (fin, r) => refused == 0 && (!r.Executed.Any(e => session.Acting.Contains(e.Tool)) || acts.Count > 0 || edits.Any) ? null     // an answer from reads alone is posted as it is
                            : "Before this goes to the player, the record of this turn. " + TurnRecord(acts, edits) + " Reply again in one or two short sentences that agree with this record.";
                }).ConfigureAwait(false);
            }
            catch (Exception e)
            {
                if (vision != null && Look is RoutedLookClient rl && rl.Path == LookPath.Direct && IsImagesNotOffered(e) && !rl.IsOff)
                {
                    rl.Off();                                       // the endpoint refuses pictures in chat: no look for the rest of the session, text only
                    LlmLog.Warning("rimworldllm.steward", "steward: the endpoint refused a picture (images_not_offered); look is off for this session");
                }
                if (sink != null) sink.Finish(null, false, Live);
                throw;
            }
            finally
            {
                if (Live == null) await StatusAsync("idle", streamId).ConfigureAwait(false);
                if (refreshCts != null)
                {
                    refreshCts.Cancel();
                    try { await refresher.ConfigureAwait(false); } catch (OperationCanceledException) { }
                    refreshCts.Dispose();
                }
            }
            t["outcome"] = res.Outcome;
            t["reason_ended"] = res.Reason;
            t["protocol"] = res.Protocol;
            t["failures"] = new JArray(res.Failures.Skip(Math.Max(0, res.Failures.Count - 4)).Cast<object>().ToArray());
            t["rejected"] = new JArray(res.Trace.Where(x => x.Kind == "invalid").Take(6)
                .Select(x => (object)new JArray(x.Step, x.Attempt, x.Error, PyStr.Head(x.Raw ?? "", 400))).ToArray());
            t["executed"] = new JArray(res.Executed.Select(e => (object)new JArray(e.Tool, e.Args, e.Result)).ToArray());
            t["elapsed_s"] = Math.Round(res.ElapsedS, 2);
            LastTurnS = res.ElapsedS;
            foreach (var f in res.Failures)
            {   // the server is smaller than we thought: learn its size, halve the replayed turns, and look again soon
                var mo = Overflow.Match(f);
                if (!mo.Success) continue;
                int n = int.Parse(mo.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
                if (n >= 2048 && (ContextLearned == 0 || n < ContextLearned)) ContextLearned = n;
                if (History.Count > 0) History.RemoveRange(0, Math.Max(1, History.Count / 2));
                _overflowRetry = true;
                t["context_overflow"] = n;
                LlmLog.Warning("rimworldllm.steward", "steward: the prompt overflowed the server's context (" + n + " tokens); the memory is cut to fit");
                break;
            }
            if (vision != null && vision.Looked.Count > 0) t["looks"] = new JArray(vision.Looked.Cast<object>().ToArray());

            // no automatic chat notes: the game writes one greentext line per act itself (from the act's "why")
            // the cycle's final line
            string final = res.Outcome == "final" ? CleanLine(res.FinalText, 500) : null;
            bool away = res.Reason == "away" || (sink != null && sink.Away);
            bool sentFinal = false;
            if (final != null && await SayAsync("narrator", final, sink?.Id).ConfigureAwait(false))
            {
                sentFinal = true;
                Stats.Lines++;
                posted++;
                t["line"] = final;
            }
            else if (chat.Count > 0 && posted == 0 && res.Executed.Count == 0)     // the player asked and would otherwise hear nothing
                await SayAsync("narrator", "I couldn't think that through just now. Ask me again in a moment.").ConfigureAwait(false);
            else if (chat.Count > 0 && posted == 0)
            {   // the loop ended without a final line after calls: a player line always gets an answer, built from the record
                string auto = AutoReply(acts, edits);
                if (await SayAsync("narrator", auto).ConfigureAwait(false)) { t["auto_reply"] = auto; posted++; }
            }
            if (res.Trace.Any(x => x.Kind == "recheck")) t["recheck"] = res.Trace.First(x => x.Kind == "recheck").Error;
            if (sink != null) sink.Finish(sentFinal ? final : null, away && !sentFinal, Live);
            // the goals board: one PUT with the edits and the log line
            // every turn leaves a chronicle line, quiet ones too: the chronicle is the narrator's memory of time passing
            if (!advisor || edits.Any || acts.Count > 0 || _turnRefusals.Count > 0) await SaveBoardAsync(board, edits, reason, chat, acts, t, sentFinal ? final : null).ConfigureAwait(false);
            if (reason == "chat")
            {   // remember what the player said and what this turn did about it
                foreach (var c in chat) _said.Add(new SaidLine { Text = JobsJson.Str(c, "text", ""), At = d.Bridge.Env.Game, Record = _lastLine });
                if (_said.Count > SaidKeep) _said.RemoveRange(0, _said.Count - SaidKeep);
            }
            _checks = reason == "check" ? _checks + 1 : 0;
            t["refused"] = new JArray(_turnRefusals.Cast<object>().ToArray());
            t["noops"] = new JArray(_turnNoops.Cast<object>().ToArray());
            t["refusal_repeats"] = repeats;
            if (!advisor && reason != "day review") _lastCounts = (acts.Count, _turnNoops.Count, _turnRefusals.Count);
            t["same_turns"] = SameTurns;
            if (!advisor && res.Transcript.Count > 0)
            {   // keep this turn as it happened, for the next turns to read as their own past
                int dayU = Math.Max(1, d.Day); long g = d.Bridge.Env.Game;
                var msgs = new List<JObject>();
                var dropIds = new HashSet<string>(StringComparer.Ordinal);
                foreach (var m in res.Transcript)
                {
                    var c = (JObject)m.DeepClone();
                    if (c["content"] != null && c["content"].Type == JTokenType.String)
                    {
                        string cs = StewardBoard.Scrub((string)c["content"]);   // ids nobody can call with
                        c["content"] = cs.Length > HistoryMsgMax ? cs.Substring(0, HistoryMsgMax) + " ..." : cs;
                    }
                    if (c["tool_calls"] is JArray rcs)
                    {   // the replay leaves out the review call (the chronicle keeps its "now"); the turn log keeps everything
                        foreach (var rc in rcs.OfType<JObject>().Where(x => (string)(x["function"]?["name"] ?? x["name"]) == "review").ToList())
                        {
                            if (rc["id"] != null) dropIds.Add((string)rc["id"]);
                            rc.Remove();
                        }
                        if (rcs.Count == 0 && (c["content"] == null || c["content"].Type == JTokenType.Null || (c["content"].Type == JTokenType.String && ((string)c["content"]).Trim().Length == 0))) continue;
                        if (rcs.Count == 0) c.Remove("tool_calls");
                    }
                    if (c["tool_call_id"] != null && dropIds.Contains((string)c["tool_call_id"])) continue;
                    if (c["role"]?.ToString() == "tool" && c["content"] is JValue cv && cv.Type == JTokenType.String && ((string)cv).Contains("\"refused\"") && ((string)cv).Length > ReplayRefusedMax)
                        c["content"] = ((string)cv).Substring(0, ReplayRefusedMax) + " ...";
                    msgs.Add(c);
                }
                string head = "=== AN EARLIER TURN OF YOURS: day " + (g / dayU + 1) + ", " + (g % dayU * 24 / dayU) + "h ===\n" + StewardBoard.Plain(_lastWhy, 500)
                    + "\n(The state of the game at that time is left out. What you called and what came back follows.)";
                var pt = new PastTurn { Head = head, Msgs = msgs, Logged = true, Chars = head.Length + CharsOf(msgs) };
                if (deltaOn)
                {   // the turn stays in the replay exactly as it was sent until the epoch is cut
                    pt.Now = nowText; pt.Raw = res.Transcript.Select(m => (JObject)m.DeepClone()).ToList();
                    pt.Chars = nowText.Length + CharsOf(pt.Raw);
                    _now.Commit();
                    if (vision != null && vision.Looked.Count > 0) _snapNext = true;     // a picture drops the engine's checkpoints
                }
                History.Add(pt);
            }
            t["board_edits"] = new JArray(edits.Ops.Select(o => (object)(o.Kind + ": " + (o.A ?? ""))).ToArray());
            t["steps"] = res.Trace.Count; t["retries"] = res.Retries;
            if (checkHours != null) t["check_back_hours"] = checkHours.Value;
            if (checkHours != null && !advisor) CheckAt = d.Bridge.Env.Game + checkHours.Value * d.Day / 24;
            FollowUp = !advisor && firstRefusals > 0;      // a first refusal gets one early look; a repeated one does not
        }

        /// <summary>"verb args: reason": what was tried (the args but why) and the game's reason.</summary>
        internal static string RefusalLine(string tool, JObject v, string reason)
            => CallKey(tool, v) + ": " + StewardBoard.Plain(reason, 90);

        /// <summary>"verb args" (the args but why): the same call made twice has the same key.</summary>
        internal static string CallKey(string tool, JObject v)
        {
            var args = v == null ? new List<string>() : v.Properties().Where(p => p.Name != "why" && p.Value.Type != JTokenType.Null).Select(p => PyJson.Str(p.Value)).Where(s => s.Length > 0 && s != "none").ToList();
            return StewardBoard.Plain(tool + (args.Count > 0 ? " " + string.Join(" ", args) : ""), 60);
        }

        /// <summary>A combat turn: GET /combat and the plan line, the small combat prompt, the combat tools, three steps. No digest, no
        /// board edits (notes only), no closing chat line (the game prints each act and its why as greentext).</summary>
        private async Task RunCombatAsync(JObject t)
        {
            var d = D;
            var kit = (IStewardCombatKit)Kit;
            JObject view, board;
            try
            {
                view = await d.Bridge.CombatAsync().ConfigureAwait(false);
                board = await d.Bridge.GoalsAsync().ConfigureAwait(false);
            }
            catch (BridgeError e)
            {
                t["error"] = "read failed: " + e.Message;
                Stats.Failed++;
                return;
            }
            if (!Truthy(JobsJson.Get(view, "active")))
            {
                t["skipped"] = "the fight is over";             // the next step sees combat.active false and starts the "combat over" cycle
                return;
            }
            string system = kit.CombatSystemPrompt() + "\n\n" + GameData.DataRule;
            var session = kit.CombatSession(view, d.Bridge);
            var allowed = new HashSet<string>(kit.CombatTools, StringComparer.Ordinal);
            var tools = session.Tools.Concat(StewardBoard.BoardTools(board)).Where(x => allowed.Contains(x.Name)).ToList();
            IReadOnlyList<ToolSpec> declared = null;
            string available = "";
            if (kit is IStewardCatalogKit ck)
            {
                declared = ck.Declared(false, false).Where(x => allowed.Contains(x.Name)).ToList();
                available = ck.AvailableNow(tools, declared) + "\n";
            }
            JToken planTok = JobsJson.Get(board, "plan");
            string plan = StewardBoard.Plain(Truthy(planTok) ? PyJson.Str(planTok) : "", 300);
            string user = string.Join("\n", new[]
            {
                available + "=== COMBAT TURN ===\nA fight is on. Look at the fight below and give the orders it needs now, or call do_nothing if the squad is fine.\n",
                "=== YOUR PLAN ===\n" + (plan.Length > 0 ? plan : "none") + "\n",
                "=== THE FIGHT ===\n" + GameData.DataSection("combat", kit.RenderCombat(view)),
                "Decide now: call at most a couple of tools, then end with done.",
            });
            t["system_chars"] = PyStr.Len(system);
            t["user_chars"] = PyStr.Len(user);
            int notes = 0;

            Task<string> validator(string tool, JObject v)
            {
                if (tool == "note" && notes >= MaxNotes) return Task.FromResult("at most " + MaxNotes + " notes per turn");
                string text = string.Join(" ", v.Properties().Where(p => p.Value.Type == JTokenType.String).Select(p => (string)p.Value));
                bool minorBad = tool == "note" ? AgeGate.Violation(text, false, d.MinorTokens()) : AgeGate.ActionViolation(text, d.MinorTokens());     // a note is speech
                if (minorBad) return Task.FromResult("not allowed: nothing romantic or sexual involving a minor");
                return Task.FromResult<string>(null);
            }

            async Task<JToken> executor(string tool, JObject v)
            {
                if (tool == "do_nothing") return null;
                if (tool == "note")
                {
                    string line = CleanLine(Need(v, "text"), 160);
                    if (line == null) return new JObject { ["error"] = "empty note" };
                    notes++;
                    if (await SayAsync("note", line).ConfigureAwait(false)) Stats.Notes++;
                    return new JObject { ["done"] = "note posted" };
                }
                var outc = await session.RunAsync(tool, v).ConfigureAwait(false);
                if (outc.Ok) Stats.Acts++;
                else if (outc.Result.ContainsKey("refused")) Stats.Refused++;
                return outc.Result;
            }

            var harness = new ToolHarness(d.ToolBackend, tools, d.ToolMode, null, CombatSteps, 2, CombatBudgetS, CombatStepTimeoutS) { Kind = "steward_combat" };
            var allowedSorted = allowed.OrderBy(x => x, StringComparer.Ordinal).ToList();
            LoopResult res = await harness.RunAsync(system, user, executor, validator, null, o =>
            {
                o.Allowed = allowedSorted;
                o.Declared = declared;
                o.Slot = d.Cfg.NarratorSlot;
                o.FinalMax = CombatFinalMax;
                o.MaxTokens = CombatMaxTokens;
            }).ConfigureAwait(false);
            t["outcome"] = res.Outcome;
            t["reason_ended"] = res.Reason;
            t["protocol"] = res.Protocol;
            t["failures"] = new JArray(res.Failures.Skip(Math.Max(0, res.Failures.Count - 4)).Cast<object>().ToArray());
            t["rejected"] = new JArray(res.Trace.Where(x => x.Kind == "invalid").Take(6)
                .Select(x => (object)new JArray(x.Step, x.Attempt, x.Error, PyStr.Head(x.Raw ?? "", 400))).ToArray());
            t["executed"] = new JArray(res.Executed.Select(e => (object)new JArray(e.Tool, e.Args, e.Result)).ToArray());
            t["elapsed_s"] = Math.Round(res.ElapsedS, 2);
        }

        /// <summary>A trade turn: GET /digest, a short prompt with the trade view first, trade_offer and trade, four steps. Skipped (and
        /// the trader stays seen) when food is critical or a fight is on. No board edits, no closing chat line.</summary>
        internal async Task RunTradeAsync(JObject t)
        {
            var d = D;
            var kit = (IStewardTradeKit)Kit;
            JObject digest, board;
            try
            {
                digest = await d.Bridge.DigestAsync().ConfigureAwait(false);
                board = await d.Bridge.GoalsAsync().ConfigureAwait(false);
            }
            catch (BridgeError e)
            {
                t["error"] = "read failed: " + e.Message;
                Stats.Failed++;
                return;
            }
            string skip = CombatOn || Truthy(JobsJson.Get(JobsJson.Get(Vv, "combat") as JObject ?? new JObject(), "active")) ? "a fight is on" : kit.TradeSkip(digest);
            IStewardSession session = string.IsNullOrEmpty(skip) ? kit.TradeSession(digest, d.Bridge) : null;
            if (session != null)
            {
                var names = new HashSet<string>(session.Tools.Select(x => x.Name), StringComparer.Ordinal);
                if (!(names.Contains("trade_offer") && names.Contains("trade"))) skip = "no trader that can be dealt with now";
            }
            if (!string.IsNullOrEmpty(skip))
            {
                t["skipped"] = skip;
                LlmLog.Info("rimworldllm.steward", "steward: trade turn skipped: " + skip);
                return;
            }
            var (view, food) = kit.RenderTrade(digest, TradeNew);
            string system = kit.TradeSystemPrompt() + "\n\n" + GameData.DataRule;
            var allowed = new HashSet<string>(kit.TradeTools, StringComparer.Ordinal);
            var tools = session.Tools.Concat(StewardBoard.BoardTools(board)).Where(x => allowed.Contains(x.Name)).ToList();
            IReadOnlyList<ToolSpec> declared = null;
            string available = "";
            if (kit is IStewardCatalogKit ck)
            {
                declared = ck.Declared(false, false).Where(x => allowed.Contains(x.Name)).ToList();
                available = ck.AvailableNow(tools, declared) + "\n";
            }
            JToken planTok = JobsJson.Get(board, "plan");
            string plan = StewardBoard.Plain(Truthy(planTok) ? PyJson.Str(planTok) : "", 300);
            string user = string.Join("\n", new[]
            {
                available + "=== THE TRADE ===\n" + GameData.DataSection("trade", view),
                food.Length > 0 ? food + "\n" : "",
                "=== YOUR PLAN ===\n" + (plan.Length > 0 ? plan : "none") + "\n",
                "Decide now: look at the offer, make the deal this trader is worth, then end with done.",
            });
            t["system_chars"] = PyStr.Len(system);
            t["user_chars"] = PyStr.Len(user);
            int notes = 0;

            Task<string> validator(string tool, JObject v)
            {
                if (tool == "note" && notes >= MaxNotes) return Task.FromResult("at most " + MaxNotes + " notes per turn");
                string text = string.Join(" ", v.Properties().Where(p => p.Value.Type == JTokenType.String).Select(p => (string)p.Value));
                bool minorBad = tool == "note" ? AgeGate.Violation(text, false, d.MinorTokens()) : AgeGate.ActionViolation(text, d.MinorTokens());     // a note is speech
                if (minorBad) return Task.FromResult("not allowed: nothing romantic or sexual involving a minor");
                return Task.FromResult<string>(null);
            }

            async Task<JToken> executor(string tool, JObject v)
            {
                if (tool == "do_nothing") return null;
                if (tool == "note")
                {
                    string line = CleanLine(Need(v, "text"), 160);
                    if (line == null) return new JObject { ["error"] = "empty note" };
                    notes++;
                    if (await SayAsync("note", line).ConfigureAwait(false)) Stats.Notes++;
                    return new JObject { ["done"] = "note posted" };
                }
                var outc = await session.RunAsync(tool, v).ConfigureAwait(false);
                if (outc.Ok) Stats.Acts++;
                else if (outc.Result.ContainsKey("refused")) Stats.Refused++;
                return outc.Result;
            }

            var harness = new ToolHarness(d.ToolBackend, tools, d.ToolMode, null, TradeSteps, 2, TradeBudgetS, TradeStepTimeoutS) { Kind = "steward_trade" };
            var allowedSorted = allowed.OrderBy(x => x, StringComparer.Ordinal).ToList();
            LoopResult res = await harness.RunAsync(system, user, executor, validator, null, o =>
            {
                o.Allowed = allowedSorted;
                o.Declared = declared;
                o.Slot = d.Cfg.NarratorSlot;
                o.FinalMax = TradeFinalMax;
                o.MaxTokens = TradeMaxTokens;
            }).ConfigureAwait(false);
            t["outcome"] = res.Outcome;
            t["reason_ended"] = res.Reason;
            t["protocol"] = res.Protocol;
            t["failures"] = new JArray(res.Failures.Skip(Math.Max(0, res.Failures.Count - 4)).Cast<object>().ToArray());
            t["rejected"] = new JArray(res.Trace.Where(x => x.Kind == "invalid").Take(6)
                .Select(x => (object)new JArray(x.Step, x.Attempt, x.Error, PyStr.Head(x.Raw ?? "", 400))).ToArray());
            t["executed"] = new JArray(res.Executed.Select(e => (object)new JArray(e.Tool, e.Args, e.Result)).ToArray());
            t["elapsed_s"] = Math.Round(res.ElapsedS, 2);
        }

        private bool LivePartialOk(string text)
        {
            return !AgeGate.Violation(StewardBoard.Plain(text, 500), false, D.MinorTokens());
        }

        private async Task RefreshLoop(StewardLiveSink sink, CancellationToken ct)
        {
            while (!ct.IsCancellationRequested)
            {
                await Task.Delay(LiveRefresh, ct).ConfigureAwait(false);
                sink.Refresh();
            }
        }

        private string LogLine(string reason, List<JObject> chat, List<(string Verb, string Note)> acts, Edits edits, string said = null)
        {
            string label = reason == "chat" ? "Asked" : reason == "heartbeat" ? "Routine look" : reason == "paused" ? "After my pause" : reason == "combat over" ? "After the fight" : reason == "trade" ? "Trade turn" : reason == "check" ? "Check-in" : "On " + reason;
            if (reason == "chat" && chat.Count > 0) label += " (" + StewardBoard.Plain(JobsJson.Str(chat[chat.Count - 1], "text", ""), 50) + ")";
            var quiet = Kit is IStewardReviewKit qk ? qk.QuietVerbs : (IReadOnlyCollection<string>)new string[0];
            var did = acts.Where(a => !quiet.Contains(a.Verb)).Select(a => a.Note).ToList();     // housekeeping (the game clock) is left out
            if (edits.Any) did.Add("updated the goals board");
            foreach (var r in _turnRefusals.Distinct().Take(MaxLoggedRefusals)) did.Add("refused " + r);
            foreach (var r in _turnNoops.Distinct().Take(MaxLoggedRefusals)) did.Add("no change " + r);
            string didText = string.Join("; ", did);
            if (did.Count > 0 && didText == _lastDid) SameTurns++;
            else SameTurns = did.Count > 0 ? 1 : 0;
            _lastDid = did.Count > 0 ? didText : "";
            if (SameTurns >= 2) didText = "same calls and results as the turn before (" + Ordinal(SameTurns) + " time in a row)";
            else if (did.Count == 0) didText = "changed nothing";
            string line = label + ": " + (string.IsNullOrEmpty(_turnIntent) ? "" : "meant to " + _turnIntent + ". Did: ") + didText;
            _lastLine = StewardBoard.Plain(line, 300);
            if (!string.IsNullOrEmpty(said)) line += ". Said: " + StewardBoard.Plain(said, 120);
            return StewardBoard.Plain(line, 400);
        }

        /// <summary>"Changed: ... Refused: ... No change: ..." for this turn, from its results (the reply check and the automatic reply).</summary>
        private string TurnRecord(List<(string Verb, string Note)> acts, Edits edits)
        {
            var changed = acts.Select(a => a.Note).Concat(edits.Ops.Select(o => o.Kind.Replace('_', ' ') + (string.IsNullOrEmpty(o.A) ? "" : " " + StewardBoard.Plain(o.A, 60)))).ToList();
            return "Changed: " + (changed.Count > 0 ? string.Join("; ", changed) : "none") + ". Refused: " + (_turnRefusals.Count > 0 ? string.Join("; ", _turnRefusals.Distinct()) : "none")
                + ". No change: " + (_turnNoops.Count > 0 ? string.Join("; ", _turnNoops.Distinct()) : "none") + ".";
        }

        private string AutoReply(List<(string Verb, string Note)> acts, Edits edits)
        {
            var done = acts.Select(a => a.Note).Concat(edits.Ops.Select(o => o.Kind.Replace('_', ' '))).ToList();
            string s = "Done: " + (done.Count > 0 ? string.Join("; ", done) : "nothing") + "." + (_turnRefusals.Count > 0 ? " Refused: " + string.Join("; ", _turnRefusals.Distinct()) + "." : "");
            return StewardBoard.Plain(s, 300);
        }

        private static readonly System.Text.RegularExpressions.Regex WordRx = new System.Text.RegularExpressions.Regex(@"[\p{L}\p{N}]+", System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        internal static HashSet<string> Words(string s) => new HashSet<string>(WordRx.Matches(s ?? "").Cast<System.Text.RegularExpressions.Match>().Select(m => m.Value.ToLowerInvariant()));

        /// <summary>The share of a's words that b has too (0 when a has fewer than 3 words). Needs no language knowledge.</summary>
        internal static double Overlap(string a, string b)
        {
            var wa = Words(a); if (wa.Count < 3) return 0;
            var wb = Words(b);
            return wa.Count(w => wb.Contains(w)) / (double)wa.Count;
        }

        /// <summary>A player line that repeats one from the last 3 game days, with the record of the turn that answered it; else "".</summary>
        private string RepeatNote(List<JObject> chat, Func<long, string> stamp)
        {
            long now = D.Bridge.Env.Game, day = Math.Max(1, D.Day);
            foreach (var c in chat)
            {
                string text = JobsJson.Str(c, "text", "");
                var hit = _said.Where(x => now - x.At <= 3 * day && Overlap(text, x.Text) >= 0.6).LastOrDefault();
                if (hit != null)
                    return "The player said nearly the same on " + stamp(hit.At) + ". Your record of that turn: " + (hit.Record.Length > 0 ? hit.Record : "(none)")
                        + ". The earlier attempt may not have met it.";
            }
            return "";
        }

        internal static string Ordinal(int n)
        {
            int t = n % 100;
            string suf = t >= 11 && t <= 13 ? "th" : (n % 10) == 1 ? "st" : (n % 10) == 2 ? "nd" : (n % 10) == 3 ? "rd" : "th";
            return n.ToString(System.Globalization.CultureInfo.InvariantCulture) + suf;
        }

        /// <summary>The day review's facts: the kit's headline numbers against yesterday's, the failing calls, the orders, goals,
        /// lessons and plan, and one fixed closing sentence. Nothing in it is advice.</summary>
        private string DayReviewText(IStewardReviewKit rk, JObject digest, JObject board)
        {
            int day = Math.Max(1, D.Day);
            long g = D.Bridge.Env.Game;
            List<KeyValuePair<string, string>> today;
            try { today = rk.ReviewFacts(digest)?.ToList() ?? new List<KeyValuePair<string, string>>(); }
            catch (Exception e) { LlmLog.Warning("rimworldllm.steward", "steward: review facts failed: " + e.Message); today = new List<KeyValuePair<string, string>>(); }
            var bits = new List<string>();
            foreach (var kv in today)
            {
                string was = _reviewFacts?.FirstOrDefault(x => x.Key == kv.Key).Value;
                bits.Add(kv.Key + " " + (was == null ? kv.Value : was == kv.Value ? "unchanged (" + kv.Value + ")" : was + " -> " + kv.Value));
            }
            _reviewFacts = today;
            var o = new List<string> { "=== DAY REVIEW: day " + (g / day + 1) + " ===" };
            o.Add((bits.Count > 0 ? "Since yesterday: " : "") + string.Join(". ", bits) + (bits.Count > 0 ? "." : ""));
            string failing = Record.Render(tk => "day " + (tk / day + 1) + " " + (tk % day * 24 / day) + "h");
            o.Add("Calls that keep failing: " + (failing.Length > 0 ? "\n" + failing.Substring(failing.IndexOf('\n') + 1).TrimEnd('\n') : "none"));
            var orders = (PyJson.Truthy(board["orders"]) ? board["orders"] : null) as JArray ?? new JArray();
            o.Add("What the player asked for:" + (orders.Count > 0 ? "\n" + string.Join("\n", orders.OfType<JObject>().Select(x => StewardBoard.OrderLine(x, g, day)
                + (x["since"] != null && (x["since"].Type == JTokenType.Integer || x["since"].Type == JTokenType.Float) ? " (asked " + ((g - (long)x["since"]) / day) + " days ago)" : ""))) : " none"));
            var goals = (PyJson.Truthy(board["goals"]) ? board["goals"] : null) as JArray ?? new JArray();
            var lessons = (PyJson.Truthy(board["lessons"]) ? board["lessons"] : null) as JArray ?? new JArray();
            string plan = StewardBoard.Plain(board["plan"] ?? new JValue(""), 300);
            o.Add("Your goals: " + (goals.Count > 0 ? string.Join("; ", goals.OfType<JObject>().Select(x => PyJson.Str(x["id"] ?? new JValue("?")) + " [" + PyJson.Str(x["status"] ?? new JValue("open")) + "] " + StewardBoard.Plain(x["text"] ?? new JValue(""), 100))) : "none")
                + ". Your lessons: " + (lessons.Count > 0 ? lessons.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) : "none") + ". Your plan: " + (plan.Length > 0 ? plan : "none") + ".");
            o.Add("This turn is for judging, not acting: only the board and read tools are callable. For each order and goal say whether it is done, continuing or changed "
                + "(set_goal, drop_order, add_goal). Write down what you learned (add_lesson). Rewrite the plan if the facts changed (set_plan).");
            return string.Join("\n", o);
        }

        private async Task SaveBoardAsync(JObject board, Edits edits, string reason, List<JObject> chat, List<(string Verb, string Note)> acts, JObject t, string said = null)
        {
            var bridge = D.Bridge;
            string line = LogLine(reason, chat, acts, edits, said);
            for (int attempt = 0; attempt < 2; attempt++)
            {
                JObject fields;
                try { fields = edits.Any ? edits.Apply(board) : new JObject(); }
                catch (PyValueError e)                           // the board changed under us and an edit no longer fits: keep the log
                {
                    LlmLog.Info("rimworldllm.steward", "steward: board edit dropped: " + e.Message);
                    fields = new JObject();
                }
                var body = new JObject { ["log_add"] = new JArray(line) };
                foreach (var p in fields.Properties()) body[p.Name] = p.Value;
                try
                {
                    await bridge.PutGoalsAsync((int)JobsJson.PyInt(JobsJson.Get(board, "rev") ?? new JValue(0)), body).ConfigureAwait(false);
                    t["board_saved"] = true;
                    return;
                }
                catch (BridgeError e)
                {
                    if (e.Code != "conflict" || attempt > 0)
                    {
                        LlmLog.Warning("rimworldllm.steward", "steward: goals board not saved: " + e.Message);
                        return;
                    }
                    try { board = await bridge.GoalsAsync().ConfigureAwait(false); }      // stale rev: take the player's board and replay our edits on it
                    catch (BridgeError) { return; }
                }
            }
        }

        private string StableText(JObject board, bool advisor, int hideLast)
        {
            var st = JobsJson.Get(Vv, "settings") as JObject ?? new JObject();
            var parts = new List<string>();
            // most stable first (the engine's prompt cache keeps the unchanged start): settings, mode, memory; then the turn
            var sets = new List<string>();
            JToken mayPause = JobsJson.Get(st, "may_pause_for_emergencies");
            sets.Add(Truthy(JobsJson.Get(st, "controls_speed")) ? "You may change the game speed or pause it whenever you like."
                : (mayPause == null || Truthy(mayPause)
                    ? "You may not change the game speed. You may pause only in a real emergency (set_time with emergency yes)."
                    : "You may not pause the game or change its speed."));
            if (Truthy(JobsJson.Get(st, "fast_play")))
                sets.Add("Fast play: the game runs at top speed (4), where an hour of game time passes in a few real seconds and one turn of yours "
                    + "can cost hours. Before work that needs care (laying out a build, planning a defence, a fight, a hard choice) hold the game: "
                    + "set_time pause yes. While it is held you get further turns to finish the work (at most " + MaxHeldTurns + ", then it resumes on its own). "
                    + "When you are done, resume with set_time speed 4. Routine looks need no hold.");
            parts.Add("=== SETTINGS ===\n" + string.Join(" ", sets) + "\n");
            if (advisor)
                parts.Add("=== MODE ===\nThe narrator is not playing: you are only an advisor. Act only on what the player's message explicitly asks, "
                          + "at most one task, and say what you did.\n");
            int day = Math.Max(1, D.Day);
            parts.Add(StewardBoard.RenderMemory(board, tk => "day " + (tk / day + 1) + " " + (tk % day * 24 / day) + "h", _chronBudget, hideLast, D.Bridge.Env.Game, day) + "\n");
            return string.Join("\n", parts);
        }

        private string UserText(string reason, List<JObject> chat, List<string> events, JObject board, string digestText, bool advisor, string alerts, string available, bool delta)
        {
            var parts = new List<string>();
            int day = Math.Max(1, D.Day);
            if (!delta && !advisor) _now.Reset();
            parts.Add("=== NOW: day " + (D.Bridge.Env.Game / day + 1) + ", " + (D.Bridge.Env.Game % day * 24 / day) + "h ===");
            parts.Add("=== YOUR GOALS AND PLAN ===\n" + _now.Goals(StewardBoard.RenderGoals(board) + "\n", delta));
            parts.Add("=== THE STATE OF THE GAME ===\n" + (delta ? "(The key sections and what changed since your last look are shown in full; the rest is as you last read it.)\n" : "")
                + GameData.DataSection("digest", _now.Digest(digestText, delta,
                    new HashSet<string>((D.Cfg.StewardNowAlways ?? "").Split(',').Select(x => x.Trim()).Where(x => x.Length > 0)))));
            string alertBlock = PyStr.Strip(alerts).Length > 0 ? alerts.TrimEnd('\n') + "\n" : "";
            string alertPart = _now.Alerts(alertBlock, delta);
            if (alertPart.Length > 0) parts.Add(alertPart);
            string availPart = _now.Available(available.Length > 0 ? available + "\n" : "", delta);
            if (availPart.Length > 0) parts.Add(availPart);
            string failing = Record.Render(tk => "day " + (tk / day + 1) + " " + (tk % day * 24 / day) + "h");
            if (failing.Length > 0 && reason != "day review") parts.Add(failing);
            if (_lastCounts is (int la, int ln, int lr) && reason != "day review")
                parts.Add("LAST TURN: " + la + (la == 1 ? " call" : " calls") + " changed something, " + ln + " no change, " + lr + " refused"
                    + (lr > 0 ? " (see the board log and the failing calls)" : "") + ".\n");
            var why = new List<string>();
            if (SameTurns >= 3) why.Add("Your last " + SameTurns + " turns made the same calls and got the same results.");
            if (reason == "day review" && _dayReview.Length > 0) why.Add(_dayReview);
            if (chat.Count > 0)
            {
                why.Add("The player said in the chat:\n" + string.Join("\n", chat.Select(c => "> " + StewardBoard.Plain(JobsJson.Str(c, "text", ""), 500))));
                string rep = RepeatNote(chat, tk => "day " + (tk / day + 1) + " " + (tk % day * 24 / day) + "h");
                if (rep.Length > 0) why.Add(rep);
            }
            if (reason == "heartbeat") why.Add("Routine look: time has passed since you last checked. Look for what needs doing.");
            else if (reason == "check")
                why.Add("Check-in: a little time has passed since your last turn. See in the state and the board log whether it worked; fix what was refused "
                    + "(its reason says how), then carry on with the plan.");
            else if (reason == "event") why.Add("Something important happened (see below). Deal with it first.");
            else if (reason == "combat started")
                why.Add("A fight has started (see COMBAT in the state below). Act now: draft the fighters and put them in cover or at the chokepoint, "
                    + "send non-fighters indoors, then plan defences if there is time. Leave the long-term work for later.");
            else if (reason == "combat over")
                why.Add("The fight is over. Undraft the fighters (squad undraft), rescue the downed, make sure the wounded are tended, "
                    + "check fires, and send everyone back to work. Then the routine look.");
            else if (reason == "dialog") why.Add("A window or letter is waiting for a choice (see OPEN DIALOGS in the state). Answer it with choose.");
            else if (reason == "paused" && FastPlay())
                why.Add((Truthy(JobsJson.Get(Vv, "paused_by_narrator"))
                        ? "You are holding the game (paused turn " + HeldTurns + " of " + MaxHeldTurns + "). Finish what you paused for, "
                        : "The game paused itself (a threat or a letter, not you): nothing moves until you resume (paused turn " + HeldTurns + " of " + MaxHeldTurns + "). Deal with what it paused for, ")
                    + "then resume with set_time speed 4.");
            else if (reason == "paused")
                why.Add("The game is paused because you paused it for an emergency. If it is handled, unpause with set_time (pause no); otherwise carry on.");
            if (FastPlay() && !D.Bridge.Env.Paused && PaceHoursPerS > 0 && LastTurnS > 0)
                why.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "The game runs while you think: about {0:0.#} game hours pass per real minute. Your last turn took {1:0} s, so about {2:0.#} game hours went by "
                    + "while you decided. If this turn needs more than a quick look, hold the game right after review (set_time pause yes).",
                    PaceHoursPerS * 60, LastTurnS, PaceHoursPerS * LastTurnS));
            if (events.Count > 0) why.Add("Since you last looked:\n" + string.Join("\n", events.Select(x => "- " + x)));
            if (reason == "event" || reason == "combat started" || reason == "dialog")
            {
                var ip = StewardBoard.OrderIds(board, "in_progress");
                if (ip.Count > 0) why.Add("In progress when this happened: " + string.Join(", ", ip) + ".");
            }
            else if (reason == "combat over")
            {
                var op = StewardBoard.OrderIds(board, "active", "in_progress");
                if (op.Count > 0) why.Add("Open orders: " + string.Join(", ", op) + ".");
            }
            _lastWhy = string.Join(" ", why);
            parts.Add("=== WHY YOU WOKE ===\n" + string.Join("\n", why) + "\n");
            parts.Add(reason == "chat" && !advisor ? ChatClose
                : reason == "day review"
                ? "Judge now, in keeping with your charter: update the board with the tools above, then end with done (or one short chat line if the player should hear it)."
                : _needReview
                ? "Decide now, in keeping with your charter: first call review (what last turn achieved, what failed and why, what you will do now), then the tools you need, then end with one short chat line for the player (or done)."
                : "Decide now, in keeping with your charter: call the tools you need, then end with one short chat line for the player (or done).");
            return string.Join("\n", parts);
        }
    }

    /// <summary>NEW: turns the stream events of a cycle's model calls into IChatLive calls: thinking at the first Sent/Queued, progress,
    /// typing at the first token, the partial final line throttled to at most 8 a second, and a refresh at least every 60 s.</summary>
    internal sealed class StewardLiveSink : ILlmStreamSink
    {
        private readonly IChatLive _live;
        private readonly Func<double> _clock;
        private readonly double _partialGap;
        private readonly Func<string, bool> _partialOk;
        private readonly object _gate = new object();
        private string _id;
        private bool _typing, _ended, _blocked;
        private double _lastProgressAt = double.NegativeInfinity, _lastPartialAt = double.NegativeInfinity, _progress = -1;
        private string _lastText, _shown;
        public bool Away { get; private set; }

        public StewardLiveSink(IChatLive live, Func<double> clock, double partialGap, Func<string, bool> partialOk)
        {
            _live = live; _clock = clock; _partialGap = partialGap; _partialOk = partialOk;
        }

        public string Id { get { lock (_gate) return _id; } }

        private void Safe(Action a)
        {
            try { a(); }
            catch (Exception e) { LlmLog.Debug("rimworldllm.steward", "steward: live chat call failed: " + e.Message); }
        }

        public void EnsureBegun()
        {
            lock (_gate)
            {
                if (_id != null || _ended) return;
                Safe(() => _id = _live.Begin("narrator", null, "Narrator"));
            }
        }

        public void OnEvent(StreamEvent e)
        {
            lock (_gate)
            {
                if (_ended) return;
                switch (e.Kind)
                {
                    case StreamEventKind.Sent:
                    case StreamEventKind.Queued:
                        EnsureBegunLocked();
                        if (_typing)                          // a later step of the loop: back to thinking, no figure
                        {
                            _typing = false;
                            _lastText = null;
                            _progress = -1;
                            if (_id != null) Safe(() => _live.Progress(_id, -1));
                        }
                        break;
                    case StreamEventKind.Progress:
                        EnsureBegunLocked();
                        if (_typing || _id == null || e.Total <= 0) break;
                        _progress = Math.Max(0.0, Math.Min(1.0, (double)e.Processed / e.Total));
                        double now = _clock();
                        if (now - _lastProgressAt >= 0.25)
                        {
                            _lastProgressAt = now;
                            Safe(() => _live.Progress(_id, _progress));
                        }
                        break;
                    case StreamEventKind.FirstToken:
                        EnsureBegunLocked();
                        if (_id != null && !_typing)
                        {
                            _typing = true;
                            Safe(() => _live.Typing(_id));
                        }
                        break;
                    case StreamEventKind.Partial:
                        EnsureBegunLocked();
                        PartialLocked(FinalText.Decode(e.Text), false);
                        break;
                    case StreamEventKind.Done:
                        PartialLocked(_lastText, true);       // the trailing partial the throttle held back
                        break;
                    case StreamEventKind.Error:
                        if (e.Exception is BackendAway || e.Exception is LlmAway) Away = true;
                        break;
                }
            }
        }

        private void EnsureBegunLocked()
        {
            if (_id == null && !_ended) Safe(() => _id = _live.Begin("narrator", null, "Narrator"));
        }

        private void PartialLocked(string decoded, bool flush)
        {
            if (_id == null || _blocked || string.IsNullOrEmpty(decoded)) return;
            string text = PyStr.Head(decoded, 500);
            if (!flush)
            {
                if (!_partialOk(text)) { _blocked = true; return; }      // never show what the age gate would drop
                _lastText = text;
            }
            if (text == _shown) return;
            double now = _clock();
            if (!flush && now - _lastPartialAt < _partialGap) return;
            _lastPartialAt = now;
            _shown = text;
            Safe(() => _live.Partial(_id, text));
        }

        /// <summary>Re-send the live state so the mod keeps the stream (it drops one silent for 90 s).</summary>
        public void Refresh()
        {
            lock (_gate)
            {
                if (_ended || _id == null) return;
                if (_typing && _shown != null) Safe(() => _live.Partial(_id, _shown));
                else Safe(() => _live.Progress(_id, _progress));
            }
        }

        /// <summary>The cycle is over. finalLine posted: End with it. away: End with the paused note. Otherwise Cancel (no line).</summary>
        public void Finish(string finalLine, bool away, IChatLive live)
        {
            lock (_gate)
            {
                if (_ended) return;
                _ended = true;
                if (_id == null) return;
                if (finalLine != null) Safe(() => live.End(_id, finalLine));
                else if (away) Safe(() => live.End(_id, Steward.PausedNote));
                else Safe(() => live.Cancel(_id));
            }
        }
    }
}
