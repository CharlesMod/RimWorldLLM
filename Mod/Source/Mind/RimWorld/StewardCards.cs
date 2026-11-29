// The mechanics cards behind the lookup tool (Resources/steward_cards.md): short statements of how the game works, found by name or
// alias. Exact names first; the game's own definitions next (GET /lookup); then a card named inside the topic; else the nearest names.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using RimWorldLLM.Bridge;

namespace RimWorldLLM.Mind.RimWorld
{
    public static class StewardCards
    {
        public const string ResourceName = "RimWorldLLM.Mind.steward_cards.md";

        public sealed class Card
        {
            public string Name; public List<string> Keys; public string Text;
        }

        private static List<Card> _cards;

        public static IReadOnlyList<Card> All => _cards ?? (_cards = Parse(Load()));

        /// <summary>The card names, in file order.</summary>
        public static IEnumerable<string> Topics => All.Select(c => c.Name);

        private static string Load()
        {
            using (var s = typeof(StewardCards).Assembly.GetManifestResourceStream(ResourceName))
            {
                if (s == null) return "";
                using (var r = new StreamReader(s)) return r.ReadToEnd();
            }
        }

        public static List<Card> Parse(string md)
        {
            var o = new List<Card>();
            Card cur = null;
            var body = new List<string>();
            void Close() { if (cur != null) { cur.Text = string.Join(" ", body).Trim(); if (cur.Text.Length > 0) o.Add(cur); } body.Clear(); }
            foreach (var raw in (md ?? "").Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.StartsWith("## ", StringComparison.Ordinal))
                {
                    Close();
                    var parts = line.Substring(3).Split('|');
                    string name = parts[0].Trim().ToLowerInvariant();
                    var keys = new List<string> { name };
                    if (parts.Length > 1) keys.AddRange(parts[1].Split(',').Select(k => k.Trim().ToLowerInvariant()).Where(k => k.Length > 0));
                    cur = new Card { Name = name, Keys = keys.Distinct().ToList() };
                }
                else if (line.StartsWith("#", StringComparison.Ordinal) && cur == null) continue;
                else if (cur != null && line.Length > 0) body.Add(line);
            }
            Close();
            return o;
        }

        private static string Norm(string s) => string.Join(" ", (s ?? "").ToLowerInvariant().Split(new[] { ' ', '\t', '?', '!', '.', ',', ';', ':', '"', '\'' }, StringSplitOptions.RemoveEmptyEntries));

        /// <summary>The card whose name or alias is the topic (a trailing s ignored); null if none.</summary>
        public static string Exact(string topic, IReadOnlyList<Card> cards = null)
        {
            string q = Norm(topic);
            if (q.Length == 0) return null;
            foreach (var c in cards ?? All)
                foreach (var k in c.Keys)
                    if (k == q || k + "s" == q || (q.EndsWith("s", StringComparison.Ordinal) && k == q.Substring(0, q.Length - 1))) return c.Text;
            return null;
        }

        /// <summary>The card whose longest name or alias appears as whole words inside the topic ("how do stockpiles work"); null if none.</summary>
        public static string Contained(string topic, IReadOnlyList<Card> cards = null)
        {
            string q = " " + Norm(topic) + " ";
            Card best = null; int bestLen = 0;
            foreach (var c in cards ?? All)
                foreach (var k in c.Keys)
                    if ((q.Contains(" " + k + " ") || q.Contains(" " + k + "s ")) && k.Length > bestLen) { best = c; bestLen = k.Length; }
            return best?.Text;
        }

        /// <summary>The n card names nearest the topic.</summary>
        public static List<string> Nearest(string topic, int n = 5) => LookupText.Nearest(Norm(topic), Topics, n);
    }
}
