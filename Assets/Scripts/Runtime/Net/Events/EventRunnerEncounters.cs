// EventRunnerEncounters.cs
// Part of EventRunner: random encounters (remake, the user's request 2026-11-30: "a whole bunch of random encounters that just
// happen when doing no other mission, in space (or also in the hangar / bar)"). An encounter is a .gof2mission of kind
// "encounter": now and then (Data.Settings.RandomEncounters) a pilot on no other mission, settled in one place for a while, gets
// one that fits where they are (in space or docked), with the squadmates beside them (free too) as its team. It runs as a
// bar mission's run does (StartMission: its selectors, rewards and squad report cover the team), unsaved.

using System;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;
using GoF2Remake.Multiplayer;

namespace GoF2Remake.Events
{
    public static partial class EventRunner
    {
        /// <summary>Seconds in one place (an orbit, or docked at a station) before an encounter may come.</summary>
        public const float EncounterSettleSeconds = 30f;
        /// <summary>An encounter's own wait before it comes again for the same pilot when it gives no "repeat" (minutes).</summary>
        public const float EncounterDefaultRepeat = 45f;

        static readonly Dictionary<ulong, double> nextEncounter = new Dictionary<ulong, double>();
        static readonly Dictionary<ulong, (int station, bool space, double since)> encounterPlace = new Dictionary<ulong, (int, bool, double)>();
        static readonly Dictionary<string, double> encounterAgain = new Dictionary<string, double>();
        static float encounterCheck;
        static List<MissionInfo> encounterGraphCache, encounterGraphSource;

        static void ResetEncounters()
        {
            nextEncounter.Clear();
            encounterPlace.Clear();
            encounterAgain.Clear();
            encounterCheck = 0f;
        }

        /// <summary>Every encounter graph (kind encounter), reused until AllGraphs changes.</summary>
        internal static List<MissionInfo> EncounterGraphs()
        {
            var source = AllGraphs();
            if (!ReferenceEquals(source, encounterGraphSource))
            {
                encounterGraphSource = source;
                encounterGraphCache = source.FindAll(m => m.IsEncounter && !m.builtIn && m.weight > 0);
            }
            return encounterGraphCache;
        }

        /// <summary>The wait between two encounters for a pilot (seconds): Rare 25-40 min, Normal 12-20, Often 6-10.</summary>
        static double EncounterGap()
        {
            var (lo, hi) = Data.Settings.RandomEncounters switch { 1 => (25f, 40f), 3 => (6f, 10f), _ => (12f, 20f) };
            return UnityEngine.Random.Range(lo, hi) * 60.0;
        }

        /// <summary>Every 2 s (single player: LocalEvents in a game scene; a session: its server): the pilots due an encounter
        /// get one. A pilot on a mission keeps theirs due for when it is over.</summary>
        internal static void CheckEncounters()
        {
            if ((encounterCheck -= Time.unscaledDeltaTime) > 0f) return;
            encounterCheck = 2f;
            if (Data.Settings.RandomEncounters <= 0 || (EventHost.Local && Time.timeScale <= 0f)) return;
            var graphs = EncounterGraphs();
            if (graphs == null || graphs.Count == 0) return;
            double now = EventHost.Now;
            var pilots = new List<IPilot>(EventHost.Pilots);
            foreach (var p in pilots)
            {
                if (p == null || !p.IsSpawned) continue;
                ulong id = p.OwnerClientId;
                bool space = p.InSpace;
                if (!space && !p.InHangar) { encounterPlace.Remove(id); continue; }
                if (!encounterPlace.TryGetValue(id, out var was) || was.station != p.Station || was.space != space)
                {
                    encounterPlace[id] = (p.Station, space, now);
                    continue;
                }
                if (now - was.since < EncounterSettleSeconds) continue;
                if (!nextEncounter.TryGetValue(id, out double due)) { nextEncounter[id] = now + EncounterGap(); continue; }
                if (now < due || !FreeForEncounter(p)) continue;
                // The team: this pilot and the squadmates in the same place who are free too.
                var team = new HashSet<ulong> { id };
                if (p.SquadId != 0)
                    foreach (var m in pilots)
                        if (m != null && m != p && m.IsSpawned && m.SquadId == p.SquadId && m.Station == p.Station && m.InSpace == space && FreeForEncounter(m))
                            team.Add(m.OwnerClientId);
                foreach (ulong t in team) nextEncounter[t] = now + EncounterGap();
                var pick = PickEncounter(graphs, space, team, now);
                if (pick == null) continue;
                double again = now + Math.Max(5f, pick.repeatMinutes > 0f ? pick.repeatMinutes : EncounterDefaultRepeat) * 60.0;
                string why = StartMission(pick.name, team, p.Station, p);
                if (why != null) Debug.LogWarning($"Event: encounter {pick.name}: {why}");
                else
                {
                    foreach (ulong t in team) encounterAgain[t + "|" + pick.name] = again;
                    Debug.Log($"Event: encounter {pick.name} for {string.Join(" ", team)} at {p.Station}");
                }
                return;   // one a check
            }
        }

        /// <summary>The pilot may get an encounter: alive, on no mission (a bar mission, an encounter, the original's
        /// freelance job), not in a story's orbit or a special one, not in an arena match or the co-op campaign.</summary>
        static bool FreeForEncounter(IPilot p)
        {
            if (p.InSpace && p.Hull <= 0f) return false;
            if (MissionOf(p.OwnerClientId) != null) return false;
            int i = p.Station;
            if (i < 0 || i == 10 || i == 100 || i == 101 || i == 108 || (i >= 102 && i <= 104)) return false;
            if (EventHost.Local)
            {
                if (!LocalPilot.Instance.ReadyForEncounter) return false;
                if (Freelance.Active || Session.EndingPending || PirateEventRules.InStoryline(i)) return false;
                if (World.OrbitLayout.IsEmptyOrbit(i, Session.WorldIndex)) return false;
                return true;
            }
            return !NetCoop.Active && !NetArena.InMatch(p.OwnerClientId);
        }

        /// <summary>An encounter for the team, by weight among those that fit: the place, the team's size, not again too
        /// soon for any of them, and (single player) its start condition.</summary>
        static MissionInfo PickEncounter(List<MissionInfo> graphs, bool space, HashSet<ulong> team, double now)
        {
            var fits = new List<MissionInfo>();
            int total = 0;
            foreach (var g in graphs)
            {
                if (g.where != "any" && (g.where == "space") != space) continue;
                if (team.Count < g.minPlayers || team.Count > g.maxPlayers) continue;
                bool soon = false;
                foreach (ulong t in team) if (!g.AllowsPilot(t) || (encounterAgain.TryGetValue(t + "|" + g.name, out double at) && now < at)) { soon = true; break; }
                if (soon) continue;
                if (EventHost.Local && g.starts.Trim().Length > 0)
                {
                    var probe = new EventRun(g.name, new List<Step>(), g, new HashSet<ulong> { 0 }, -1, LocalPilot.Instance, new Dictionary<string, double>());
                    try { if (probe.Probe(g.starts) == 0) continue; }
                    catch (Exception e) { Debug.LogWarning($"Event: encounter {g.name}'s start condition: {e.Message}"); continue; }
                }
                fits.Add(g);
                total += g.weight;
            }
            if (total <= 0) return null;
            int r = UnityEngine.Random.Range(0, total);
            foreach (var g in fits) { r -= g.weight; if (r < 0) return g; }
            return fits[fits.Count - 1];
        }
    }
}
