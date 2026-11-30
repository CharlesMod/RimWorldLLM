// The steward's looks as deltas: turns stay in the replay as sent until the cut, and a look sends only what changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Harness;
using RimWorldLLM.Mind;
using RimWorldLLM.Mind.Fakes;
using RimWorldLLM.Mind.Py;
using RimWorldLLM.Mind.RimWorld;
using RimWorldLLM.Mind.ToolLoop;
using RimWorldLLM.Tests.Mind.Fakes;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public class StewardDeltaNowTests
    {
        sealed class Capture : IBackend
        {
            public readonly List<List<JObject>> Requests = new List<List<JObject>>();
            public Task<Reply> ChatAsync(IReadOnlyList<JObject> messages, string grammar = null, JArray tools = null, string toolChoice = null,
                                         int maxTokens = 160, double temperature = 0.2, double timeout = 30.0, int? slot = null)
            {
                if (slot != null) Requests.Add(messages.Select(m => (JObject)m.DeepClone()).ToList());
                return Task.FromResult(new Reply { Text = "Nothing to do now.", Finish = "stop" });
            }
        }

        static string Text(JObject m) => m["content"]?.ToString() ?? "";
        static string LastUser(List<JObject> req) => Text(req[req.Count - 1]);

        static async Task<List<List<JObject>>> RunAsync(int cycles, Action<MindConfig> tune, Action<FakeBridge> board = null)
        {
            string dir = Path.Combine(Path.GetTempPath(), "rwl-delta-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var cfg = new MindConfig { DataDir = dir, BridgeUrl = "http://fake", BridgeToken = "tok", Wants = false, Steward = true, StewardMinGapRealS = 0.0, StewardCombatGapRealS = 0.0, TurnGapTicks = 0, TurnGapFloorRealS = 0.0, StewardDeltaNow = true };   // delta looks are opt-in
                tune?.Invoke(cfg);
                var digest = (JObject)BridgeJson.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "turncost", "digest-day2.json")));
                var fb = new FakeBridge("tok") { Digest = digest };
                board?.Invoke(fb);
                var adapter = new RimWorldAdapter();
                var bridge = new BridgeClient(fb, RimWorldAdapter.WireNames, "tok");
                var cap = new Capture();
                var d = new Director(cfg, bridge, new FakeLlm(), adapter, null, () => fb.Tick / 60.0, new PyRandom(1));
                try
                {
                    await d.StartAsync();
                    d.ToolBackend = cap; d.ToolMode = "native";
                    fb.Playing = false;
                    await d.Steward.StepAsync();
                    fb.Playing = true;
                    for (int c = 0; c < cycles; c++)
                    {
                        fb.Digest = Turncost.DigestFor(new List<JObject> { digest }, c);
                        fb.Tick += (int)Math.Round(0.25 * adapter.UnitsPerDay);
                        for (int i = 0; i < 4; i++) { await d.StepAsync(); await d.DrainAsync(); }
                    }
                }
                finally { d.Dispose(); }
                return cap.Requests;
            }
            finally { try { Directory.Delete(dir, true); } catch (Exception) { } }
        }

        [Fact]
        public async Task SecondLookExtendsTheFirstByteForByteAndSendsOnlyTheChange()
        {
            var r = await RunAsync(2, null);
            Assert.True(r.Count >= 2, "requests: " + r.Count);
            var a = r[0]; var b = r[1];
            Assert.True(b.Count > a.Count);
            for (int i = 0; i < a.Count; i++) Assert.Equal(a[i].ToString(), b[i].ToString());   // the same epoch: the first prompt is the start of the second
            string now1 = LastUser(a), now2 = LastUser(b);
            Assert.Contains("Unchanged since your last look:", now2);
            string line = now2.Split('\n').First(x => x.StartsWith("Unchanged since your last look:"));
            string key = line.Substring(line.IndexOf(':') + 1).Split(',')[0].Trim().TrimEnd('.');
            string unchanged = StewardNow.Sections(now1).First(s => s.Key == key).Value;
            Assert.DoesNotContain(unchanged, now2);                                              // an unchanged section is not sent again
            Assert.True(now2.Length < now1.Length);
            Assert.Contains("=== NOW:", now2);
        }

        [Fact]
        public async Task AfterTheCutTheLookIsWhole()
        {
            var r = await RunAsync(5, c => c.StewardHistoryTurns = 3);
            Assert.True(r.Count >= 5, "requests: " + r.Count);
            Assert.Contains("Unchanged since your last look:", LastUser(r[2]));
            Assert.DoesNotContain("Unchanged since your last look:", LastUser(r[3]));            // the fourth look follows the cut
            Assert.Contains("=== THE STATE OF THE GAME ===", LastUser(r[3]));
        }

        [Fact]
        public async Task SwitchedOffEveryLookIsWhole()
        {
            var r = await RunAsync(3, c => c.StewardDeltaNow = false);
            Assert.True(r.Count >= 3);
            foreach (var q in r) Assert.DoesNotContain("Unchanged since your last look:", LastUser(q));
            Assert.Contains("AN EARLIER TURN OF YOURS", string.Join("\n", r[2].Select(Text)));
        }

        [Fact]
        public async Task NoOpIdUuidInTheChronicleOrTheReplay()
        {
            const string id = "cf777963-d5eb-470c-b8ea-77944009d01f";
            var r = await RunAsync(3, null, fb => fb.GoalsBoard["log"] = new JArray(new JObject { ["text"] = "Routine look: did a thing (op_id " + id + ")" }));
            Assert.True(r.Count >= 3);
            foreach (var q in r) Assert.DoesNotContain(id, string.Join("\n", q.Select(Text)));
            Assert.Equal("a  b".Replace("  ", " "), StewardBoard.Scrub("a op_id " + id + " b").Replace("  ", " "));
        }
    }
}
