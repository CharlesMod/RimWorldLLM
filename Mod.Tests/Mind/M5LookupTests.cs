// Milestone 5 (knowledge on request): the lookup read tool, its mechanics cards, the nearest names, and the route.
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
    public class StewardCardsTests
    {
        [Fact]
        public void TheCardsLoadWithNamesAndText()
        {
            var all = StewardCards.All;
            Assert.True(all.Count >= 15, "cards: " + all.Count);
            Assert.All(all, c => Assert.True(c.Text.Length > 40 && c.Text.Length <= LookupText.TextMax, c.Name));
            Assert.Equal(all.Count, all.Select(c => c.Name).Distinct().Count());
            var keys = all.SelectMany(c => c.Keys).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count());               // an alias belongs to one card
        }

        [Theory]
        [InlineData("stockpile", "A stockpile is a zone")]
        [InlineData("Stockpiles", "A stockpile is a zone")]
        [InlineData("shelves", "A stockpile is a zone")]
        [InlineData("forbidden items", "A forbidden item")]
        [InlineData("home area", "The home area")]
        public void ExactNamesAndAliases(string topic, string start) => Assert.StartsWith(start, StewardCards.Exact(topic));

        [Fact]
        public void ACardInsideALongerTopicAndNearestNames()
        {
            Assert.Null(StewardCards.Exact("how do stockpiles work"));
            Assert.StartsWith("A stockpile is a zone", StewardCards.Contained("how do stockpiles work?"));
            Assert.Null(StewardCards.Contained("campfire"));              // whole words only
            Assert.Equal("stockpile", StewardCards.Nearest("stokpile", 3)[0]);
        }

        [Fact]
        public void NearestPrefersExactThenContainingThenSpelling()
        {
            var names = new[] { "simple research bench", "hi-tech research bench", "stove", "electric stove", "fueled stove" };
            Assert.Equal(new[] { "stove", "fueled stove", "electric stove" }, LookupText.Nearest("stove", names, 3));
            Assert.Equal("simple research bench", LookupText.Nearest("research bench", names, 1)[0]);
            Assert.Equal("stove", LookupText.Nearest("stoev", names, 1)[0]);
            Assert.Equal("Cook simple meal: it works.", LookupText.FirstSentence("Cook simple meal: it works. And more.\nLine"));
        }
    }

    public class LookupRouteTests
    {
        sealed class Hands : ILookupHands
        {
            public JObject Lookup(string topic) => topic == "stove" ? new JObject { ["text"] = "Stove (building): cost 80 steel." } : new JObject { ["refused"] = "no topic" };
        }

        [Fact]
        public void TheKitBuildsTheLookupRequest()
        {
            var k = new InspectKit(JObject.Parse(@"{""pawns"": [{""id"": 1, ""name"": ""Ana""}]}"));
            Assert.Contains(k.Tools, t => t.Name == "lookup");
            var (path, q) = k.Request("lookup", JObject.Parse(@"{""topic"": ""item: stove.""}"));
            Assert.Equal("/lookup", path);
            Assert.Equal("stove", q.Single().Value);
            Assert.Throws<RimWorldLLM.Mind.Py.PyValueError>(() => k.Request("lookup", JObject.Parse(@"{""topic"": "" ""}")));
            Assert.Contains("lookup", InspectKit.Names);
        }

        [Theory]
        [InlineData("home")] [InlineData("Home.")] [InlineData("the base")] [InlineData("colony")]
        public void FindNearHomeIsTheDefault(string near)
        {
            var k = new InspectKit(JObject.Parse(@"{""pawns"": [{""id"": 1, ""name"": ""Ana""}]}"));
            var (_, q) = k.Request("find", new JObject { ["what"] = "idle", ["near"] = near });
            Assert.DoesNotContain(q, kv => kv.Key == "near");
            var (_, q2) = k.Request("find", new JObject { ["what"] = "idle", ["near"] = "Ana" });
            Assert.Contains(q2, kv => kv.Key == "near" && kv.Value == "Ana");
        }
    }

    [Collection("AdultState")]
    public class M5WorldTests
    {
        static string Call(string tool, object args) => WRig.Call(tool, args);

        [Fact]
        public async Task ACardIsAnsweredWithoutAskingTheGame()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { Call("lookup", new { topic = "stockpiles" }), WRig.Done });
            await WRig.Cycle(w);
            Assert.Contains("A stockpile is a zone", WRig.Json(fake.Calls[1]));
            Assert.DoesNotContain(w.Fb.InspectAsks, a => a.Key == "/lookup");
        }

        [Fact]
        public async Task TheGameAnswersNamesAndAnUnknownGetsTheNearest()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] {
                Call("lookup", new { topic = "stove" }), Call("lookup", new { topic = "warp drive" }), WRig.Done });
            w.Fb.InspectTexts["/lookup|stove"] = "Stove (building): cost 80 steel; needs Construction 4.";
            await WRig.Cycle(w);
            Assert.Contains("cost 80 steel", WRig.Json(fake.Calls[1]));
            string second = WRig.Json(fake.Calls[2]);
            Assert.Contains("nearest: simple research bench, stove", second);
            Assert.Contains("Topics: ", second);
            Assert.Equal(2, w.Fb.InspectAsks.Count(a => a.Key == "/lookup"));
        }

        [Fact]
        public async Task LookupCountsWithTheOtherReads()
        {
            WRig.NoEnv();
            using var world = new World();
            var look = Call("lookup", new { topic = "fire" });
            var (w, st, fake) = await WRig.Boot(world, new object[] {
                Call("survey", new { what = "stock" }), Call("lookup", new { topic = "mood" }), Call("lookup", new { topic = "roof" }),
                Call("lookup", new { topic = "taming" }), look, WRig.Done });
            await WRig.Cycle(w);
            Assert.Contains(InspectKit.NoMore, WRig.Json(fake.Calls[5]));
        }
    }
}
