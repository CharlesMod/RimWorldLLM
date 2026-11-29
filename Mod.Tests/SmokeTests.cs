// The smoke set: the few checks that catch what breaks the mod in the game (a resource cut off at its cap, a rule that does
// not compile, a prompt that outgrows the context, a missing UI key, game words leaking into the game-agnostic core).
// Behaviour is judged by the game runs, not here.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json.Linq;
using RimWorldLLM.Mind.RimWorld;
using RimWorldLLM.Mind.ToolLoop;
using Xunit;

namespace RimWorldLLM.Tests.Mind
{
    public static class StewardTestData
    {
        public static string Resource(string name)
        {
            var asm = typeof(StewardTestData).Assembly;
            using (var s = asm.GetManifestResourceStream(name))
            using (var r = new StreamReader(s)) return r.ReadToEnd();
        }

        public static readonly JObject Sample = JObject.Parse(Resource("RimWorldLLM.Tests.steward_digest_sample.json"));
    }

    public class SmokeTests
    {
        [Fact]
        public void EveryShippedRuleCompiles()
        {
            var rules = StewardRules.LoadRules();
            Assert.True(rules.Count > 50, rules.Count.ToString());
            Assert.Equal(rules.Count, rules.Select(r => r.Id).Distinct().Count());
        }

        [Fact]
        public void ResourcesLoadAndFitTheirCaps()
        {
            var kit = new StewardKit();
            string strat = kit.DefaultStrategy();
            Assert.Contains("## Order of concern", strat);
            Assert.True(Encoding.UTF8.GetByteCount(strat) <= 12288, "strategy is " + Encoding.UTF8.GetByteCount(strat) + " bytes; the game cuts it at 12288");
            Assert.Contains("only the tools listed", kit.SystemPrompt(false));
            Assert.NotEmpty(StewardResources.Text(StewardResources.StrategyName));
        }

        [Fact]
        public void TheSampleDigestRendersUnderTheCapAndFiresRules()
        {
            var d = (JObject)StewardTestData.Sample.DeepClone();
            string text = StewardDigest.RenderDigest(d);
            Assert.True(text.Length <= StewardDigest.Cap, text.Length.ToString());
            Assert.Contains("PEOPLE", text);
            Assert.Contains("=== PLAYBOOK FACTS ===", new StewardKit().PlaybookAlerts(d));
        }

        [Fact]
        public void TheToolListFitsItsBudget()
        {
            var d = (JObject)StewardTestData.Sample.DeepClone();
            d["build"] = JObject.Parse(@"{""home"": {""x"": 120, ""z"": 98},
                ""rooms"": [{""id"": 12, ""role"": ""bedroom"", ""label"": ""Bedroom""}, {""id"": 14, ""role"": ""kitchen"", ""label"": ""Kitchen""}],
                ""missing"": [""stove""], ""benches"": [{""id"": 4410, ""label"": ""fueled stove"", ""recipes"": [""simple meal""], ""bills"": []}],
                ""zones"": [], ""can_build"": [""wall"", ""door"", ""bed"", ""stove"", ""cooler""],
                ""plants"": [""potatoes"", ""rice""], ""ores"": [{""ore"": ""steel"", ""cells"": 34, ""dist"": 18}]}");
            var s = new StewardKit().Session(d, null, false);
            Assert.True(s.Tools.Any(t => t.Name == "build"), string.Join(",", s.Tools.Select(t => t.Name)));
            Assert.True(s.Tools.Any(t => t.Name == "inspect"), string.Join(",", s.Tools.Select(t => t.Name)));
            int n = Prompt.RenderTools(s.Tools).Length;
            Assert.True(n < 10400, n.ToString());
        }

        // ---- the game-agnostic core stays game-agnostic
        static string MindDir()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Mod", "Source", "Mind"))) d = d.Parent;
            Assert.NotNull(d);
            return Path.Combine(d.FullName, "Mod", "Source", "Mind");
        }
        static readonly string[] CoreDirs = { "Core", "Llm", "ToolLoop", "BridgeClient" };
        static IEnumerable<string> CoreFiles() { return CoreDirs.SelectMany(d => Directory.GetFiles(Path.Combine(MindDir(), d), "*.cs", SearchOption.AllDirectories)); }
        static readonly Regex TERMS = new Regex(@"\b(rimworld|colony|colonist|colonists|pawn|pawns|tick|ticks|raid|raids|raider|raiders|" +
            @"injury|injuries|prisoner|prisoners|hediff|ideology|biotech|royalty|anomaly|xenotype|gene|genes|dlc)\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        [Fact]
        public void CoreImportsNothingFromTheGameAndHasNoGameTerms()
        {
            var files = CoreFiles().ToList(); Assert.NotEmpty(files);
            var bad = files.Where(f => Regex.IsMatch(File.ReadAllText(f), @"RimWorldLLM\.Mind\.RimWorld")).Select(Path.GetFileName).ToList();
            Assert.True(bad.Count == 0, "game namespace referenced from core: " + string.Join(", ", bad));
            var terms = new List<string>();
            foreach (var f in files)
            {
                var lines = File.ReadAllLines(f);
                for (int n = 0; n < lines.Length; n++) if (TERMS.IsMatch(lines[n])) terms.Add(Path.GetFileName(f) + ":" + (n + 1) + ": " + lines[n].Trim());
            }
            Assert.True(terms.Count == 0, "game terms in core:\n" + string.Join("\n", terms));
        }
    }
}
