// CareerPerks.cs
// Remake (docs/notes/multiplayer-progression.md "Perks"): EVERSPACE 2's player perks, as a career's perk points (one every
// two ranks, Career.PerkPoints) spent on 15 perks of 3 levels in five groups; refunded for free while docked. Small
// percentages applied where the game works the stat out (PlayerHealth, WeaponSystem, CombatRadar, the flight stats, the
// hold, mission pay, the Khador Drive's cells, the drill), and the ship mastery's +1 % hull and shield a level. Only in a
// session, and only while its rule "careerperks" is on (Settings.CareerPerks; admins turn it off for even PvP).

using System;
using UnityEngine;

namespace GoF2Remake.Data
{
    public enum Perk
    {
        Gunnery, RapidLoader, FastLock,
        ShieldTuning, ShieldRecharge, ReinforcedHull,
        Afterburner, Thrusters, BoostDuration,
        CargoExpert, Contractor, Navigator,
        Prospector, SteadyHands, Wingman,
    }

    public static partial class Career
    {
        public const int PerkCount = 15, MaxPerkLevel = 3;

        /// <summary>Each perk's percentage per level.</summary>
        static readonly float[] PerkStep = { 4f, 3f, 8f, 5f, 6f, 5f, 8f, 3f, 8f, 5f, 8f, 10f, 6f, 8f, 5f };

        public static float PerkPercent(Perk p) => PerkStep[(int)p];

        static readonly string[] PerkKeys =
        {
            "perkGunnery", "perkRapidLoader", "perkFastLock", "perkShieldTuning", "perkShieldRecharge", "perkReinforcedHull",
            "perkAfterburner", "perkThrusters", "perkBoostDuration", "perkCargoExpert", "perkContractor", "perkNavigator",
            "perkProspector", "perkSteadyHands", "perkWingman",
        };
        static readonly string[] PerkNames =
        {
            "Gunnery", "Rapid Loader", "Fast Lock", "Shield Tuning", "Shield Recharge", "Reinforced Hull",
            "Afterburner", "Thruster Tuning", "Long Boost", "Cargo Expert", "Contractor", "Navigator",
            "Prospector", "Steady Hands", "Wingman",
        };
        static readonly string[] PerkInfoKeys =
        {
            "perkGunneryInfo", "perkRapidLoaderInfo", "perkFastLockInfo", "perkShieldTuningInfo", "perkShieldRechargeInfo",
            "perkReinforcedHullInfo", "perkAfterburnerInfo", "perkThrustersInfo", "perkBoostDurationInfo", "perkCargoExpertInfo",
            "perkContractorInfo", "perkNavigatorInfo", "perkProspectorInfo", "perkSteadyHandsInfo", "perkWingmanInfo",
        };
        static readonly string[] PerkInfos =
        {
            "+{0} % primary gun damage", "{0} % faster primary reload", "{0} % faster target lock", "+{0} % shield capacity",
            "{0} % faster shield recharge", "+{0} % hull points", "{0} % faster boost recharge", "+{0} % handling",
            "+{0} % boost duration", "+{0} % hold space", "+{0} % freelance mission pay", "{0} % fewer energy cells per jump",
            "+{0} % ore from the drill", "+{0} % drill steadiness", "+{0} % renown with squadmates in the orbit",
        };
        static readonly string[] GroupKeys = { "perkGroupCombat", "perkGroupDefense", "perkGroupFlight", "perkGroupCommerce", "perkGroupIndustry" };
        static readonly string[] GroupNames = { "Combat", "Defense", "Flight", "Commerce", "Industry & squad" };

        public static string PerkName(Perk p) => Localization.Extra(PerkKeys[(int)p], PerkNames[(int)p]);
        /// <summary>What the perk does at 'level' ("+8 % primary gun damage").</summary>
        public static string PerkInfo(Perk p, int level) =>
            string.Format(Localization.Extra(PerkInfoKeys[(int)p], PerkInfos[(int)p]), (PerkStep[(int)p] * Math.Max(1, level)).ToString("0.#"));
        /// <summary>The perks' groups: three perks each, in Perk order.</summary>
        public static int PerkGroupCount => GroupKeys.Length;
        public static string PerkGroup(int group) => Localization.Extra(GroupKeys[group], GroupNames[group]);

        public static int PerkLevel(Perk p)
        {
            int i = (int)p;
            return State.perks != null && i < State.perks.Count ? Mathf.Clamp(State.perks[i], 0, MaxPerkLevel) : 0;
        }

        public static int PerksSpent()
        {
            int n = 0;
            for (int i = 0; i < PerkCount; i++) n += PerkLevel((Perk)i);
            return n;
        }

        /// <summary>One perk point every two ranks.</summary>
        public static int PerkPoints => Rank / 2;
        public static int PerkPointsFree => Math.Max(0, PerkPoints - PerksSpent());

        public static bool CanRaise(Perk p) => PerkPointsFree > 0 && PerkLevel(p) < MaxPerkLevel;

        public static bool Raise(Perk p)
        {
            if (!CanRaise(p)) return false;
            while (State.perks.Count < PerkCount) State.perks.Add(0);
            State.perks[(int)p]++;
            PerksChanged?.Invoke();
            return true;
        }

        /// <summary>Every point back (docked only: the caller checks).</summary>
        public static void ResetPerks()
        {
            State.perks.Clear();
            PerksChanged?.Invoke();
        }

        /// <summary>Raised when the perks change: the live ship's stats are worked out again (App: the station's hangar).</summary>
        public static Action PerksChanged;

        /// <summary>The perks and ship mastery apply: a session whose "careerperks" rule is on.</summary>
        public static bool PerksOn => Active && Settings.CareerPerks;

        /// <summary>1 + the perk's percentage x level (a bonus), or 1 off.</summary>
        public static float More(Perk p) => PerksOn ? 1f + PerkStep[(int)p] * PerkLevel(p) / 100f : 1f;

        /// <summary>1 - the perk's percentage x level (a time or a cost that shrinks), or 1 off.</summary>
        public static float Less(Perk p) => PerksOn ? Mathf.Max(0.1f, 1f - PerkStep[(int)p] * PerkLevel(p) / 100f) : 1f;

        /// <summary>Ship mastery: +1 % hull and shield a level of the hull flown.</summary>
        public static float MasteryFactor => PerksOn ? 1f + Mastery(Session.ShipIndex) / 100f : 1f;

        public static int HullPoints(int hull) => Mathf.RoundToInt(hull * More(Perk.ReinforcedHull) * MasteryFactor);
        public static int ShieldPoints(int shield) => Mathf.RoundToInt(shield * More(Perk.ShieldTuning) * MasteryFactor);
        public static int ShieldRechargeMs(int ms) => Mathf.RoundToInt(ms * Less(Perk.ShieldRecharge));

        /// <summary>The flight stats of the player's ship (Thrusters: handling; Afterburner: boost recharge; Long Boost: its
        /// duration), both flight styles.</summary>
        public static void ApplyFlight(Flight.FlightStats fs)
        {
            if (fs == null || !PerksOn) return;
            float handling = More(Perk.Thrusters), recharge = Less(Perk.Afterburner), duration = More(Perk.BoostDuration);
            fs.handling *= handling;
            foreach (var s in new[] { fs.original, fs.free })
            {
                if (s == null) continue;
                s.agility *= handling;
                s.boostRechargeMs = Mathf.RoundToInt(s.boostRechargeMs * recharge);
                s.boostDurationMs = Mathf.RoundToInt(s.boostDurationMs * duration);
            }
            fs.agility *= handling;
            fs.boostRechargeMs = Mathf.RoundToInt(fs.boostRechargeMs * recharge);
            fs.boostDurationMs = Mathf.RoundToInt(fs.boostDurationMs * duration);
        }

        /// <summary>The Navigator's cells for a jump of 'cells' (never below one when there was a cost).</summary>
        public static int JumpCells(int cells) => cells <= 0 ? cells : Math.Max(1, Mathf.CeilToInt(cells * Less(Perk.Navigator)));
    }
}
