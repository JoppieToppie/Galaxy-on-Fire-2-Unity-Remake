// NetWorldClient.cs
// Remake (docs/notes/multiplayer-progression.md): the world director's state on every game (NetState's world, NetWorld's
// WorldPublic): the operation, the world events (the HUD's banner, the star map's marks, the orbit authority's battle,
// NetOrbitWorld), the server-wide renown bonus and the weekly board.

using System;
using System.Collections.Generic;
using System.Globalization;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class NetWorldClient
    {
        static string parsedFrom;
        static WorldPublic parsed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { parsedFrom = null; parsed = null; }

        /// <summary>The world as the server published it, null outside a session or before it arrived.</summary>
        public static WorldPublic State
        {
            get
            {
                var s = NetState.Instance;
                if (!NetGame.Active || s == null || !s.IsSpawned) return null;
                string json = s.WorldJson;
                if (string.IsNullOrEmpty(json)) return null;
                if (json != parsedFrom)
                {
                    parsedFrom = json;
                    try { parsed = JsonUtility.FromJson<WorldPublic>(json); }
                    catch (Exception) { parsed = null; }
                    if (parsed != null)
                    {
                        parsed.events ??= new List<WorldEventPublic>();
                        parsed.board ??= new List<string>(); parsed.lastBoard ??= new List<string>(); parsed.history ??= new List<string>();
                        parsed.patrons ??= new List<string>(); parsed.wanted ??= new List<string>();
                        foreach (var e in parsed.events) e.ships ??= new List<int>();
                    }
                }
                return parsed;
            }
        }

        public static double Now => NetSession.UtcSeconds;

        /// <summary>The server-wide renown bonus now (0.2 = +20 %), after a world event won.</summary>
        public static float RenownBonus
        {
            get
            {
                var s = State;
                return s != null && s.bonus > 0f && s.bonusUntil > Now ? s.bonus : 0f;
            }
        }

        /// <summary>The world event at 'station' that runs now, null when none.</summary>
        public static WorldEventPublic RunningAt(int station)
        {
            var s = State;
            if (s == null) return null;
            foreach (var e in s.events) if (e.station == station && e.Running) return e;
            // A heist's hot cargo carried away: its hunters come wherever the carrier is.
            foreach (var e in s.events) if (e.kind == "heist" && e.Running && e.carrierStation == station) return e;
            return null;
        }

        /// <summary>The world events announced or running (soonest first).</summary>
        public static List<WorldEventPublic> Upcoming()
        {
            var list = new List<WorldEventPublic>();
            var s = State;
            if (s == null) return list;
            foreach (var e in s.events) if (!e.Over) list.Add(e);
            list.Sort((a, b) => a.start.CompareTo(b.start));
            return list;
        }

        /// <summary>The HUD's line for the next battle: "⚔ Pirate Armada at Var Hastra in 6 min" / "... now: 12 / 40".</summary>
        public static string Banner()
        {
            var list = Upcoming();
            if (list.Count == 0) return null;
            // A nemesis waits a day for its hunter: the banner keeps to the battles.
            var e = list.Find(x => x.kind != "nemesis");
            if (e == null) return null;
            string where = NetNews.Place(e.station);
            if (!e.Running)
                return string.Format(Localization.Extra("worldBannerSoon", "⚔ {0} at {1} in {2}"), e.title, where, Career.Duration(e.start - Now));
            if (e.kind == "waves")
                return string.Format(Localization.Extra("worldBannerWaves", "⚔ {0} at {1}: {2} / {3} destroyed, {4} left"), e.title, where,
                    Mathf.Min(e.killed, e.budget), e.budget, Career.Duration(e.end - Now));
            if (e.kind == "heist")
                return e.carrierName.Length > 0
                    ? string.Format(Localization.Extra("worldBannerHeistCarried", "⚔ {0}: {1} carries it at {2}, {3} left"), e.title, e.carrierName, NetNews.Place(e.carrierStation), Career.Duration(e.end - Now))
                    : string.Format(Localization.Extra("worldBannerHeistLoose", "⚔ {0}: floating free at {1}, {2} left"), e.title, NetNews.Place(e.carrierStation >= 0 ? e.carrierStation : e.station), Career.Duration(e.end - Now));
            return string.Format(Localization.Extra("worldBannerNow", "⚔ {0} at {1}: {2} left"), e.title, where, Career.Duration(e.end - Now));
        }

        /// <summary>The faction bounties on the pilot named 'name' ("Wanted (Terran): 80 000 cr"), "" when none.</summary>
        public static string WantedText(string name)
        {
            var s = State;
            if (s == null) return "";
            var parts = new List<string>();
            foreach (var w in s.wanted)
            {
                var f = w.Split('|');
                if (f.Length < 3 || f[0] != name || !int.TryParse(f[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int race)
                    || !long.TryParse(f[2], NumberStyles.Integer, CultureInfo.InvariantCulture, out long credits)) continue;
                parts.Add(string.Format(Localization.Extra("fbWanted", "Wanted ({0}): {1:N0} cr"), GoF2Remake.Flight.Standing.RaceName(race), credits));
            }
            return string.Join("  ·  ", parts);
        }

        /// <summary>The operation's goal ("Deliver 1 500 t of Hydrogen to ...") with its progress, null when none runs.</summary>
        public static string GoalLine()
        {
            var s = State;
            if (s == null || !s.hasOp || s.op.state != 0) return null;
            var op = s.op;
            string goal = !string.IsNullOrEmpty(op.phaseTitle) ? op.phaseTitle : NetWorld.GoalText(op.goal, op.target, op.item, op.station);
            return string.Format(Localization.Extra("worldGoalLine", "{0}: {1} / {2}"), goal, op.total.ToString("N0"), op.target.ToString("N0"));
        }
    }
}
