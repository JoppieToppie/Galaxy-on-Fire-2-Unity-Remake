// CrewMember.cs
// Remake (the user's design 2026-11-29, per-game rule "Crew"): one pilot of the player's crew (Crew): who they are, their
// level and skills, their ship and its gear, their pay. Saved in SaveData.crew. Plain C#.

using System;
using System.Collections.Generic;

namespace GoF2Remake.Data
{
    [Serializable]
    public class CrewMember
    {
        public int id;
        public string name = "";
        public int race;
        public bool male = true;
        public int[] portrait = new int[5];
        /// <summary>Experience on the player's own scale (Session.RankStartXp): the level follows it.</summary>
        public float xp;
        [NonSerialized] internal double xpRemainder;
        /// <summary>Skills 1..10 (Crew.SkillCap): gunnery = their guns' share of the item's damage, piloting = a tougher hull
        /// (fewer hits), nerve = breaking off to mend before it is too late.</summary>
        public int gunnery = 1, piloting = 1, nerve = 1;
        /// <summary>What they did since the last level: the skill used most grows (Crew.GainLevel).</summary>
        public int gunneryUse, pilotingUse, nerveUse;
        public int ship = -1;
        public List<int> mods = new List<int>();
        public List<ItemStack> equipment = new List<ItemStack>();
        /// <summary>Their ship's own hold (Crew.HoldOf): what they mined or collected, spare missiles; lost with them.</summary>
        public List<ItemStack> cargo = new List<ItemStack>();
        /// <summary>Paid flight time left (ms); once 0, the time they wait unpaid before leaving (ms, flight time too).</summary>
        public float paidMs, graceMs = 7200000f; // legacy saves; newly hired pilots receive the configured grace time
        /// <summary>What the unused paid time cost (credits, falling as it is flown): Crew.Refund on dismissal.</summary>
        public float paidValue;
        /// <summary>Flight time together (ms): the title and the loyalty discount (Crew.Title, Crew.Loyalty).</summary>
        public float flownMs;
        public int kills;
        /// <summary>Picks this pilot's share of the radio lines (Crew.Line), so two pilots don't sound alike.</summary>
        public int voice;
        /// <summary>The docking notices already given: unpaid, a few minutes of pay left.</summary>
        public bool unpaidSaid, lowPaySaid;
        /// <summary>The flight menu's toggles for this pilot (Crew.Toggle): missiles kept in the launcher, no shooting at all,
        /// their equipment unused (repair beam, shield injector, emergency system).</summary>
        public bool holdMissiles, holdFire, holdGear;

        public int Level => Crew.LevelOf(xp);
        public bool Paid => paidMs > 0f;
    }
}
