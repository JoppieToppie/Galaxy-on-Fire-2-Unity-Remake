// NetWorldEvents.cs
// NetWorld: the world events, battles at a station everyone may join (part of the partial NetWorld).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Events;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetWorld
    {
        internal static int EventStation(WorldEventDef def, int station, bool climax) =>
            !climax && def.station >= 0 ? def.station : station;

        static WorldEventState NewEvent(WorldEventDef def, int station, double start, bool climax)
        {
            station = EventStation(def, station, climax);
            var e = new WorldEventState
            {
                id = ++save.eventSerial % 200000, key = def.key, station = station, start = start, end = start + def.minutes * 60.0,
                climax = climax, budget = def.budget + def.budgetPerPlayer,
            };
            save.events.Add(e);
            dirty = true;
            if (!climax)
                Announce(string.Format(X("worldEventAnnounced", "{0} at {1} in {2}! {3}"), def.title, Place(station),
                    Career.Duration(start - Now), def.text), station, NetNews.Kind.War);
            return e;
        }

        static void TickSkirmish(double now)
        {
            if (save.skirmishHours <= 0f || now < save.nextSkirmish) return;
            save.nextSkirmish = now + save.skirmishHours * 3600.0;
            dirty = true;
            if (save.events.Any(e => e.state <= 1 && !e.climax && e.key != NemesisKey)) return;   // one skirmish at a time (a nemesis waits beside them)
            var def = WorldDefs.Pick(WorldDefs.Events.Where(d => d.weight > 0 && WorldDefs.CanRun(d)).ToList(), d => d.weight, rng);
            if (def == null) return;
            int station = def.station >= 0 ? def.station : PickStation();
            if (OpDef != null && save.op.station == station) return;
            NewEvent(def, station, now + Modding.ModContent.WorldRules.skirmishAnnouncementMinutes * 60.0, false);
        }

        static void TickEvents(double now, float dt)
        {
            for (int i = save.events.Count - 1; i >= 0; i--)
            {
                var e = save.events[i];
                if (e.state >= 2)
                {
                    if (now > e.end + KeepEndedSeconds) { save.events.RemoveAt(i); dirty = true; }
                    continue;
                }
                var def = WorldDefs.Event(e.key);
                if (def == null)
                {
                    CancelEvent(i, e, now);
                    continue;
                }
                if (!WorldDefs.CanRun(def))
                {
                    CancelEvent(i, e, now);
                    continue;
                }
                bool starting = e.state == 0;
                if (starting)
                {
                    if (now < e.start) continue;
                    e.state = 1;
                    dirty = true;
                    Announce(string.Format(X("worldEventBegins", "{0} has begun at {1}!"), def.title, Place(e.station)), e.station);
                }
                if (e.interrupted) { CancelEvent(i, e, now); continue; }
                RunEvent(e, def, now, starting || now >= e.end ? 0f : Mathf.Min(dt, 2f));
            }
        }

        static void CancelEvent(int index, WorldEventState e, double now)
        {
            save.events.RemoveAt(index);
            if (!Modding.ModContent.WorldOperationsDisabled && e.climax && save.hasOp && save.op.state == 1 && save.op.climaxEvent == e.id)
                FinishOperation(now, false);
            dirty = true;
        }

        static void RunEvent(WorldEventState e, WorldEventDef def, double now, float dt)
        {
            // Presence: every pilot alive in space there (a graph's: also in any orbit its ships fly in, a contact's finale
            // goes from system to system).
            int present = 0;
            var graphOrbits = def.kind == "graph" && e.graphStarted ? EventRunner.GlobalShipStations() : null;
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.IsSpawned || p.Observer || !p.InSpace) continue;
                if (p.Station != e.station && (graphOrbits == null || !graphOrbits.Contains(p.Station))) continue;
                present++;
                int k = Entry(e, p);
                e.presence[k] += dt;
            }
            if (present > e.maxPresent)
            {
                e.maxPresent = present;
                e.budget = def.budget + def.budgetPerPlayer * Mathf.Min(10, Math.Max(1, present));
                dirty = true;
            }
            if (def.kind == "graph") { RunGraph(e, def, now); return; }
            // The battle's ships, through their proxies' batch tags.
            int tag = TagBase + e.id * 4;
            int bossFlying = 0, enemyCapFlying = 0, allyCapFlying = 0;
            foreach (var s in EventHost.EventShips())
            {
                if (s.tag < tag || s.tag > tag + 3 || (s.station != e.station && def.kind != "heist")) continue;
                int part = s.tag - tag;
                if (part == 2 && !e.alliesSeen) { e.alliesSeen = true; dirty = true; }
                if (s.flying)
                {
                    if (part == 1) { bossFlying++; if (!e.bossSeen) { e.bossSeen = true; e.enemyCapitalSeen = true; dirty = true; } }
                    if (part == 3) { allyCapFlying++; if (!e.allyCapitalSeen) { e.allyCapitalSeen = true; dirty = true; } }
                }
                if (part == 1) enemyCapFlying += s.flying ? 1 : 0;
                if (s.killer == ulong.MaxValue || part >= 2 || e.counted.Contains(s.key)) continue;
                e.counted.Add(s.key);
                if (part == 0) e.killed++;
                else if (part == 1) e.bossDown = true;
                var killer = NetSquad.Find(s.killer);
                if (killer != null) e.points[Entry(e, killer)] += part == 1 ? 10 : 1;
                dirty = true;
            }
            if (def.kind == "heist") { RunHeist(e, def, now); return; }
            bool won, lost = false;
            if (def.kind == "fleet")
            {
                won = e.enemyCapitalSeen && enemyCapFlying == 0;
                lost = !won && e.allyCapitalSeen && allyCapFlying == 0;
            }
            else if (def.kind == "random")
            {
                // Data.RandomEvents' battle: its enemies (and reinforcements) to the budget and its boss down; lost with every
                // ship it protects (tagged as allied capital ships, NetOrbitWorld.SpawnScenario).
                won = e.killed >= e.budget && bossFlying == 0;
                lost = !won && e.allyCapitalSeen && allyCapFlying == 0;
            }
            else if (def.kind == "nemesis") won = e.bossDown;   // a day long: its ship gone with an empty orbit isn't a win
            else won = e.killed >= e.budget && (string.IsNullOrEmpty(def.boss) || (e.bossSeen && bossFlying == 0));
            if (won) EndEvent(e, def, true, now);
            else if (lost || now >= e.end) EndEvent(e, def, false, now);
        }

        /// <summary>A community graph as a world event: it starts when nothing else runs (else waits a while), and is won when
        /// it ends by itself before the time.</summary>
        static void RunGraph(WorldEventState e, WorldEventDef def, double now)
        {
            if (!e.graphStarted)
            {
                if (EventRunner.Running) { if (now >= e.end) EndEvent(e, def, false, now); return; }
                string answer = EventRunner.Command((def.graph + " " + def.settings).Trim(), null);
                e.graphStarted = true;
                dirty = true;
                if (!string.IsNullOrEmpty(answer) && !EventRunner.Running) { Debug.LogWarning($"Server: world event {def.key}: {answer}"); EndEvent(e, def, false, now); }
                return;
            }
            // Its ships destroyed: a point each to the killer.
            foreach (var s in EventHost.EventShips())
            {
                if (s.killer == ulong.MaxValue || !EventRunner.GlobalHasBatch(s.tag) || e.counted.Contains(s.key)) continue;
                e.counted.Add(s.key);
                e.killed++;
                var killer = NetSquad.Find(s.killer);
                if (killer != null) e.points[Entry(e, killer)]++;
                dirty = true;
            }
            if (!EventRunner.Running) EndEvent(e, def, true, now);
            else if (now >= e.end) EndEvent(e, def, false, now);
        }

        static int Entry(WorldEventState e, NetPlayer p)
        {
            string key = KeyOf(p);
            int i = e.keys.IndexOf(key);
            if (i >= 0) { e.names[i] = p.DisplayName; return i; }
            e.keys.Add(key); e.names.Add(p.DisplayName); e.points.Add(0); e.presence.Add(0f);
            while (e.squads.Count < e.keys.Count - 1) e.squads.Add(0);   // (a save from before the alliance bonus)
            e.squads.Add(p.SquadId);
            return e.keys.Count - 1;
        }

        /// <summary>The battle over: everyone who fought or stayed 2 minutes paid by their points (x1.5 for a win), a win's
        /// renown bonus for the whole server, the operation's climax decided.</summary>
        static void EndEvent(WorldEventState e, WorldEventDef def, bool won, double now)
        {
            e.state = won ? 2 : 3;
            e.end = Math.Min(e.end, now);
            if (won) save.eventsWon++; else save.eventsLost++;
            float factor = won ? def.victoryMultiplier : def.defeatMultiplier;
            bool nemesis = e.key == NemesisKey;
            string title = e.title.Length > 0 ? e.title : def.title;
            // The alliance bonus (Sea of Thieves' lesson: reward the crews who meet and don't fight): two or more crews (a
            // squad, or a pilot alone) scored side by side: +20 % for all of them.
            int crews = 0;
            var seen = new HashSet<string>();
            for (int i = 0; i < e.keys.Count; i++)
                if (e.points[i] > 0 && seen.Add(i < e.squads.Count && e.squads[i] > 0 ? "s" + e.squads[i] : e.keys[i])) crews++;
            if (crews >= 2) factor *= 1f + def.allianceBonus;
            int totalPoints = Math.Max(1, e.points.Sum());
            var paid = new List<string>();
            for (int i = 0; i < e.keys.Count; i++)
            {
                int pts = e.points[i];
                if (pts <= 0 && (nemesis || e.presence[i] < def.presenceSeconds)) continue;   // a nemesis pays its hunters only
                long bounty = won ? e.bounty * pts / totalPoints : 0;
                long credits = (long)Math.Min(def.creditCap, (def.credits + (double)def.creditsPerPoint * pts) * factor) + bounty;
                int renown = (int)Math.Min(def.renownCap, (def.renown + (double)def.renownPerPoint * pts) * factor);
                int tokens = (int)Math.Min(def.tokenCap, (def.tokens + (double)(def.pointsPerToken > 0 ? pts / def.pointsPerToken : 0)) * factor);
                Pay(e.keys[i], credits, renown, tokens, string.Format(X("worldEventPaid", "{0} {1}: {2} points. +{3} cr, +{4} renown, +{5} merits."),
                    title, won ? X("worldWon", "won") : X("worldLost", "lost"), pts, credits.ToString("N0"), renown, tokens));
                paid.Add(e.names[i]);
            }
            int best = -1;
            for (int i = 0; i < e.keys.Count; i++) if (e.points[i] > 0 && (best < 0 || e.points[i] > e.points[best])) best = i;
            string ace = best >= 0 ? string.Format(X("worldEventAce", " Top pilot: {0} ({1} points)."), NetNews.Safe(e.names[best]), e.points[best]) : "";
            if (crews >= 2) ace += string.Format(X("worldEventAlliance", " {0} crews fought side by side: +{1} % for all of them."), crews, Mathf.RoundToInt(def.allianceBonus * 100));
            if (nemesis) { EndNemesis(e, won, ace); return; }
            if (won && def.winBonus > 0f)
            {
                save.bonus = Mathf.Max(save.bonus, def.winBonus);
                save.bonusUntil = Math.Max(save.bonusUntil, now + def.bonusHours * 3600.0);
                Announce(string.Format(X("worldEventWon", "Victory at {0}: {1} is over!{2} Every pilot earns +{3} % renown for {4}."), Place(e.station), def.title, ace,
                    Mathf.RoundToInt(save.bonus * 100), Career.Duration(save.bonusUntil - now)), e.station);
            }
            else if (won) Announce(string.Format(X("worldEventWonPlain", "Victory at {0}: {1} is over!{2}"), Place(e.station), def.title, ace), e.station);
            else Announce(string.Format(X("worldEventLost", "{0} at {1} was lost.{2}"), def.title, Place(e.station), ace), e.station);
            History(string.Format(won ? X("worldHistoryWon", "{0} at {1}: won") : X("worldHistoryLost", "{0} at {1}: lost"), def.title, Place(e.station)));
            if (!Modding.ModContent.WorldOperationsDisabled && e.climax && save.hasOp && save.op.state == 1 && save.op.climaxEvent == e.id) FinishOperation(now, won);
            dirty = true;
        }
    }
}
