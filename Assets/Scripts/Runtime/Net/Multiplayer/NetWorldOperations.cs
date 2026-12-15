// NetWorldOperations.cs
// NetWorld: the operations, long arcs of community goals ending in a battle (part of the partial NetWorld).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        internal static int RewardTier(long total, long target, int tiers) =>
            target <= 0 ? 0 : (int)((decimal)Math.Clamp(total, 0L, target) * tiers / target);

        static WorldOperationDef OpDef => !Modding.ModContent.WorldOperationsDisabled && save != null && save.hasOp && save.op != null ?
            (!string.IsNullOrEmpty(save.op.definition?.key) ? save.op.definition : WorldDefs.Operation(save.op.key)) : null;

        static WorldPhaseDef CurrentPhase()
        {
            var def = OpDef;
            return def != null && save.op.phase >= 0 && save.op.phase < def.phases.Count ? def.phases[save.op.phase] : null;
        }

        static string OpTitle() => OpDef?.title ?? "";

        static string PhaseTitle()
        {
            var p = CurrentPhase();
            if (p == null) return "";
            return !string.IsNullOrEmpty(p.title) ? p.title : GoalText(p.goal, save.op.target, save.op.item, save.op.station);
        }

        /// <summary>"Deliver 1 500 t of Hydrogen to Var Hastra", "Destroy 400 hostile ships"...</summary>
        public static string GoalText(string goal, long target, int item, int station)
        {
            string n = target.ToString("N0");
            switch (goal)
            {
                case "deliver":
                    return string.Format(X("worldGoalDeliver", "Deliver {0} t of {1} to {2}"), n, item >= 0 ? GameNames.Item(item) : "?", NetNews.Place(station));
                case "kills": return string.Format(X("worldGoalKills", "Destroy {0} hostile ships"), n);
                case "pirates": return string.Format(X("worldGoalPirates", "Destroy {0} pirates"), n);
                case "ore": return string.Format(X("worldGoalOre", "Mine {0} t of ore"), n);
                case "missions": return string.Format(X("worldGoalMissions", "Complete {0} freelance missions"), n);
                case "profit": return string.Format(X("worldGoalProfit", "Make {0} 000 cr of trade profit"), n);
                case "fund": return string.Format(X("worldGoalFund", "Donate {0} 000 cr to the war chest"), n);
                default: return goal;
            }
        }

        static void TickOperation(double now)
        {
            if (Modding.ModContent.WorldOperationsDisabled || save.operationsOff) return;
            if (save.hasOp && (save.op == null || OpDef == null || (save.op.state == 0 && CurrentPhase() == null)))
            { save.hasOp = false; save.op = null; dirty = true; }
            if (!save.hasOp && WorldDefs.Operations.Count == 0) return;
            if (!save.hasOp)
            {
                if (now >= save.nextOp) StartOperation(null, now);
                return;
            }
            var op = save.op;
            var def = OpDef;
            if (def == null) { save.hasOp = false; save.op = null; dirty = true; return; }
            switch (op.state)
            {
                case 0:
                    if (op.total >= op.target || now >= op.phaseEnds) EndPhase(now);
                    break;
                case 1:
                    if (save.events.All(e => e.id != op.climaxEvent)) FinishOperation(now, false);   // the battle went (an admin's stop)
                    break;
                case 2:
                    if (now >= op.nextAt) { save.hasOp = false; save.op = null; save.nextOp = now; dirty = true; }
                    break;
            }
        }

        /// <summary>Starts 'key' (null = one by weight, not the last one again when there is a choice). The answer.</summary>
        static string StartOperation(string key, double now)
        {
            if (Modding.ModContent.WorldOperationsDisabled) return X("worldOpsDisabledByMod", "Community operations are disabled by an active mod.");
            WorldOperationDef def;
            if (key != null) def = WorldDefs.Operation(key);
            else
            {
                var choice = WorldDefs.Operations.Where(o => o.weight > 0 && !string.Equals(o.key, save.lastOp, StringComparison.OrdinalIgnoreCase)).ToList();
                if (choice.Count == 0) choice = WorldDefs.Operations.Where(o => o.weight > 0).ToList();
                def = WorldDefs.Pick(choice, o => o.weight, rng);
            }
            if (def == null) { save.nextOp = now + 3600; return X("worldNoOperation", "No such operation."); }
            int station = def.station >= 0 ? def.station : PickStation();
            if (NetGame.Db?.Stations.Find(s => s.index == station) == null)
            { save.nextOp = now + 3600; return X("worldNoStation", "The operation has no valid station."); }
            if (save.hasOp && save.op.state == 1)
            {
                int old = save.op.climaxEvent;
                if (save.events.Any(e => e.climax && e.id == old && WorldDefs.Event(e.key)?.kind == "heist")) RemoveCargo();
                save.events.RemoveAll(e => e.climax && e.id == old);
                FinishOperation(now, false);
            }
            save.op = new WorldOpState { key = def.key, station = station, definition = def };
            save.hasOp = true;
            save.lastOp = def.key;
            save.opSerial++;
            BeginPhase(now);
            Announce(string.Format(X("worldOpStarted", "New operation: {0} at {1}. {2}"), def.title, Place(save.op.station), def.text), save.op.station, NetNews.Kind.Breaking);
            dirty = true;
            return "";
        }

        internal static long PhaseTarget(int target, float scale) => Math.Max(1L, (long)Math.Round(target * (double)scale));

        static void BeginPhase(double now)
        {
            var op = save.op;
            var def = OpDef;
            var phase = CurrentPhase();
            op.total = 0;
            op.keys.Clear(); op.names.Clear(); op.amounts.Clear();
            op.state = 0;
            op.item = phase.goal == "deliver" ? (phase.item >= 0 ? phase.item : PickCommodity()) : -1;
            if (phase.goal == "deliver" && op.item < 0) op.item = 0;
            op.target = PhaseTarget(phase.target, save.goalScale);
            op.phaseEnds = now + (phase.hours > 0 ? phase.hours * 3600.0 : def.phaseDays * 86400.0);
            if (op.phase > 0)
                Announce(string.Format(X("worldPhaseStarted", "{0}, phase {1} of {2}: {3}."), def.title, op.phase + 1, def.phases.Count, PhaseTitle()), op.station, NetNews.Kind.Galnet);
        }

        /// <summary>A goal phase over (reached or out of time): everyone who helped is paid by how far the server got (a
        /// fifth of the way a tier, 5 at the target) and the top three a half more; then the next phase or the climax.</summary>
        static void EndPhase(double now)
        {
            var op = save.op;
            var def = OpDef;
            double done = op.target > 0 ? Math.Clamp(op.total / (double)op.target, 0d, 1d) : 0d;
            int tier = RewardTier(op.total, op.target, def.rewardTiers);
            float multiplier = CurrentPhase()?.rewardMultiplier ?? 1f;
            string phaseTitle = PhaseTitle();
            var order = Enumerable.Range(0, op.keys.Count).OrderByDescending(i => op.amounts[i]).ToList();
            for (int rank = 0; rank < order.Count; rank++)
            {
                int i = order[rank];
                if (op.amounts[i] < def.minimumContribution) continue;
                float share = Mathf.Clamp01(op.amounts[i] / (float)Math.Max(1, op.target));
                double top = (rank < def.topCount ? def.topMultiplier : 1f) * multiplier;
                long credits = (long)((def.creditsPerTier * (double)tier + def.creditsPerShare * (double)share) * top);
                int renown = (int)Math.Min(int.MaxValue, (def.renownPerTier * (double)tier + Math.Min(def.renownShareCap, def.renownPerShare * (double)share)) * top);
                int tokens = (int)Math.Min(int.MaxValue, (def.tokensPerTier * (double)tier + Math.Min(def.tokensShareCap, def.tokensPerShare * (double)share)) * top);
                if (credits + renown + tokens <= 0) continue;
                Pay(op.keys[i], credits, renown, tokens, string.Format(X("worldPhasePaid", "{0}: \"{1}\" closed at {2} %. Your part: +{3} cr, +{4} renown, +{5} merits."),
                    def.title, phaseTitle, (int)Math.Round(done * 100), credits.ToString("N0"), renown, tokens));
            }
            string who = order.Count > 0 ? NetNews.Names(order.Take(3).Select(i => op.names[i]).ToList()) : "";
            Announce(string.Format(X("worldPhaseOver", "{0}: \"{1}\" closed at {2} %{3}."), def.title, phaseTitle, (int)Math.Round(done * 100),
                order.Count > 0 ? string.Format(X("worldPhaseTop", ", led by {0}"), who) : ""), op.station, NetNews.Kind.Galnet);
            History(string.Format(X("worldHistoryPhase", "{0}: {1} ({2} %)"), def.title, phaseTitle, (int)Math.Round(done * 100)));
            op.phase++;
            var next = WorldDefs.Operation(op.key) ?? def;
            if (op.phase < next.phases.Count) { op.definition = next; BeginPhase(now); dirty = true; return; }
            // The climax: the next full hour at least 45 minutes away (a time players can plan for).
            op.definition = def = next;
            var climax = WorldDefs.Event(def.climax);
            if (!WorldDefs.CanRun(climax)) { FinishOperation(now, op.total >= op.target); return; }
            double at = now + def.climaxDelayMinutes * 60.0;
            if (def.climaxIntervalMinutes > 0)
            {
                double interval = def.climaxIntervalMinutes * 60.0;
                at = Math.Ceiling(at / interval) * interval;
            }
            var e = NewEvent(climax, op.station, at, true);
            op.climaxEvent = e.id;
            op.state = 1;
            Announce(string.Format(X("worldClimaxSet", "{0}: the decisive battle, {1}, comes to {2} at {3} UTC. Be there!"),
                def.title, climax.title, Place(e.station), DateTimeOffset.FromUnixTimeSeconds((long)at).UtcDateTime.ToString("HH:mm")), op.station, NetNews.Kind.Breaking);
            dirty = true;
        }

        /// <summary>The operation is over (its climax won or lost): a rest before the next.</summary>
        static void FinishOperation(double now, bool won)
        {
            var def = OpDef;
            var op = save.op;
            op.state = 2;
            op.won = won;
            double rest = (def?.restHours ?? 6f) * 3600.0;
            op.nextAt = now + rest;
            if (won) save.opsWon++; else save.opsLost++;
            string title = def?.title ?? op.key;
            Announce(won ? string.Format(X("worldOpWon", "{0} is a success! The next operation begins in {1}."), title, Career.Duration(rest))
                         : string.Format(X("worldOpLost", "{0} failed. The next operation begins in {1}."), title, Career.Duration(rest)), op.station, NetNews.Kind.Breaking);
            History(string.Format(won ? X("worldHistoryOpWon", "{0}: success") : X("worldHistoryOpLost", "{0}: failed"), title));
            dirty = true;
        }
    }
}
