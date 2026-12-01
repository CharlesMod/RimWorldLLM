using System;
using System.Collections.Generic;

namespace RimWorldLLM
{
    /// <summary>Verse-free half of the launch-time load: reading the command line and choosing the save.
    /// <c>-rimworldllm-load newest</c> or <c>-rimworldllm-load NAME</c> (also <c>-rimworldllm-load=NAME</c>),
    /// and <c>-rimworldllm-unpause</c>.</summary>
    public static class LaunchLoad
    {
        public const string LoadFlag = "-rimworldllm-load";
        public const string UnpauseFlag = "-rimworldllm-unpause";
        public const string Newest = "newest";

        /// <summary>What the command line asks for. Load is null when the flag is absent or has no value.</summary>
        public struct Request
        {
            public string Load;
            public bool Unpause;
        }

        public static Request Parse(IList<string> args)
        {
            var r = new Request();
            if (args == null) return r;
            for (int i = 0; i < args.Count; i++)
            {
                string a = args[i];
                if (string.IsNullOrEmpty(a)) continue;
                if (a.Equals(UnpauseFlag, StringComparison.OrdinalIgnoreCase)) { r.Unpause = true; continue; }
                if (a.StartsWith(LoadFlag + "=", StringComparison.OrdinalIgnoreCase))
                {
                    string v = a.Substring(LoadFlag.Length + 1).Trim().Trim('"');
                    if (v.Length > 0) r.Load = v;
                    continue;
                }
                if (a.Equals(LoadFlag, StringComparison.OrdinalIgnoreCase) && i + 1 < args.Count
                    && !string.IsNullOrWhiteSpace(args[i + 1]) && !args[i + 1].StartsWith("-"))
                {
                    r.Load = args[i + 1].Trim().Trim('"');
                    i++;
                }
            }
            return r;
        }

        /// <summary>The save to load (its name without ".rws"), or null when none fits. "newest" is the latest
        /// modification time; any other name matches a save's name exactly, then ignoring case, with or without ".rws".</summary>
        public static string Pick(string want, IEnumerable<KeyValuePair<string, DateTime>> saves)
        {
            if (string.IsNullOrWhiteSpace(want) || saves == null) return null;
            want = want.Trim();
            if (want.EndsWith(".rws", StringComparison.OrdinalIgnoreCase)) want = want.Substring(0, want.Length - 4);
            bool newest = want.Equals(Newest, StringComparison.OrdinalIgnoreCase);
            string best = null, caseless = null;
            DateTime bestAt = DateTime.MinValue;
            foreach (var s in saves)
            {
                string name = s.Key;
                if (string.IsNullOrEmpty(name)) continue;
                if (name.EndsWith(".rws", StringComparison.OrdinalIgnoreCase)) name = name.Substring(0, name.Length - 4);
                if (newest)
                {
                    if (best == null || s.Value > bestAt) { best = name; bestAt = s.Value; }
                    continue;
                }
                if (name == want) return name;
                if (caseless == null && name.Equals(want, StringComparison.OrdinalIgnoreCase)) caseless = name;
            }
            return newest ? best : caseless;
        }
    }
}
