using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace RimWorldLLM.Bridge
{
    /// <summary>lookup(topic): the text helpers and the nearest-name match, pure (the game side reads the definitions in
    /// RimWorld/VivariumLookup.cs). Names are matched by spelling only: no language knowledge.</summary>
    public static class LookupText
    {
        public const int TextMax = 650;

        public static string Cap(string s) => string.IsNullOrEmpty(s) ? "" : char.ToUpperInvariant(s[0]) + s.Substring(1);

        /// <summary>The first sentence of a description, one line, at most max characters.</summary>
        public static string FirstSentence(string s, int max = 180)
        {
            s = string.Join(" ", (s ?? "").Split(new[] { '\n', '\r', '\t', ' ' }, StringSplitOptions.RemoveEmptyEntries));
            int i = s.IndexOf(". ", StringComparison.Ordinal);
            if (i > 0) s = s.Substring(0, i + 1);
            return s.Length <= max ? s : s.Substring(0, max - 3).TrimEnd() + "...";
        }

        public static string Num(double v) => v.ToString(Math.Abs(v - Math.Round(v)) < 0.05 ? "0" : "0.#", CultureInfo.InvariantCulture);

        public static string Clip(string s) => s == null ? "" : s.Length <= TextMax ? s : s.Substring(0, TextMax - 3).TrimEnd() + "...";

        public static int Distance(string a, string b)
        {
            a = a ?? ""; b = b ?? "";
            var d = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) d[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                int prev = d[0]; d[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int tmp = d[j];
                    d[j] = Math.Min(Math.Min(d[j] + 1, d[j - 1] + 1), prev + (a[i - 1] == b[j - 1] ? 0 : 1));
                    prev = tmp;
                }
            }
            return d[b.Length];
        }

        static double Score(string q, string x)
        {
            if (x == q) return -1;
            double len = Math.Max(1, Math.Max(x.Length, q.Length));
            if (q.Length > 0 && (x.Contains(q) || q.Contains(x))) return Math.Abs(x.Length - q.Length) / len * 0.5;
            return Distance(q, x) / len + 0.5;
        }

        /// <summary>The n names nearest q: exact, then containing or contained, then by edit distance; ties shortest first.</summary>
        public static List<string> Nearest(string q, IEnumerable<string> names, int n)
        {
            q = (q ?? "").Trim().ToLowerInvariant();
            return (names ?? Enumerable.Empty<string>()).Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(x => (x, s: Score(q, x.ToLowerInvariant())))
                .OrderBy(t => t.s).ThenBy(t => t.x.Length).ThenBy(t => t.x, StringComparer.Ordinal)
                .Take(n).Select(t => t.x).ToList();
        }
    }
}
