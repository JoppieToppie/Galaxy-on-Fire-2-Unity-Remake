// ConflictZones.cs
// Remake (Discord suggestion "Conflict zones and invasions", 2026-12; its own per-game rule "Conflict zones",
// Settings.ConflictZones / SavedGameRules.ConflictZones, on top of "Capital ship enhancements", Settings.CapitalShips; with
// the rule off the original 3 % roll stays): single-player fleet battles (TrafficPlan.AddFleetBattle) are known conflict zones instead of a
// flat 3 % roll per orbit. Every RollSeconds of playing time each Terran or Vossk system below Secure may flare up:
// BorderChance % for a system with a jumpgate route to the other race's (the front: V'ikka, Oom'bak, Buntta, Vulpes),
// InnerChance % for the others, at most MaxZones at once. A zone lasts LifeMin-LifeMax of playing time, or until its
// battle is decided while the player is there (CapitalShip.OnDied -> End). Every free-flight orbit of the system plays the
// battle (TrafficPlan.FleetBattleHere, its own station exclusions unchanged); the star map marks the system (⚔) with a
// line in its info. Saved (Session.Conflicts, Session.ConflictRollAt). Off in multiplayer: a session keeps the 3 % roll.

using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GoF2Remake.Data
{
    /// <summary>A system with a fleet battle going on (saved: Session.Conflicts).</summary>
    [Serializable]
    public class ConflictZone
    {
        public int system = -1;
        public float startedAt, endsAt;   // Session.PlaySeconds
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ConflictZones
    {
        public const float RollSeconds = 15f * 60f, LifeMin = 45f * 60f, LifeMax = 90f * 60f;
        public const int BorderChance = 20, InnerChance = 3, MaxZones = 3;
        const int SecureSystem = 3;   // TrafficPlan.SecureSystem
        const int StartStep = 0x67;   // TrafficPlan.FleetBattleHere: past step 103

        /// <summary>Zones run: the Conflict zones and Capital ships rules, single player, past step 103 (free play only in the
        /// finished world).</summary>
        public static bool Enabled => Settings.ConflictZones && Settings.CapitalShips && !NetSession.Active && Session.CampaignMission > StartStep
                                      && !(Session.FreePlay && !Session.CompletedWorld);

        /// <summary>A Terran or Vossk system with a jumpgate route (either way) to a system of the other of the two.</summary>
        public static bool Border(Database db, SystemData s)
        {
            if (s == null || (s.raceId != 0 && s.raceId != 1)) return false;
            int other = 1 - s.raceId;
            foreach (var t in db.Systems)
                if (t.raceId == other && ((s.jumpRoutesTo != null && s.jumpRoutesTo.Contains(t.index))
                                          || (t.jumpRoutesTo != null && t.jumpRoutesTo.Contains(s.index)))) return true;
            return false;
        }

        /// <summary>The chance (%) per roll that a battle breaks out in 's'; 0 = never there.</summary>
        public static int Chance(Database db, SystemData s)
        {
            if (s == null || (s.raceId != 0 && s.raceId != 1) || s.securityLevel >= SecureSystem || s.stations == null || s.stations.Count == 0) return 0;
            // Loma, the supernova system, the pirate loot orbits, a mod's hideout, a pirate base's system (as FleetBattleHere).
            if (s.index == 25 || s.index == 27 || s.index == 32 || s.index == 33 || Modding.ModWorld.PirateHideout(s.index)) return 0;
            if (PirateBases.SystemHasBase(db, s.index)) return 0;
            return Border(db, s) ? Modding.ModContent.RemakeFeatureValue("conflictBorderChance", BorderChance)
                : Modding.ModContent.RemakeFeatureValue("conflictInnerChance", InnerChance);
        }

        /// <summary>The battle going on in 'system' (null = none, or zones off).</summary>
        public static ConflictZone At(int system) => At(system, Session.PlaySeconds);
        public static ConflictZone At(int system, float now) =>
            Enabled ? Session.Conflicts.Find(z => z.system == system && z.endsAt > now) : null;

        /// <summary>Expired zones off, then the rolls due since the last one (a few at most after a long gap).</summary>
        public static void Tick(Database db) => Tick(db, Session.PlaySeconds);
        public static void Tick(Database db, float now)
        {
            if (!Enabled) return;
            Session.Conflicts.RemoveAll(z => z == null || z.endsAt <= now || !db.Systems.Exists(s => s.index == z.system));
            if (Session.ConflictRollAt <= 0f) Session.ConflictRollAt = now;   // the first roll as soon as zones unlock
            for (int i = 0; i < 4 && Session.ConflictRollAt <= now; i++)
            {
                Roll(db, Session.ConflictRollAt, now);
                Session.ConflictRollAt += RollSeconds;
            }
            if (Session.ConflictRollAt <= now) Session.ConflictRollAt = now + RollSeconds;
        }

        static void Roll(Database db, float at, float now)
        {
            var order = new List<SystemData>(db.Systems);
            for (int i = order.Count - 1; i > 0; i--) { int k = Random.Range(0, i + 1); (order[i], order[k]) = (order[k], order[i]); }
            foreach (var s in order)
            {
                if (Session.Conflicts.Count >= Modding.ModContent.RemakeFeatureValue("conflictMaxZones", MaxZones)) return;
                if (Session.Conflicts.Exists(z => z.system == s.index)) continue;
                int chance = Chance(db, s);
                if (chance <= 0 || Random.Range(0, 100) >= chance) continue;
                var zone = new ConflictZone { system = s.index, startedAt = at, endsAt = at + Random.Range(LifeMin, LifeMax) };
                if (zone.endsAt > now) Session.Conflicts.Add(zone);
            }
        }

        /// <summary>The battle in 'system' was decided (one capital ship destroyed): the zone is over.</summary>
        public static void End(int system) { if (Enabled) Session.Conflicts.RemoveAll(z => z.system == system); }

        /// <summary>The star map's line for a system at war ("" = none).</summary>
        public static string InfoLine(int system) => At(system) == null ? ""
            : "\n<color=#ffc766>⚔ " + Localization.Extra("conflictZone", "Conflict zone: Terran and Vossk fleets in battle") + "</color>";
    }
}
