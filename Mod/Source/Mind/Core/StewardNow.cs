using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace RimWorldLLM.Mind
{
    /// <summary>The steward's "now" message sent as a delta. It remembers the texts last sent to the model in this epoch (between two cuts
    /// of the replayed history) and, when the window already holds a full look, leaves out what has not changed. Render calls only
    /// record what they WOULD send; Commit makes it the new "last sent" once the turn is really in the window.</summary>
    internal sealed class StewardNow
    {
        private Dictionary<string, string> _sec = new Dictionary<string, string>(), _pSec = new Dictionary<string, string>();
        private string _goals, _alerts, _avail, _pGoals, _pAlerts, _pAvail;

        /// <summary>True once a full look of this epoch is in the window.</summary>
        public bool Has { get; private set; }

        /// <summary>A new epoch: the next look is sent whole.</summary>
        public void Reset()
        {
            Has = false;
            _sec = new Dictionary<string, string>(); _pSec = new Dictionary<string, string>();
            _goals = _alerts = _avail = _pGoals = _pAlerts = _pAvail = null;
        }

        /// <summary>The look just rendered is in the window: it is what the next one is compared with.</summary>
        public void Commit()
        {
            _sec = _pSec; _pSec = new Dictionary<string, string>();
            _goals = _pGoals; _alerts = _pAlerts; _avail = _pAvail;
            Has = true;
        }

        private static readonly Regex NoLongerShown = new Regex(@"\s+\(.*$", RegexOptions.Compiled | RegexOptions.Singleline);

        /// <summary>The state text split in its top-level sections: a line that starts with a label and a colon opens one; indented lines
        /// and "- " lines belong to the section above. Keys lose their "(n)" counts and are made unique.</summary>
        public static List<KeyValuePair<string, string>> Sections(string text)
        {
            var keys = new List<string>(); var bodies = new List<StringBuilder>();
            foreach (string line in (text ?? "").Split('\n'))
            {
                string key = null;
                if (line.Length > 0 && line[0] != ' ' && line[0] != '\t' && !line.StartsWith("- ", StringComparison.Ordinal))
                {
                    int c = line.IndexOf(':');
                    if (c > 0 && c <= 90) key = NoLongerShown.Replace(line.Substring(0, c), "").Trim();
                }
                if (key == null && keys.Count > 0) { bodies[bodies.Count - 1].Append('\n').Append(line); continue; }
                if (key == null) key = "(start)";
                string k = key; int n = 1;
                while (keys.Contains(k)) k = key + " #" + (++n);
                keys.Add(k); bodies.Add(new StringBuilder(line));
            }
            return keys.Select((k, i) => new KeyValuePair<string, string>(k, bodies[i].ToString().TrimEnd())).ToList();
        }

        /// <summary>The state text for this look: whole, or only the sections that changed, then one line naming the others.</summary>
        public string Digest(string text, bool delta, ICollection<string> always = null)
        {
            var secs = Sections(text);
            _pSec = new Dictionary<string, string>();
            foreach (var kv in secs) _pSec[kv.Key] = kv.Value;
            if (!delta) return text;
            var sb = new StringBuilder(); var same = new List<string>();
            foreach (var kv in secs)
            {
                if (kv.Key != "DATE" && (always == null || !always.Contains(kv.Key)) && _sec.TryGetValue(kv.Key, out string old) && old == kv.Value) same.Add(kv.Key);
                else sb.Append(kv.Value).Append('\n');
            }
            if (same.Count > 0) sb.Append("Unchanged since your last look: ").Append(string.Join(", ", same)).Append(".\n");
            var gone = _sec.Keys.Where(k => !_pSec.ContainsKey(k)).ToList();
            if (gone.Count > 0) sb.Append("No longer shown (nothing to report): ").Append(string.Join(", ", gone)).Append(".\n");
            return sb.ToString();
        }

        public string Goals(string text, bool delta) { _pGoals = text; return delta && _goals == text ? "Unchanged since your last look.\n" : text; }

        /// <summary>The playbook facts block (empty when there are none).</summary>
        public string Alerts(string block, bool delta)
        {
            _pAlerts = block;
            if (!delta || _alerts == block) return delta && block.Length > 0 ? "=== PLAYBOOK FACTS ===\nUnchanged since your last look.\n" : block;
            return block.Length > 0 ? block : "=== PLAYBOOK FACTS ===\nNone now.\n";
        }

        /// <summary>The "AVAILABLE NOW" lines (empty when none). The grammar still enforces the real list.</summary>
        public string Available(string block, bool delta)
        {
            _pAvail = block;
            if (!delta || _avail == block) return delta && block.Length > 0 ? "AVAILABLE NOW: unchanged since your last look.\n" : block;
            return block.Length > 0 ? block : "AVAILABLE NOW: none.\n";
        }
    }
}
