// WantedHunt.cs
// Remake option "Reworked Most Wanted" (Settings.WantedRework; a player's suggestion, Discord 2026-11-14 "New wanted
// individuals": too few criminals, and late weapons kill them in one hit). Plain C#; off = the original's boards.
//   threat tiers      every criminal 1 Minor .. 5 Extremely dangerous (PirateReports.TierName): the game's by their place on
//                     the board (requiredBounties 0..5, the storyline pair 1), the made-up ones rolled; +1 per escape
//   the fight         (TrafficPlan.AddWanted) hull x HullFactor, a shield of a third of it, no hit above HitCap of the hull,
//                     its gun stronger, ExtraEscorts more escorts (the race's dearer fighters from tier 4), a stash from
//                     tier 3 and munitions from tier 4 (the pirate bosses' rules, Star Citizen's risk tiers)
//   escapes           (World.Traffic.UpdateWanted) from tier 2, not the storyline pair: below a quarter of its hull it charges
//                     a jump drive for EscapeChargeSeconds and is gone unless killed (Starfield's fleeing targets): it moves
//                     on (WantedBoard.OnEscaped), its tier +1, its bounty +EscapeBounty a time, and it remembers you
//                     (Shadow of Mordor's nemeses)
//   new faces         once a board's own criminals are dealt with (in free play at once, where the game's never come), it
//                     keeps BoardSize made-up criminals of its race on it (Replenish at docking): a name and face from the bar
//                     agents' tables, a crime and a line of their own, a ship of the race, a gun and loot from a criminal of
//                     the game's of that tier; each kill on the board makes the next ones tougher. They are kept in the save
//                     (Session.HuntedCriminals) and join db.Wanted after the mods' (Append), keyed like a mod's.

using System;
using System.Collections.Generic;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GoF2Remake.Data
{
    /// <summary>A made-up criminal as the save keeps it (WantedHunt).</summary>
    [Serializable]
    public class HuntedCriminal
    {
        public string key, name;
        public int board, race, ship, weapon, secondary = -1, loot, lootAmount, reward, tier, numWingmen, crime, taunt;
        public bool male;
        public int[] portraitParts;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class WantedHunt
    {
        public const string KeyPrefix = "hunt:";
        public const int BoardSize = 2, MaxTier = 5;
        public const float EscapeChargeSeconds = 12f, EscapeHullShare = 0.25f, EscapeBounty = 0.25f;
        /// <summary>The game's criminals' tier by their place on the board (requiredBounties 0..5).</summary>
        static readonly int[] BoardTier = { 1, 2, 2, 3, 4, 5 };
        static readonly float[] HullFactor = { 1.5f, 2f, 3f, 4f, 6f };
        /// <summary>The most one hit takes of its hull (shield first), by tier.</summary>
        static readonly float[] HitCaps = { 0.25f, 0.2f, 0.15f, 0.12f, 0.1f };
        static readonly int[] ExtraEscortCount = { 0, 0, 1, 1, 2 };
        static readonly int[] HuntHull = { 6000, 7000, 8000, 9000, 10000 };
        static readonly int[] HuntReward = { 60000, 90000, 130000, 180000, 250000 };

        public static bool On => Settings.WantedRework;

        static int T(int tier) => Mathf.Clamp(tier, 1, MaxTier) - 1;

        public static int BaseTier(WantedData w) =>
            w == null ? 1 : w.Hunted ? Mathf.Clamp(w.huntTier, 1, MaxTier) : !w.IsMod && WantedBoard.IsStoryline(w.index) ? 1
            : BoardTier[Mathf.Clamp(w.requiredBounties, 0, BoardTier.Length - 1)];

        /// <summary>Its threat now: its own and +1 per escape.</summary>
        public static int Tier(WantedData w, WantedState st) => Mathf.Clamp(BaseTier(w) + (st?.escapes ?? 0), 1, MaxTier);
        public static int Tier(Database db, WantedData w) => w == null ? 1 : Tier(w, WantedBoard.State(db, w.index));

        public static float Hull(int tier) => HullFactor[T(tier)];
        public static float HitCap(int tier) => HitCaps[T(tier)];
        public static int ExtraEscorts(int tier) => ExtraEscortCount[T(tier)];
        public static float GunFactor(int tier) => 4f * (1f + 0.15f * T(tier));
        /// <summary>Who may run: from tier 2, never the storyline pair (they give up instead).</summary>
        public static bool CanEscape(WantedData w, int tier) => tier >= 2 && w != null && (w.IsMod || !WantedBoard.IsStoryline(w.index));

        /// <summary>The bounty paid and shown: its own, with the option +EscapeBounty per escape.</summary>
        public static int Bounty(WantedData w, WantedState st)
        {
            if (w == null) return 0;
            if (!On || st == null || st.escapes <= 0) return w.reward;
            return Mathf.RoundToInt(w.reward * (1f + EscapeBounty * st.escapes) / 1000f) * 1000;
        }

        // ---- new faces ---------------------------------------------------------------------------------------------------

        /// <summary>A board makes up criminals of its own: in free play always, else once the add-on opened every board
        /// (WantedBoard.AllBoards) and the board's own criminals are dead (the storyline pair, who give up, aside).</summary>
        public static bool Open(Database db, int board)
        {
            if (!On || board < 0 || board > 3) return false;
            if (Session.FreePlay) return true;
            if (Session.CampaignMission < WantedBoard.AllBoards) return false;
            foreach (var w in db.Wanted)
                if (!w.IsMod && w.board == board && !WantedBoard.IsStoryline(w.index) && WantedBoard.State(db, w.index)?.terminated != true) return false;
            return true;
        }

        /// <summary>At docking (WantedBoard.ActivateNew): the station's board back up to BoardSize living made-up criminals;
        /// the new ones join 'db' and the save. Returns how many came.</summary>
        public static int Replenish(Database db, int board)
        {
            if (!Open(db, board)) return 0;
            int alive = 0;
            foreach (var w in db.Wanted) if (w.Hunted && w.board == board && WantedBoard.State(db, w.index)?.terminated != true) alive++;
            int made = 0;
            for (; alive < BoardSize; alive++, made++)
            {
                var h = Make(db, board);
                if (h == null) break;
                Session.HuntedCriminals.Add(h);
                db.Wanted.Add(Data(h, db.Wanted.Count));
            }
            if (made > 0) Prune(db, board);
            return made;
        }

        /// <summary>The save keeps the newest few dead ones of a board (the board shows them dim); their states stay, so a
        /// table loaded before still finds them dead.</summary>
        static void Prune(Database db, int board)
        {
            const int keepDead = 3;
            int dead = 0;
            for (int i = Session.HuntedCriminals.Count - 1; i >= 0; i--)
            {
                var h = Session.HuntedCriminals[i];
                if (h.board != board || !(Session.ModWanted.TryGetValue(h.key, out var st) && st.terminated)) continue;
                if (++dead > keepDead) Session.HuntedCriminals.RemoveAt(i);
            }
        }

        /// <summary>A new criminal for 'board' (its race): tougher the more were killed on it.</summary>
        public static HuntedCriminal Make(Database db, int board)
        {
            int race = Mathf.Clamp(board, 0, 3);
            int tier = Mathf.Clamp(2 + Session.HuntKills[race] / 2 + Random.Range(-1, 2), 1, MaxTier);
            // its gun, loot and escort from one of the game's own criminals of that tier (the nearest tier there is)
            WantedData model = null;
            for (int d = 0; d <= MaxTier && model == null; d++)
            {
                var pool = db.Wanted.FindAll(w => !w.IsMod && !WantedBoard.IsStoryline(w.index) && Math.Abs(BaseTier(w) - tier) == d);
                if (pool.Count > 0) model = pool[Random.Range(0, pool.Count)];
            }
            if (model == null) return null;
            bool male = race != 0 || Random.Range(0, 100) < 80;
            int ship = tier >= 3 ? Flight.FighterPool.Strong(db, race) : Flight.FighterPool.Random(race);
            return new HuntedCriminal
            {
                key = KeyPrefix + (++Session.HuntNext), name = AgentGenerator.RandomName(race, male), male = male,
                board = race, race = race, ship = ship, weapon = model.weapon, secondary = tier >= 3 ? 31 : -1,   // 31: the wanted ships' rocket gun
                loot = model.loot, lootAmount = model.lootAmount, reward = HuntReward[T(tier)], tier = tier,
                numWingmen = Mathf.Min(model.numWingmen, 3), crime = Random.Range(0, Crimes.Length), taunt = Random.Range(0, Taunts.Length),
                portraitParts = AgentGenerator.CreatePortrait(male, race),
            };
        }

        /// <summary>A made-up criminal as a db.Wanted entry at 'index' (its texts in the current language).</summary>
        public static WantedData Data(HuntedCriminal h, int index) => new WantedData
        {
            index = index, key = h.key, name = h.name, board = h.board, race = h.race, male = h.male, ship = h.ship,
            weapon = h.weapon, secondary = h.secondary, hitpoints = HuntHull[T(h.tier)], loot = h.loot, lootAmount = h.lootAmount,
            reward = h.reward, numWingmen = h.numWingmen, portraitParts = h.portraitParts, huntTier = h.tier,
            routeMin = 2, routeMax = 5,
            description = string.Format(Localization.Extra("huntCrime" + Mathf.Clamp(h.crime, 0, Crimes.Length - 1), Crimes[Mathf.Clamp(h.crime, 0, Crimes.Length - 1)]), h.name),
            taunt = Localization.Extra("huntTaunt" + Mathf.Clamp(h.taunt, 0, Taunts.Length - 1), Taunts[Mathf.Clamp(h.taunt, 0, Taunts.Length - 1)]),
        };

        /// <summary>Database.Load (after the mods' criminals, Modding.ModContent): the save's made-up criminals.</summary>
        public static void Append(Database db)
        {
            foreach (var h in Session.HuntedCriminals)
                if (h != null && !string.IsNullOrEmpty(h.key) && !db.Wanted.Exists(w => w.key == h.key)) db.Wanted.Add(Data(h, db.Wanted.Count));
        }

        // ---- texts -------------------------------------------------------------------------------------------------------

        /// <summary>The board's description ({0} its name), Extra "huntCrime" + i.</summary>
        public static readonly string[] Crimes =
        {
            "Wanted for raiding freighters on the trade routes. {0} leaves no witnesses.",
            "{0} smuggles void-tainted goods past the checkpoints and fires on any patrol that asks questions.",
            "A deserter who sold their squadron's ships to the pirates. {0} is armed and dangerous.",
            "{0} hijacked a mining convoy and sold the crews' ships for parts.",
            "{0} runs a protection racket on the jumpgate stations. Traders who don't pay disappear.",
            "Wanted for the attack on a medical transport. The authorities want {0} badly.",
            "{0} escaped from a prison transport and has been hunting bounty hunters ever since.",
            "{0} steals prototype weapons from the shipyards and tests them on whoever comes looking.",
        };

        /// <summary>What it says after Keith's uncover line, Extra "huntTaunt" + i.</summary>
        public static readonly string[] Taunts =
        {
            "Another bounty hunter? I've lost count of how many of you I've sent home in pieces.",
            "You should have stayed docked, pilot.",
            "My bounty goes up today. Your career ends.",
            "Come on, then. Let's see what they pay you for.",
            "You'll make a fine trophy for my hangar.",
            "Nobody takes me in. Nobody.",
            "I know your ship. Now you'll know mine.",
            "Turn back now and I'll forget I ever saw you.",
        };

        public static string RematchLine => Localization.Extra("wantedRematch", "You again? You should have learned the first time.");
        public static string EscapeLine => Localization.Extra("wantedEscapeTaunt", "Not today, hunter. We'll meet again!");
        public static string EscapeWarning => Localization.Extra("wantedEscapeCharge", "They're charging a jump drive! Finish them before they get away!");
        public static string Escaped(string name) => string.Format(Localization.Extra("wantedEscaped", "{0} got away. The bounty has gone up."), name);
    }
}
