// Milestone 1 (facts that are true): food stored and loose, silver a trader can take, work nobody can do, missing items with
// their cause, and playbook rules that state facts rather than give orders.
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Bridge;
using RimWorldLLM.Mind.RimWorld;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class M1FactsTests
    {
        static HashSet<string> Fired(params (string, object)[] kv) => StewardRules.FiredRules(StewardTestData.Facts(kv)).Select(x => x.Id).ToHashSet();

        [Fact]
        public void FoodEmergencyReadsWhatCanBeEaten()
        {
            // stress4: nothing stored, 37 survival meals lying loose. Not a famine.
            var f = Fired(("food_days", 5.1), ("food_days_stored", 0.0), ("food_days_loose", 5.1), ("stockpiles", 0L));
            Assert.DoesNotContain("food.emergency", f);
            Assert.Contains("food.no_stockpile", f);
            Assert.Contains("food.emergency", Fired(("food_days", 1.0)));
        }

        [Fact]
        public void LooseNoStockpileNeedsAStockpileToWiden()
        {
            Assert.DoesNotContain("build.loose_no_stockpile", Fired(("loose_unstorable", 3L), ("stockpiles", 0L)));
            Assert.Contains("build.loose_no_stockpile", Fired(("loose_unstorable", 3L), ("stockpiles", 2L)));
        }

        [Fact]
        public void TraderWhileShortNeedsATrader()
        {
            Assert.DoesNotContain("food.trader_while_short", Fired(("food_days", 1.0), ("traders_ready", 0L)));
            Assert.Contains("food.trader_while_short", Fired(("food_days", 1.0), ("traders_ready", 1L)));
        }

        [Fact]
        public void NobodyCanFiresOnAZero()
        {
            Assert.Contains("work.nobody_can", Fired(("cooks_capable", 0L), ("builders_capable", 2L), ("growers_capable", 2L), ("haulers_capable", 2L)));
            Assert.DoesNotContain("work.nobody_can", Fired(("cooks_capable", 1L), ("builders_capable", 2L), ("growers_capable", 2L), ("haulers_capable", 2L)));
        }

        static readonly string[] Orders = { "Build ", "Set ", "Make ", "Give ", "Keep ", "Put ", "Pick ", "Enable ", "Research ", "Harvest ",
            "Hunt ", "Roof ", "Replace ", "Place ", "Pull ", "Draft ", "Rescue ", "Ensure ", "Bank ", "Fix ", "Get ", "Do not ", "Close ", "Use " };

        [Fact]
        public void EveryRuleStatesFactsNotOrders()
        {
            foreach (var r in StewardRules.LoadRules())
            {
                Assert.DoesNotContain(Orders, o => r.Action.StartsWith(o));
                Assert.DoesNotContain(": " + "do not", r.Action.ToLowerInvariant());
                Assert.DoesNotContain(" now:", r.Action);
            }
        }

        [Fact]
        public void AlertsHeadingSaysFacts()
        {
            Assert.Equal("=== PLAYBOOK FACTS ===", StewardRules.Heading);
        }

        static JObject Digest(string extra = "")
        {
            return JObject.Parse(@"{""date"": {""season"": ""spring""}, ""food_days"": 0,
                ""food"": {""meals"": 0, ""meals_loose"": 37, ""raw"": 0, ""raw_loose"": 0, ""days_stored"": 0, ""days_loose"": 5.1, ""mouths"": 3},
                ""facts"": {""stockpiles"": 0},
                ""work_types"": [""Cooking"", ""Construction"", ""Hauling"", ""Doctor"", ""Patient""],
                ""pawns"": [
                  {""name"": ""McKinney"", ""role"": ""colonist"", ""cannot_work"": []},
                  {""name"": ""Caro"", ""role"": ""colonist"", ""cannot_work"": [""Cooking"", ""Construction"", ""Hauling""]},
                  {""name"": ""Aubs"", ""role"": ""colonist"", ""cannot_work"": [""Cooking"", ""Construction"", ""Hauling"", ""Doctor"", ""Patient""]}
                ]" + extra + "}");
        }

        [Fact]
        public void FoodLineSaysWhereTheFoodIs()
        {
            string s = StewardDigest.RenderDigest(Digest());
            Assert.Contains("FOOD: about 5.1 days to eat for 3 people. In storage: 0 days. Lying loose outside storage: 5.1 days (37 meals).", s);
            Assert.Contains("Stockpile zones: none.", s);
        }

        [Fact]
        public void WhoCanNamesTheOnlyOnesAndTheNobodies()
        {
            string s = StewardDigest.RenderDigest(Digest());
            Assert.Contains("WHO CAN (work someone cannot do): Cooking: McKinney only. Construction: McKinney only. Hauling: McKinney only. Doctor: McKinney, Caro.", s);
            Assert.DoesNotContain("Patient:", s);
            Assert.Contains("cannot do: Cooking, Construction, Hauling", s);

            var d = Digest();
            ((JArray)d["pawns"]).RemoveAt(0);           // McKinney dies
            string t = StewardDigest.RenderDigest(d);
            Assert.Contains("Cooking: nobody. Construction: nobody. Hauling: nobody.", t);
            Assert.Contains("Work nobody can do does not get done: meals are not cooked, blueprints stay blueprints, nothing is carried to storage.", t);
        }

        [Fact]
        public void OldDigestsKeepTheOldLines()
        {
            var d = JObject.Parse(@"{""food_days"": 4, ""pawns"": [{""name"": ""Ana"", ""incapable"": [""Violent""]}]}");
            string s = StewardDigest.RenderDigest(d);
            Assert.Contains("FOOD: about 4 days of food", s);
            Assert.Contains("cannot Violent", s);
            Assert.DoesNotContain("WHO CAN", s);
        }

        [Fact]
        public void BedsHeadCounts()
        {
            string s = StewardDigest.RenderDigest(Digest(@", ""beds"": [{""id"": 1, ""owner"": ""Caro""}, {""id"": 2}, {""id"": 3}]"));
            Assert.Contains("BEDS: 3 for 3 colonists, 2 free: ", s);
        }

        [Fact]
        public void SilverATraderCanTake()
        {
            string s = StewardDigest.RenderDigest(Digest(@", ""trade"": {""silver"": 0, ""silver_loose_home"": 20, ""silver_outside"": 800}"));
            Assert.Contains("TRADE: silver 20 a trader can take (800 more lies loose outside storage and the home area, out of a trader's reach)", s);
            string old = StewardDigest.RenderDigest(Digest(@", ""trade"": {""silver"": 75}"));
            Assert.Contains("TRADE: silver 75;", old);
        }

        [Fact]
        public void SilverShortNamesLooseSilver()
        {
            Assert.Equal("the trader can take 0 silver from the colony and the deal costs 145. 800 silver lies loose outside storage and the home area; a trader only takes what is in storage or inside the home area",
                TradeRules.SilverShort(0, 145, 800));
            Assert.Equal("the trader can take 10 silver from the colony and the deal costs 145", TradeRules.SilverShort(10, 145, 0));
        }

        [Fact]
        public void SurveyStockCountsLooseFood()
        {
            var f = new StockFacts { Colonists = 3, FoodNutritionStored = 0, FoodNutritionLoose = 24 };
            string s = StockFacts.Format(f);
            Assert.Contains("food 5 days (0 nutrition stored, 24 loose, 3 mouths)", s);
        }
    }
}

namespace RimWorldLLM.Tests
{
    public class BuildViewMissingCauseTests
    {
        static MissingInput Full() { return new MissingInput { Colonists = 3, HasStove = true, HasFoodStockpile = true, HasFreezer = true, CanBuildCooler = true, HasDiningTable = true, HasGrowZone = true, HasResearchBench = true }; }

        [Fact]
        public void ShelterNamesWhoAndWhy()
        {
            var i = Full(); i.ColonistsWithoutRoofedRoom = 1; i.FreeBedsRoofed = 5;
            i.Unhoused.Add(new KeyValuePair<string, int>("Caro", 40086));
            Assert.Equal("a roofed bed for Caro (bed #40086 of Caro is not in a roofed room; 5 free beds are in roofed rooms)", BuildView.Missing(i)[0]);
            var all = Full(); all.ColonistsWithoutRoofedRoom = 3;
            Assert.Equal("shelter (no colonist sleeps in a roofed bedroom; no free bed is in a roofed room)", BuildView.Missing(all)[0]);
        }

        [Fact]
        public void StockpileSaysNoneExists()
        {
            var i = Full(); i.HasFoodStockpile = false;
            Assert.Contains("food stockpile (no stockpile zone exists)", BuildView.Missing(i));
        }
    }
}
