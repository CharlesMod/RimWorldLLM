// Milestone 4 (player direction): orders with a kind and a status the narrator keeps true, the chat turn, a repeated request
// named, and the reply that agrees with the record.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Bridge;
using RimWorldLLM.Mind;
using RimWorldLLM.Tests.Mind.Fakes;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class OrderBoardTests
    {
        [Fact]
        public void NewOrdersGetDefaultsAndStatusMovesStampUpdated()
        {
            var b = new GoalsBoard();
            Assert.Null(b.Replace(JObject.Parse(@"{""orders"": [{""text"": ""Build a research bench"", ""kind"": ""task""}]}"), 100));
            var o = (JObject)b.ToJson()["orders"][0];
            Assert.Equal("task", (string)o["kind"]); Assert.Equal("active", (string)o["status"]);
            Assert.Equal(100, (int)o["since"]); Assert.Equal(100, (int)o["updated"]);
            Assert.Null(b.Replace(JObject.Parse(@"{""orders"": [{""id"": ""o1"", ""text"": ""Build a research bench"", ""status"": ""in_progress"", ""note"": ""blueprint placed""}]}"), 500));
            o = (JObject)b.ToJson()["orders"][0];
            Assert.Equal("in_progress", (string)o["status"]); Assert.Equal("blueprint placed", (string)o["note"]);
            Assert.Equal(100, (int)o["since"]); Assert.Equal(500, (int)o["updated"]);
            Assert.Null(b.Replace(JObject.Parse(@"{""orders"": [{""id"": ""o1"", ""text"": ""Build a research bench""}]}"), 900));
            Assert.Equal(500, (int)b.ToJson()["orders"][0]["updated"]);            // nothing moved
            Assert.Contains("status must be", b.Replace(JObject.Parse(@"{""orders"": [{""text"": ""x"", ""status"": ""maybe""}]}"), 1));
        }

        [Fact]
        public void OldSavesLoadAsStandingAndActive()
        {
            var b = new GoalsBoard();
            b.Import(JObject.Parse(@"{""orders"": [{""id"": ""o3"", ""text"": ""Keep 20 meals"", ""by"": ""player""}], ""order_seq"": 3}"));
            var o = (JObject)b.ToJson()["orders"][0];
            Assert.Equal("standing", (string)o["kind"]); Assert.Equal("active", (string)o["status"]); Assert.Equal("", (string)o["note"]);
            var again = new GoalsBoard(); again.Import(b.Export());
            Assert.Equal(o.ToString(), again.ToJson()["orders"][0].ToString());
        }

        [Fact]
        public void EditsSetAnOrderAndAddWithAKind()
        {
            var board = JObject.Parse(@"{""orders"": [{""id"": ""o1"", ""text"": ""x"", ""status"": ""active""}]}");
            var e = new Edits();
            Assert.Null(e.TryAdd(board, new EditOp("set_order", "o1", "blocked", "there is no caravan tool")));
            Assert.Null(e.TryAdd(board, new EditOp("add_order", "Build a bench", "task")));
            Assert.Equal("no order o9", e.TryAdd(board, new EditOp("set_order", "o9", "done")));
            var put = (JArray)e.Apply(board)["orders"];
            Assert.Equal("blocked", (string)put[0]["status"]); Assert.Equal("there is no caravan tool", (string)put[0]["note"]);
            Assert.Equal("task", (string)put[1]["kind"]);
        }

        [Fact]
        public void OrderLinesShowStatusSinceAndStaleness()
        {
            var o = JObject.Parse(@"{""id"": ""o2"", ""text"": ""Build a research bench."", ""kind"": ""task"", ""status"": ""in_progress"", ""note"": ""waiting for steel"", ""since"": 60000, ""updated"": 60000}");
            Assert.Equal("- o2 [task, in progress since day 2] Build a research bench. Note: waiting for steel (status last updated 3 days ago)",
                StewardBoard.OrderLine(o, 60000 + 3 * 60000 + 10, 60000));
            Assert.Equal("- o2 [task, in progress since day 2] Build a research bench. Note: waiting for steel", StewardBoard.OrderLine(o, 60000 + 60000, 60000));
            Assert.Equal("- o5 [standing, active] Keep meals", StewardBoard.OrderLine(JObject.Parse(@"{""id"": ""o5"", ""text"": ""Keep meals""}")));
            Assert.Contains(StewardBoard.OrdersHeading, StewardBoard.RenderMemory(new JObject(), null, 9000));
        }

        [Theory]
        [InlineData("please build a research bench now", "build a research bench please", true)]
        [InlineData("please build a research bench now", "how is the food doing today", false)]
        [InlineData("yes", "yes", false)]
        public void OverlapNeedsNoLanguage(string a, string b, bool repeat) => Assert.Equal(repeat, Steward.Overlap(b, a) >= 0.6);
    }

    [Collection("AdultState")]
    public class M4WorldTests
    {
        static string Call(string tool, object args) => WRig.Call(tool, args);
        static readonly object Pause = new { pause = "yes", speed = "leave", emergency = "no" };

        [Fact]
        public async Task AChatReplyAfterARefusalIsCheckedOnce()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done,
                Call("set_time", Pause), WRig.Final("Paused it for you."), WRig.Final("I could not pause: pausing needs an emergency.") });
            w.Fb.ActRefuse["time"] = "pausing needs an emergency";
            await WRig.Cycle(w);
            WRig.Chat(w, "pause the game please");
            await WRig.Cycle(w);
            string recheck = WRig.Json(fake.Calls[3]);
            Assert.Contains("Before this goes to the player, the record of this turn.", recheck);
            Assert.Contains("Refused: set_time", recheck);
            Assert.Equal("I could not pause: pausing needs an emergency.", WRig.Lines(w, "narrator").Last());
            var tr = st.Stats.Trace.Last();
            Assert.Equal(0, (int)tr["retries"]);
            Assert.NotNull(tr["recheck"]);
            Assert.Contains(Steward.ChatClose, WRig.User(fake.Calls[1]));
        }

        [Fact]
        public async Task OnlySuccessesPostTheFirstReply()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done,
                Call("set_work", new { pawn = "Ana", work = "Cooking", priority = 1 }), WRig.Final("Ana cooks first now."), WRig.Final("never") });
            await WRig.Cycle(w);
            WRig.Chat(w, "speed it up");
            await WRig.Cycle(w);
            Assert.Equal(3, fake.Calls.Count);
            Assert.Equal("Ana cooks first now.", WRig.Lines(w, "narrator").Last());
        }

        [Fact]
        public async Task ANoFinalChatTurnStillAnswersFromTheRecord()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done,
                Call("set_work", new { pawn = "Ana", work = "Cooking", priority = 1 }), WRig.Done });
            await WRig.Cycle(w);
            WRig.Chat(w, "speed it up");
            await WRig.Cycle(w);
            Assert.StartsWith("Done: ", WRig.Lines(w, "narrator").Last());
            Assert.NotNull(st.Stats.Trace.Last()["auto_reply"]);
        }

        [Fact]
        public async Task SetOrderKeepsTheStatusAndAsksForAReport()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done,
                Call("set_order", new { order_id = "o1", status = "blocked", note = "there is no caravan tool" }), WRig.Final("No caravans yet, so that one is blocked.") });
            w.Fb.GoalsBoard["orders"] = JArray.Parse(@"[{""id"": ""o1"", ""text"": ""Send a caravan to the town"", ""by"": ""player"", ""kind"": ""task"", ""status"": ""active"", ""note"": """", ""since"": 1000, ""updated"": 1000}]");
            await WRig.Cycle(w);
            Assert.Contains("[task, active since day 1] Send a caravan", WRig.User(fake.Calls[0]));
            WRig.Chat(w, "how is the caravan going?");
            await WRig.Cycle(w);
            Assert.Contains("Tell the player in your closing line", WRig.Json(fake.Calls[2]));
            var o = (JObject)w.Fb.GoalsBoard["orders"][0];
            Assert.Equal("blocked", (string)o["status"]); Assert.Equal("there is no caravan tool", (string)o["note"]);
            Assert.Equal(3, fake.Calls.Count);                                   // a board edit is a result: no recheck
        }

        [Fact]
        public async Task ARepeatedRequestIsNamedWithItsRecord()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done, WRig.Final("On it."), WRig.Final("On it."), WRig.Final("Fine."), WRig.Final("Fine.") });
            await WRig.Cycle(w);
            WRig.Chat(w, "please build a research bench now");
            await WRig.Cycle(w);
            w.Fb.Tick += 2500;
            WRig.Chat(w, "build a research bench please");
            await WRig.Cycle(w);
            string u = WRig.User(fake.Calls[2]);                                // a plain answer is not rechecked
            Assert.Contains("The player said nearly the same on day ", u);
            Assert.Contains("Your record of that turn: Asked (please build a research bench now)", u);
            Assert.DoesNotContain("nearly the same", WRig.User(fake.Calls[1]));
        }
    }
}
