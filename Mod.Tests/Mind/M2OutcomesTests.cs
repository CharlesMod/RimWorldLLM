// Milestone 2 (outcomes that are honest and remembered): no change is a result, refusals with causes, failing calls counted
// across turns, the grouped orders ledger, and forgiving arguments.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Bridge;
using RimWorldLLM.Mind;
using RimWorldLLM.Mind.RimWorld;
using RimWorldLLM.Tests.Mind.Fakes;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class CallRecordTests
    {
        static string Stamp(long t) => "t" + t;

        [Fact]
        public void CountsShowsFromTwoAndClears()
        {
            var r = new CallRecords();
            var a = r.Bump("designate harvest", "refused", "no ripe wild plants", 10);
            Assert.Equal("", CallRecords.Again(a, Stamp));
            Assert.Equal("", r.Render(Stamp));
            a = r.Bump("designate harvest", "refused", "no ripe wild plants", 20);
            Assert.Equal("this same call has now been refused 2 times since t10", CallRecords.Again(a, Stamp));
            Assert.Equal(CallRecords.Heading + "\n- designate harvest: refused 2 times, first t10, last t20: no ripe wild plants\n", r.Render(Stamp));
            r.Clear("designate harvest");
            Assert.Equal(0, r.Count);
        }

        [Fact]
        public void NoChangeIsItsOwnKindAndAges()
        {
            var r = new CallRecords();
            r.Bump("set_work Caro", "refused", "x", 0);
            var b = r.Bump("set_work Caro", "no change", "no change: Caro already has Hunting 1", 5);
            Assert.Equal(1, b.Count);                                   // a change of kind starts again
            b = r.Bump("set_work Caro", "no change", "no change: Caro already has Hunting 1", 6);
            Assert.Contains("changed nothing 2 times", CallRecords.Again(b, Stamp));
            r.Age(6 + 3 * 100 + 1, 100);
            Assert.Equal(0, r.Count);
        }

        [Fact]
        public void MostRepeatedFirstAtMostSix()
        {
            var r = new CallRecords();
            for (int k = 0; k < 8; k++) for (int n = 0; n <= k + 1; n++) r.Bump("call " + k, "refused", "r", n);
            var lines = r.Render(Stamp).Split('\n').Where(l => l.StartsWith("- ")).ToList();
            Assert.Equal(CallRecords.MaxShown, lines.Count);
            Assert.StartsWith("- call 7:", lines[0]);
        }
    }

    public class ArgTextTests
    {
        static readonly Dictionary<string, int> P = new Dictionary<string, int> { ["Caro"] = 301, ["McKinney"] = 302 };

        [Theory]
        [InlineData("pawn:Caro", "Caro")]
        [InlineData("'Caro'.", "Caro")]
        [InlineData("colonist: caro", "Caro")]
        [InlineData("301", "Caro")]
        [InlineData("#302", "McKinney")]
        [InlineData("Zed", "Zed")]
        public void NamesWhatWasMeant(string raw, string want) => Assert.Equal(want, ArgText.Name(raw, P));

        [Theory]
        [InlineData(":", "")]
        [InlineData("\"\"", "")]
        [InlineData("item:steel", "steel")]
        [InlineData("room: the kitchen", "the kitchen")]
        public void LooseStripsKindsAndPunctuation(string raw, string want) => Assert.Equal(want, ArgText.Loose(raw));
    }

    public class RefusalTextTests
    {
        [Fact]
        public void HarvestSaysFieldsNeedNoOrder()
        {
            string s = NarratorWork.HarvestRefusal("rice 0 cells ripe, 61 more in about 34 h", "nobody");
            Assert.Equal("no ripe wild plants within 30 cells of the base. This order is for wild plants only; fields are harvested by colonists with Growing on, with no order. "
                + "Fields now: rice 0 cells ripe, 61 more in about 34 h. Colonists who can grow: nobody.", s);
            Assert.Contains("There are no fields.", NarratorWork.HarvestRefusal("", "Ana (Growing 1)"));
        }

        [Fact]
        public void HaulNamesStockpilesAndHaulers()
        {
            string who = NarratorWork.WhoCanText(new[] { new KeyValuePair<string, int>("McKinney", 4), new KeyValuePair<string, int>("Ana", 0) }, "Hauling");
            Assert.Equal("McKinney (Hauling 4), Ana (Hauling off)", who);
            Assert.EndsWith("Now: stockpile zones 0; colonists who can haul: McKinney (Hauling 4), Ana (Hauling off).", NarratorWork.HaulRefusal(0, who));
            Assert.Equal("nobody", NarratorWork.WhoCanText(null, "Hauling"));
        }

        [Fact]
        public void MineCountsWhatIsMarked()
        {
            Assert.Equal("nothing to mine matching 'steel' that is visible and not already marked. 40 cells are already marked to mine; colonists who can mine: Yatsu (Mining 4).",
                NarratorWork.MineRefusal("steel", 40, "Yatsu (Mining 4)"));
        }

        [Fact]
        public void SameIsOkUnchangedAndSaysNoChange()
        {
            var r = HandResult.Same("Caro already has Hunting 1");
            Assert.True(r.Ok && r.Unchanged);
            Assert.Equal("no change: Caro already has Hunting 1", r.Note);
        }
    }

    public class OrderLedgerTests
    {
        static OrderCell C(string def, string state, int h, int x = 0) => new OrderCell { Def = def, Label = def.ToLowerInvariant(), State = state, Hours = h, X = x, Z = 0 };

        [Fact]
        public void GroupsByKindMostPlacedFirst()
        {
            var cells = new[] { C("Bed", "built", 80), C("Bed", "built", 40), C("Bed", "blueprint", 14, 5), C("Stove", "built", 30), C("Bed", "gone", 2) };
            var g = BuildView.GroupOrders(cells);
            Assert.Equal("bed", g[0].What);
            Assert.True(g[0].Placed == 4 && g[0].Built == 2 && g[0].Blueprint == 1 && g[0].Gone == 1 && g[0].FirstHours == 80);
            var open = BuildView.OpenOrders(cells);
            Assert.Single(open); Assert.Equal(5, open[0].X);
        }

        [Fact]
        public void RenderedWithCountsAndCauses()
        {
            var b = JObject.Parse(@"{""order_groups"": {""groups"": [
                {""what"": ""bed"", ""placed"": 6, ""blueprint"": 0, ""building"": 0, ""built"": 6, ""gone"": 0, ""first_hours"": 80, ""colony_total"": 11, ""colony_free"": 8},
                {""what"": ""research bench"", ""placed"": 1, ""blueprint"": 1, ""building"": 0, ""built"": 0, ""gone"": 0, ""first_hours"": 14}],
              ""open"": [{""what"": ""research bench"", ""state"": ""blueprint"", ""hours"": 14, ""x"": 150, ""z"": 160, ""cause"": ""needs 75 steel""}]},
              ""orders"": [{""what"": ""placed a bed blueprint"", ""state"": ""built"", ""hours"": 2}, {""what"": ""zoned a stockpile"", ""state"": ""done"", ""hours"": 1}]}");
            string s = StewardDigest.OrderGroupsLine(b);
            Assert.StartsWith("YOUR ORDERS SO FAR: bed: 6 placed, first 3 days ago, all built (the colony has 11, 8 free). research bench: 1 placed, first 14 h ago, 1 still a blueprint.", s);
            Assert.Contains("Not finished: research bench blueprint at (150,160), placed 14 h ago: waiting: needs 75 steel.", s);
            string other = StewardDigest.OrdersLine(b);
            Assert.Contains("YOUR OTHER RECENT ORDERS", other);
            Assert.Contains("zoned a stockpile", other);
            Assert.DoesNotContain("bed blueprint", other);
        }

        [Fact]
        public void LowBudgetOnlyUnderAFifth()
        {
            var left = JObject.Parse(@"{""blueprints"": 6, ""cells"": 150, ""designations"": 150, ""bills"": 4, ""max"": {""blueprints"": 50, ""cells"": 200, ""designations"": 150, ""bills"": 4}}");
            Assert.Equal("blueprints 6 of 50 left this game hour", StewardSession.LowBudget(left));
            Assert.Equal("", StewardSession.LowBudget(JObject.Parse(@"{""blueprints"": 50, ""max"": {""blueprints"": 50}}")));
        }
    }

    [Collection("AdultState")]
    public class StewardRecordWorldTests
    {
        static string Call(string tool, object args) => WRig.Call(tool, args);

        [Fact]
        public async Task NoChangeIsNeitherActNorRefusal()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] {
                Call("set_work", new { pawn = "Ana", work = "Cooking", priority = 1 }), WRig.Final("Ana already cooks first.") });
            w.Fb.ActSame["work"] = "no change: Ana already has Cooking 1";
            await WRig.Cycle(w);
            Assert.True(WRig.Json(fake.Calls[1]).Contains("unchanged"), WRig.Json(fake.Calls[1]).Substring(Math.Max(0, WRig.Json(fake.Calls[1]).Length - 1500)));
            Assert.True(st.Stats.Refused == 0 && st.Stats.Acts == 0);
            Assert.False(st.FollowUp);
            Assert.Contains("no change set_work", (string)((JArray)w.Fb.GoalsBoard["log"]).Last["text"]);
        }

        [Fact]
        public async Task ARepeatedRefusalIsCountedAndShown()
        {
            WRig.NoEnv();
            using var world = new World();
            var call = Call("set_time", new { pause = "yes", speed = "leave", emergency = "no" });
            var (w, st, fake) = await WRig.Boot(world, new object[] { call, WRig.Done, call, WRig.Done, WRig.Done });
            w.Fb.ActRefuse["time"] = "pausing needs an emergency";
            await WRig.Cycle(w);
            Assert.True(st.FollowUp, "refused " + st.Stats.Refused + " acts " + st.Stats.Acts + " calls " + fake.Calls.Count + " log " + w.Fb.GoalsBoard["log"]?.ToString(Newtonsoft.Json.Formatting.None));   // a first refusal gets one early look
            w.Fb.Tick += 2500 * 7;
            WRig.Chat(w, "try the pause again");
            await WRig.Cycle(w);
            string second = WRig.Json(fake.Calls[3]);
            Assert.Contains("this same call has now been refused 2 times", second);
            Assert.False(st.FollowUp);                                   // a repeated one does not
            w.Fb.Tick += 2500 * 7;
            WRig.Chat(w, "how is it going?");
            await WRig.Cycle(w);
            Assert.Contains(CallRecords.Heading, WRig.User(fake.Calls[4]));
            Assert.Contains("set_time yes leave no: refused 2 times", WRig.User(fake.Calls[4]));
        }
    }
}
