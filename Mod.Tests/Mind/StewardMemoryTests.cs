// The narrator's long memory: the review gate, earlier turns replayed as real messages, the stable block first, the turn log,
// charter and lessons on the board, and the chronicle summary.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class StewardMemoryTests
    {
        static object V(object o) => JObject.FromObject(o);

        [Fact]
        public async Task AfterTheFirstTurnTheFirstCallMustBeReview()
        {
            Rig.NoEnv();
            using var world = new JobsWorld();
            var (w, st, fake) = await Rig.Boot(world, new object[] { Rig.Final("first") });
            await Rig.Cycle(w);                                                   // turn 1: no chronicle yet, no review needed
            Assert.Single(fake.Calls);
            st.RequireReview = true;
            fake.Calls.Clear(); fake.Script.Clear();
            fake.Script.AddRange(new object[] {
                Rig.Call("set_time", new { pause = "no", speed = "leave", emergency = "no" }),            // refused: review first
                Rig.Call("review", new { worked = "the field is laid", failed = "none", now = "nothing new" }),
                Rig.Final("all quiet") });
            w.Real += 30; w.Fb.Tick += 7 * 2500;
            await Rig.Cycle(w);
            var tr = st.Stats.Trace.Last();
            Assert.Contains(((JArray)tr["failures"]).Select(x => (string)x), f => f.Contains("call review first"));
            Assert.Equal("nothing new", (string)tr["review"]["now"]);
            Assert.Contains("meant to nothing new", (string)((JArray)w.Fb.GoalsBoard["log"]).Last["text"]);
        }

        [Fact]
        public async Task TheReviewGateAsksOnceAndNeverCostsTheTurn()
        {
            Rig.NoEnv();
            using var world = new JobsWorld();
            var (w, st, fake) = await Rig.Boot(world, new object[] { Rig.Final("first") });
            await Rig.Cycle(w);
            st.RequireReview = true;
            fake.Calls.Clear(); fake.Script.Clear();
            fake.Script.AddRange(new object[] {
                Rig.Call("set_time", new { pause = "no", speed = "leave", emergency = "no" }),            // refused once
                Rig.Call("set_time", new { pause = "no", speed = "leave", emergency = "no" }),            // let through
                Rig.Final("on with it") });
            w.Real += 30; w.Fb.Tick += 7 * 2500;
            await Rig.Cycle(w);
            var tr = st.Stats.Trace.Last();
            Assert.Single(((JArray)tr["failures"]).Select(x => (string)x).Where(f => f.Contains("call review first")));
            Assert.True((bool)tr["review_skipped"]);
            Assert.Contains("set_time", tr["executed"].ToString());
            Assert.Single((JArray)tr["rejected"]);
            Assert.Contains("first call review", User(fake.Calls[0].Messages));
        }

        static string User(IReadOnlyList<JObject> m) => (string)m[m.Count - 1]["content"];

        [Fact]
        public async Task EarlierTurnsAreReplayedAsRealMessagesAfterTheStableBlock()
        {
            Rig.NoEnv();
            using var world = new JobsWorld();
            var (w, st, fake) = await Rig.Boot(world, new object[] { Rig.Call("add_lesson", new { text = "Ana cooks well" }), Rig.Final("noted") });
            await Rig.Cycle(w);
            fake.Calls.Clear(); fake.Script.Clear(); fake.Script.Add(Rig.Final("again"));
            w.Real += 30; w.Fb.Tick += 7 * 2500;
            await Rig.Cycle(w);
            var m = fake.Calls[0].Messages;
            Assert.Equal("system", (string)m[0]["role"]);
            Assert.Equal("user", (string)m[1]["role"]);
            string first = (string)m[1]["content"];
            Assert.True(first.IndexOf("=== YOUR CHARTER") < first.IndexOf("=== LESSONS YOU KEPT") && first.IndexOf("=== LESSONS YOU KEPT") < first.IndexOf("=== AN EARLIER TURN OF YOURS"));
            Assert.Contains("Ana cooks well", first);
            Assert.Contains(m.Skip(2), x => (string)x["role"] == "assistant" && ((string)x["content"]).Contains("add_lesson"));      // its own call
            Assert.Contains(m.Skip(2), x => (string)x["role"] == "user" && ((string)x["content"]).Contains("Result of add_lesson"));  // and what came back
            string last = (string)m[m.Count - 1]["content"];
            Assert.StartsWith("=== NOW: ", last);
            Assert.Contains("=== THE STATE OF THE GAME ===", last);
            Assert.True(last.IndexOf("=== THE STATE OF THE GAME ===") < last.IndexOf("=== WHY YOU WOKE ==="));
            Assert.Equal(1, (int)st.Stats.Trace.Last()["history_turns"]);
        }

        [Fact]
        public async Task EveryTurnIsWrittenToTheTurnLogWithWhatTheNarratorRead()
        {
            Rig.NoEnv();
            using var world = new JobsWorld();
            var (w, st, fake) = await Rig.Boot(world, new object[] { Rig.Final("hello") });
            await Rig.Cycle(w);
            string path = Path.Combine(w.Cfg.DataDir, Steward.TurnLogName);
            Assert.True(File.Exists(path));
            var t = JObject.Parse(File.ReadAllLines(path).Last());
            Assert.Equal("heartbeat", (string)t["reason"]);
            Assert.Contains("=== WHY YOU WOKE ===", (string)t["user"]);
            Assert.Equal("hello", (string)t["line"]);
            Assert.NotNull(t["callable"]); Assert.NotNull(t["ts"]);
            Assert.Null(st.Stats.Trace.Last()["user"]);                          // the in-memory trace stays small
        }

        [Fact]
        public async Task CharterLessonsAndCheckBackGoToTheBoardAndTheWake()
        {
            Rig.NoEnv();
            using var world = new JobsWorld();
            var (w, st, fake) = await Rig.Boot(world, new object[] {
                Rig.Call("set_charter", new { text = "Play rich and ruthless." }),
                Rig.Call("add_lesson", new { text = "Far stacks need no haul order." }),
                Rig.Call("check_back", new { hours = 3, why = "since the stove is due" }),
                Rig.Final("ok") });
            await Rig.Cycle(w);
            Assert.Equal("Play rich and ruthless.", (string)w.Fb.GoalsBoard["charter"]);
            Assert.Equal("Far stacks need no haul order.", (string)((JArray)w.Fb.GoalsBoard["lessons"])[0]["text"]);
            Assert.NotNull(st.CheckAt);
            Assert.Equal(3, (int)st.Stats.Trace.Last()["check_back_hours"]);
        }

        [Theory]
        [InlineData(32768)]
        [InlineData(65536)]
        [InlineData(8192)]
        public void TheMemoryFitsTheContext(int ctx)
        {
            int fixedChars = 30000;
            var (c, h) = Steward.MemoryBudget(ctx, fixedChars);
            Assert.True(c >= 2000);
            if (fixedChars + Steward.TurnGrowthChars + 4000 > ctx * Steward.CharsPerToken) { Assert.Equal(0, h); return; }     // too small: no turns replayed
            Assert.True(fixedChars + c + h + Steward.TurnGrowthChars <= ctx * Steward.CharsPerToken, c + " + " + h);
        }

        [Fact]
        public async Task AnOverflowTeachesTheContextSizeAndCutsTheHistory()
        {
            Rig.NoEnv();
            using var world = new JobsWorld();
            var (w, st, fake) = await Rig.Boot(world, new object[] { Rig.Final("one") });
            for (int i = 0; i < 4; i++) { w.Real += 30; w.Fb.Tick += 7 * 2500; await Rig.Cycle(w); }
            int before = st.History.Count;
            Assert.True(before >= 3);
            fake.Throw = new RimWorldLLM.Mind.ToolLoop.BackendError("HTTP 400: request (33563 tokens) exceeds the available context size (32768 tokens), try increasing it");
            w.Real += 30; w.Fb.Tick += 7 * 2500;
            await Rig.Cycle(w);
            Assert.Equal(32768, st.ContextLearned);
            Assert.True(st.History.Count < before);
            Assert.Equal(32768, (int)st.Stats.Trace.Last()["context_overflow"]);
            fake.Throw = null;
            w.Real += 30;                                                           // no game time: the retry wakes at once
            await Rig.Cycle(w);
            Assert.Equal("check", (string)st.Stats.Trace.Last()["reason"]);
            Assert.Equal(32768, (int)st.Stats.Trace.Last()["memory_budget"]["context"]);
        }

        [Fact]
        public void TheChronicleIsSummarizedOnlyWhenLongAndTheMemoryKeepsItsOrder()
        {
            var board = new JObject { ["log"] = new JArray(Enumerable.Range(0, 30).Select(i => (object)new JObject { ["tick"] = i * 2500, ["text"] = "turn " + i + " " + new string('x', 200) })) };
            Assert.Equal(0, StewardBoard.FoldCount(board, 100000));
            Assert.Equal(15, StewardBoard.FoldCount(board, 6000));
            var e = new Edits();
            Assert.Null(e.TryAdd(board, new EditOp("fold_log", "Earlier: settled in", "15")));
            var f = e.Apply(board);
            Assert.Equal(15, (int)f["log_fold"]["count"]);
            Assert.NotNull(e.TryAdd(board, new EditOp("fold_log", "again", "15")));           // once a turn
            string mem = StewardBoard.RenderMemory(board, t => "day " + (t / 60000 + 1), 100000, 5);
            Assert.True(mem.IndexOf("=== YOUR CHARTER") < mem.IndexOf("=== WHAT THE PLAYER ASKED FOR") && mem.IndexOf("=== WHAT THE PLAYER ASKED FOR") < mem.IndexOf("=== LESSONS")
                && mem.IndexOf("=== LESSONS") < mem.IndexOf("=== YOUR CHRONICLE"));
            Assert.Contains("turn 24 ", mem); Assert.DoesNotContain("turn 25 ", mem);   // the last 5 follow as real messages
            Assert.Contains(StewardBoard.DefaultCharter, mem);
        }
    }
}
