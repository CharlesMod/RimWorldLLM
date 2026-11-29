// Forgiving arguments: the small slips a model makes in names ("pawn:Caro", "'Caro'.", a numeric id) read as what it meant.
// It interprets the model's words; it chooses nothing.
using System;
using System.Collections.Generic;
using System.Linq;

namespace RimWorldLLM.Mind.RimWorld
{
    public static class ArgText
    {
        static readonly string[] Prefixes = { "pawn:", "colonist:", "animal:", "room:", "item:", "kind:", "thing:" };

        /// <summary>Strips a leading kind prefix, quotes and trailing punctuation; a value with no letter or digit is "".</summary>
        public static string Loose(string s)
        {
            if (s == null) return "";
            string t = s.Trim();
            bool again = true;
            while (again)
            {
                again = false;
                string before = t;
                t = t.Trim().TrimEnd('.', ',', ';', ':', '!', '?').Trim('"', '\'', '`', '\u201c', '\u201d', '\u2018', '\u2019').Trim();
                if (t != before) again = true;
                if (t.Length == 0) break;
                foreach (var p in Prefixes)
                    if (t.StartsWith(p, StringComparison.OrdinalIgnoreCase)) { t = t.Substring(p.Length); again = true; break; }
            }
            t = t.TrimEnd('.', ',', ';', ':', '!', '?').Trim();
            return t.Any(char.IsLetterOrDigit) ? t : "";
        }

        /// <summary>The colonist the model meant: a name in any case, or an id (digits, "#301") that is a colonist's; else the loose text.</summary>
        public static string Name(string raw, IEnumerable<KeyValuePair<string, int>> pawns)
        {
            string t = Loose(raw);
            var list = (pawns ?? Enumerable.Empty<KeyValuePair<string, int>>()).ToList();
            foreach (var kv in list) if (string.Equals(kv.Key, t, StringComparison.OrdinalIgnoreCase)) return kv.Key;
            string digits = t.StartsWith("#", StringComparison.Ordinal) ? t.Substring(1) : t;
            if (digits.Length > 0 && digits.All(char.IsDigit) && int.TryParse(digits, out int id))
                foreach (var kv in list) if (kv.Value == id) return kv.Key;
            return t;
        }
    }
}
