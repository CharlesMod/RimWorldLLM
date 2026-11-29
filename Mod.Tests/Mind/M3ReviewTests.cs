// Milestone 3 (a review that checks results): the loop line, LAST TURN counts, no review gate on chat, the day review,
// and close-only letters that do not wake the narrator.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind;
using RimWorldLLM.Mind.RimWorld;
using RimWorldLLM.Tests.Mind.Fakes;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class M3UnitTests
    {
        [Theory]
        [InlineData(1, "1st")] [InlineData(2, "2nd")] [InlineData(3, "3rd")] [InlineData(4, "4th")]
        [InlineData(11, "11th")] [InlineData(12, "12th")] [InlineData(13, "13th")] [InlineData(21, "21st")] [InlineData(112, "112th")]
        public void Ordinals(int n, string want) => Assert.Equal(want, Steward.Ordinal(n));

        [Theory]
        [InlineData("{\"roles\":[\"close\"],\"pauses_game\":false}", null)]
        [InlineData("{\"roles\":[\"close\"]}", null)]
        [InlineData("{\"roles\":[\"close\"],\"pauses_game\":true}", "dialog")]
        [InlineData("{\"roles\":[\"accept\",\"close\"],\"pauses_game\":false}", "dialog")]
        [InlineData("{}", "dialog")]
        public void CloseOnlyLettersDoNotWake(string data, string want)
        {
            var e = new JObject { ["type"] = "dialog", ["data"] = JObject.Parse(data), ["severity"] = 0.8 };
            Assert.Equal(want, new StewardKit().Wake(e));
        }

        [Fact]
        public void ReviewFactsAreOrderedHeadlines()
        {
            var f = StewardDigest.ReviewFacts((JObject)StewardTestData.Sample.DeepClone());
            Assert.Equal("colonists", f[0].Key);
            Assert.Contains(f, kv => kv.Key == "food to eat (days)");
            Assert.Contains(f, kv => kv.Key == "stockpile zones");
            Assert.Empty(StewardDigest.ReviewFacts(null));
        }
    }

    [Collection("AdultState")]
    public class M3WorldTests
    {
        static string Call(string tool, object args) => WRig.Call(tool, args);

        [Fact]
        public async Task SameTurnsAreNamedAndCounted()
        {
            WRig.NoEnv();
            using var world = new World();
            var call = Call("set_time", new { pause = "yes", speed = "leave", emergency = "no" });
            var (w, st, fake) = await WRig.Boot(world, new object[] { call, WRig.Done, call, WRig.Done, call, WRig.Done, WRig.Done });
            w.Fb.ActRefuse["time"] = "pausing needs an emergency";
            await WRig.Cycle(w);
            for (int k = 0; k < 3; k++)
            {
                w.Fb.Tick += 2500 * 7;
                WRig.Chat(w, "try again " + k);
                await WRig.Cycle(w);
            }
            var log = ((JArray)w.Fb.GoalsBoard["log"]).Select(x => (string)x["text"]).ToList();
            Assert.Contains(log, l => l.Contains("same calls and results as the turn before (2nd time in a row)"));
            Assert.Contains(log, l => l.Contains("(3rd time in a row)"));
            string user2 = WRig.User(fake.Calls[2]);
            Assert.Contains("LAST TURN: 0 calls changed something, 0 no change, 1 refused", user2);
            Assert.Contains("Your last 3 turns made the same calls and got the same results.", WRig.User(fake.Calls.Last()));
        }

        [Fact]
        public async Task ChatTurnsSkipTheReviewGate()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done,
                Call("set_time", new { pause = "no", speed = "3", emergency = "no" }), WRig.Final("Done.") });
            st.RequireReview = true;
            await WRig.Cycle(w);
            w.Fb.Tick += 2500;
            WRig.Chat(w, "speed it up");
            await WRig.Cycle(w);
            Assert.DoesNotContain("call review first", WRig.Json(fake.Calls[2]));
        }

        [Fact]
        public async Task ADayReviewWakesOnceADayWithItsFacts()
        {
            WRig.NoEnv();
            using var world = new World();
            var (w, st, fake) = await WRig.Boot(world, new object[] { WRig.Done, WRig.Done, WRig.Done });
            await WRig.Cycle(w);                              // the first look
            int day = Math.Max(1, w.D.Day);
            st.LastReviewDay = w.Fb.Tick / day;
            w.Fb.Tick += day; w.Real += 60;
            st.LastGame = (int)w.Fb.Tick;                     // the heartbeat is not due
            await WRig.Cycle(w);
            Assert.Equal(2, fake.Calls.Count);
            string u = WRig.User(fake.Calls[1]);
            Assert.Contains("=== DAY REVIEW: day ", u);
            Assert.Contains("Since yesterday: colonists ", u);
            Assert.Contains("This turn is for judging, not acting", u);
            Assert.Contains("Judge now", u);
            Assert.Equal((int)w.Fb.Tick, st.LastGame);        // a day review does not push the routine look back
            w.Real += 60;
            await WRig.Cycle(w);
            Assert.Equal(2, fake.Calls.Count);                // once a day
        }
    }
}
