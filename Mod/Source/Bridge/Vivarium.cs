using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

// Vivarium phase 1 contract (docs/VIVARIUM.md). Verse-free: the routes, argument checks and the
// saved state live here; the game bodies sit behind IVivariumHands in Mod/Source/RimWorld.
namespace RimWorldLLM.Bridge
{
    /// <summary>What a hand did: ok with a short human note, or the reason it could not.</summary>
    public sealed class HandResult
    {
        public bool Ok;
        public string Note;    // ok: plain English past tense, the player reads it: "set Ana's Cooking to 1st"
        public string Reason;  // not ok: "Ana is incapable of Cooking"
        public string What;    // not ok: plain English of what was attempted ("set Ana's Cooking"), for "couldn't {What}: {Reason}"; may be null
        public JObject Extra;  // optional fields merged into the reply
        /// <summary>Phase 2: what the hand put into the world (blueprints, designations, zones, bills), for the
        /// per-cycle caps and the player's undo. Null or empty for hands that place nothing.</summary>
        public List<NarratorMark> Marks;
        /// <summary>Walking trades: ok, but nothing has happened yet (a colonist is on the way). The Act pipeline posts no greentext
        /// line and logs no action; the line comes when the deal runs.</summary>
        public bool Pending;
        /// <summary>Ok, but the world already matched the request: nothing changed. No greentext, no action, no undo entry; the reply
        /// carries "unchanged": true so the narrator counts it neither as an act nor as a refusal.</summary>
        public bool Unchanged;

        public static HandResult Done(string note, JObject extra = null) { return new HandResult { Ok = true, Note = note, Extra = extra }; }
        public static HandResult No(string reason, string what = null) { return new HandResult { Ok = false, Reason = reason, What = what }; }
        public static HandResult Same(string note, JObject extra = null) { return new HandResult { Ok = true, Note = note.StartsWith("no change", StringComparison.Ordinal) ? note : "no change: " + note, Extra = extra, Unchanged = true }; }
        public static HandResult Placed(string note, List<NarratorMark> marks, JObject extra = null) { return new HandResult { Ok = true, Note = note, Extra = extra, Marks = marks }; }
    }

    /// <summary>The game bodies of the hands. Game thread. Arguments are already checked for shape
    /// (ids positive, enums known, ranges valid) by VivariumRoutes; game-state checks belong here.</summary>
    public interface IVivariumHands
    {
        /// <summary>The colony digest (docs/BRIDGE-API.md "GET /digest").</summary>
        JObject Digest();
        /// <summary>pause: null = leave; speed: null = leave, else 1..4.</summary>
        HandResult SetTime(bool? pause, int? speed);
        /// <summary>work type (defName or label, case-insensitive) → priority 0..4 (0 = off).</summary>
        HandResult SetWork(int pawn, IDictionary<string, int> priorities);
        /// <summary>Hours fromHour..toHour-1 (wrapping past 24) get the assignment: anything, work, joy, sleep, meditate.</summary>
        HandResult SetSchedule(int pawn, int fromHour, int toHour, string assignment);
        /// <summary>kind: outfit, food, drug; name: the policy's label.</summary>
        HandResult SetPolicy(int pawn, string kind, string name);
        HandResult AssignBed(int pawn, int bed);
        /// <summary>project: defName or label.</summary>
        HandResult SetResearch(string project);
        /// <summary>choice: an option label, "#&lt;index&gt;" (0-based), or "dismiss".</summary>
        HandResult AnswerLetter(int letter, string choice);
        /// <summary>Unattended play: answer an open dialog or choice letter (a scanned DialogRecord id). option is the
        /// record's option index (-1 for naming); texts are the naming fields by name. Game thread.</summary>
        HandResult Choose(DialogRecord dialog, int option, IDictionary<string, string> texts);
        HandResult Draft(IList<int> pawns, bool drafted);
        /// <summary>order: move (x,z), attack (target thing id), hold (hold true/false).</summary>
        HandResult Order(int pawn, string order, int x, int z, int target, bool hold);

        // ---- phase 2: the builder's hands (docs/VIVARIUM.md "Phase 2"). Each returns HandResult.Placed with marks
        // for everything it put into the world, tagged so the player's undo can take it back. "left" is what the
        // per-cycle caps still allow; a hand refuses (with the reason) rather than go over it.

        /// <summary>Mine, chop, harvest, haul, deconstruct or cancel designations.</summary>
        HandResult Designate(DesignateArgs a, BuildBudget left);
        /// <summary>One blueprint of a thing, with stuff, at a cell / in a room / near the base.</summary>
        HandResult Build(BuildArgs a, BuildBudget left);
        /// <summary>A rectangle of wall blueprints with one door, at a given corner or at a site the hand finds.</summary>
        HandResult Room(RoomArgs a, BuildBudget left);
        /// <summary>A growing zone, stockpile or dumping stockpile.</summary>
        HandResult Zone(ZoneArgs a, BuildBudget left);
        /// <summary>Add or remove cells of the home area or an allowed area; optionally restrict pawns to it.</summary>
        HandResult Area(AreaArgs a, BuildBudget left);
        /// <summary>Add, remove, suspend or resume a workbench bill.</summary>
        HandResult Bill(BillArgs a, BuildBudget left);
        /// <summary>GET /benches: every workbench with its bills and the recipes it can take.</summary>
        JObject Benches();
        /// <summary>Takes back what the marks recorded, where it still exists: cancels blueprints and frames, removes
        /// designations, deletes zones/zone cells/area cells and bills. Finished buildings stay.</summary>
        HandResult Undo(IList<NarratorMark> marks);

        // ---- phase 4: trade and caravans (docs/VIVARIUM.md "Phase 4"). The routes check shapes and the settings gates; the
        // hands check the game and refuse with a reason. The JObject hands signal a refusal with {"refused": "reason"}
        // (the route turns it into a 409); anything else is the reply body. null = no game.

        /// <summary>GET /trade/offer: what the trader `with` sells and buys. `with` = P.., S.. or T<tile>.</summary>
        JObject TradeOffer(string with, TradeLimits limits);
        /// <summary>POST /act/trade: runs DealPlanner.Plan against the live offers, then executes. Extra: spent, got, net (and value, optional).
        /// The route charges `day` (already rolled to this tick) from spent/got and adds `today`.</summary>
        HandResult Trade(TradeArgs a, TradeLimits limits, TradeDay day);
        /// <summary>POST /act/trade with a P.. or S.. trader: checks the deal now (DealPlanner, nothing executed), picks the negotiator and
        /// gives a forced Goto (orbital: the comms console's interaction cell; visiting: a cell next to the trader). Ok result: Pending set,
        /// Note "Ana is walking to the comms console to trade with the exotic goods trader", Extra status/negotiator/to, and `p` filled in
        /// (the route stores it). A refusal is a plain No. When no walk is possible (no path, negotiator downed...) returns null with
        /// `cannotWalk` set to a short reason (null result and no reason: this hand does not walk), and the route runs the instant trade.</summary>
        HandResult TradeStart(TradeArgs a, TradeLimits limits, TradeDay day, out PendingTrade p, out string cannotWalk);
        /// <summary>The ticker's look at a pending trade (game thread): the trader, the negotiator, the way, and whether they arrived.
        /// Re-targets the Goto when the trader pawn has moved.</summary>
        WalkObs TradeObserve(PendingTrade p);
        /// <summary>Gives the negotiator the Goto again (the job was interrupted).</summary>
        void TradeReissue(PendingTrade p);
        /// <summary>GET /caravan/plan: CaravanPlanner's answer for the form args, no action. {"refused": ...} on a refusal.</summary>
        JObject CaravanPlan(CaravanArgs a, TradeLimits limits);
        /// <summary>POST /act/caravan form | send | cancel. Form success Extra must hold `caravan` (the key the digest lists), which the route
        /// stores in Vivarium.CaravanPlans with purpose, to and the quest id (when to is Q..).</summary>
        HandResult Caravan(CaravanArgs a, int maxPawns);
        // ---- phase 3: combat and defense (docs/VIVARIUM.md "Phase 3"). The CombatState holds the squad (the hand updates it)
        // and the last raid side; orders place nothing; defenses return blueprint marks like phase 2.

        /// <summary>GET /combat: threats, fighters, others, downed, fires, defenses in words, positions. "active" false when quiet.</summary>
        JObject Combat(CombatState state);
        /// <summary>A squad order: draft, move (to a named position the hand finds), hold, fire_at_will, focus, retreat, rescue,
        /// extinguish, flee, undraft.</summary>
        HandResult Squad(SquadArgs a, CombatState state);
        /// <summary>Turrets, sandbags, barricades, a killbox, traps or a wall segment, as blueprints within the cycle caps.</summary>
        HandResult Defend(DefendArgs a, BuildBudget left, CombatState state);
        /// <summary>The fight's speed rule. restore false: set speed (1) and return Extra "before" (the speed it was, 1..4); refuses
        /// when paused or already at 1x. restore true: put speed (the remembered one, 2..4) back, refusing when the game is not at 1x (the
        /// player changed it).</summary>
        HandResult CombatSpeed(int speed, bool restore);
    }

}
