using System;
using System.Diagnostics;
using System.Threading;

namespace RimWorldLLM.Bridge
{
    /// <summary>
    /// Which outside roles hold GET /events (?role=steward, the default, ?role=narrator or ?role=colonist). A role is attached while a request with it is
    /// held and for Const.OutsideGapS after the last one ended (the silence watchdog between two long polls). Verse-free.
    /// </summary>
    public sealed class OutsideRoles
    {
        public const string Steward = "steward", Narrator = "narrator", Colonist = "colonist";

        /// <summary>The server's bookkeeping, for the mind's gates (Mind code cannot see the server). Null until a server exists.</summary>
        public static volatile OutsideRoles Shared;

        /// <summary>True while an outside narrator is attached: the built-in narrator voice stands down.</summary>
        public static bool NarratorHeld { get { var r = Shared; return r != null && r.IsAttached(Narrator); } }

        /// <summary>True while an outside colonist role is attached: the built-in colonist minds (actors, talk, idle work) stand down.</summary>
        public static bool ColonistsHeld { get { var r = Shared; return r != null && r.IsAttached(Colonist); } }

        /// <summary>The role named by a role query value; null (unknown) for anything but the three roles. Absent or blank is the steward.</summary>
        public static string Parse(string role)
        {
            if (string.IsNullOrWhiteSpace(role)) return Steward;
            string r = role.Trim().ToLowerInvariant();
            return r == Steward || r == Narrator || r == Colonist ? r : null;
        }

        sealed class Slot { public int Held; public long LastEnd = -1; }
        readonly Slot _steward = new Slot(), _narrator = new Slot(), _colonist = new Slot();
        readonly Func<long> _now;

        public OutsideRoles() : this(Stopwatch.GetTimestamp) { }
        public OutsideRoles(Func<long> now) { _now = now; }

        Slot Of(string role) { return role == Narrator ? _narrator : role == Colonist ? _colonist : _steward; }

        /// <summary>A held /events began for this role.</summary>
        public void Begin(string role) { Interlocked.Increment(ref Of(role).Held); }

        /// <summary>That held /events ended.</summary>
        public void End(string role)
        {
            var s = Of(role);
            Interlocked.Exchange(ref s.LastEnd, _now());
            Interlocked.Decrement(ref s.Held);
        }

        /// <summary>Seconds since the role last held /events (0 while held); +infinity when it never did.</summary>
        public double QuietS(string role)
        {
            var s = Of(role);
            if (Volatile.Read(ref s.Held) > 0) return 0;
            long t = Interlocked.Read(ref s.LastEnd);
            return t < 0 ? double.PositiveInfinity : (_now() - t) / (double)Stopwatch.Frequency;
        }

        public bool IsAttached(string role) { return QuietS(role) < Const.OutsideGapS; }
    }
}
