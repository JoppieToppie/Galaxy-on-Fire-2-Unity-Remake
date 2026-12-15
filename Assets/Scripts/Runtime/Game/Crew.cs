// Crew.cs
// Remake (the user's design 2026-11-29, per-game rule "Crew", SavedGameRules.Crew, off = the original's bar wingmen only):
// pilots the player keeps (Session.CrewMembers, at most MaxSlots with the hired guns, Session.Wingmen). Hired at a bar
// (AgentOffer.Crew) for a signing fee and paid flight time; they fly next to the player in the ship the player buys and
// equips for them (the hangar's Crew page: Crew.BeginEdit swaps the flown ship's state for theirs), gain the player's kind
// of experience and skills as they fly, and die for good. Unpaid they wait GraceMs of flight time, then leave: their ship
// goes to the Kaamo Club when owned, else it and its gear are sold for the player at half price.
// Numbers from Reference/tools/crew/crewsim.py (raider fights with NpcTables' hulls and guns, the mission pay of
// AgentGenerator.CreateMission): a crew member's wage is ~8 % of an hour's income at their level, a raised pilot fights
// far better than a bar hire of the same level, and a pilot in a starting hull past level ~8 dies within the hour. Plain C#.

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Crew
    {
        /// <summary>The original's most: a bar contract brings the agent and 0-2 friends (Level::createWingmen spawns 3 at most).</summary>
        public static Modding.CrewModRules Rules => Modding.ModContent.CrewRules;
        public static int MaxSlots => Rules.maxCrew;
        public static int MaximumLevel => Rules.maximumLevel <= 0 ? Session.MaxRank : Mathf.Min(Session.MaxRank, Rules.maximumLevel);
        public static int MaximumSkill => Rules.skillMaximum;
        public static int SharedLimit => Rules.maxCompanions;
        public static bool SharesWingmen => Rules.sharedSlots;
        public static int WingmanRoom => !Enabled || !SharesWingmen ? int.MaxValue :
            Mathf.Max(0, SharedLimit - Session.CrewMembers.Count - Session.Wingmen.Count);
        public static int Capacity(int crew, int wingmen) => Mathf.Max(0, Mathf.Min(MaxSlots - crew,
            SharesWingmen ? SharedLimit - crew - wingmen : int.MaxValue));
        public static bool CanHire(Agent a) => Enabled && a != null && !a.accepted && a.offer == AgentOffer.Crew &&
            FreeSlots > 0 && CanRecruit(a.station) && System.Array.IndexOf(Rules.recruitmentSpecies, a.race) >= 0;
        public static bool CanRecruit(int station) => Enabled && (station != 108 || Rules.allowKaamoRecruitment) &&
            Session.Rank >= Rules.minimumRank && (Session.FreePlay || Session.CampaignMission >= Rules.campaignUnlock);
        /// <summary>Unpaid crew wait this much flight time before they leave.</summary>
        public static float GraceMs => Rules.graceMinutes * 60000f;
        /// <summary>The first paid block (bar hire) and the top-ups, minutes of flight.</summary>
        public static readonly int[] Blocks = { 30, 60, 120 };
        public static int HireMinutes => Rules.hireMinutes;
        /// <summary>A notice at docking when less than this much paid time is left.</summary>
        public static float LowPayMs => Rules.lowPayMinutes * 60000f;

        public static bool Enabled => Settings.CrewRule;
        /// <summary>Slots left for a hire (crew and hired guns share them).</summary>
        public static int FreeSlots => Capacity(Session.CrewMembers.Count, Session.Wingmen.Count);

        // ---- level, skills, titles ------------------------------------------------------------------------------

        public static int LevelOf(float xp)
        {
            int r = 1;
            for (int i = 1; i <= Session.MaxRank; i++) if (xp >= Session.RankStartXp(i)) r = i;
            return r;
        }

        /// <summary>The level's share of the way to the next (0..1; 1 at the top).</summary>
        public static float Progress(CrewMember m)
        {
            int l = m.Level;
            if (l >= MaximumLevel) return 1f;
            float a = Session.RankStartXp(l), b = Session.RankStartXp(l + 1);
            return Mathf.Clamp01((m.xp - a) / Mathf.Max(1f, b - a));
        }

        /// <summary>A skill can't pass 3 + level / 2 (10 from level 14): a bar hire's skills stay low, a raised pilot's grow.</summary>
        public static int SkillCap(int level) => Mathf.Min(Rules.skillMaximum, Rules.skillBase + level / Rules.skillLevelsPerPoint);

        /// <summary>Their guns: 50 % of the item's damage at gunnery 1 .. 80 % at 10.</summary>
        public static float GunFactor(int gunnery) => Rules.gunMinimum + (Rules.gunMaximum - Rules.gunMinimum) * SkillShare(gunnery);
        static float SkillShare(int skill) => MaximumSkill <= 1 ? 0f : (Mathf.Clamp(skill, 1, MaximumSkill) - 1f) / (MaximumSkill - 1);
        /// <summary>Piloting: the hull takes up to 25 % fewer hits (as a bigger hull).</summary>
        public static float HullFactor(int piloting) => 1f / (1f - Rules.hullDamageReduction * SkillShare(piloting));
        /// <summary>Nerve: below this share of the hull they break off to mend (0 = they fight on to the end).</summary>
        public static float RetreatShare(int nerve) => nerve < Rules.retreatMinimumNerve ? 0f : Mathf.Clamp01(Rules.retreatBase + Rules.retreatPerNerve * Mathf.Min(MaximumSkill, nerve));

        static readonly float[] TitleHours = { 1f, 3f, 8f, 20f };
        static readonly string[] TitleKeys = { "crewTitle0", "crewTitle1", "crewTitle2", "crewTitle3", "crewTitle4" };
        static readonly string[] TitleTexts = { "Unknown", "Rookie", "Regular", "Veteran", "Old friend" };

        public static int TitleIndex(CrewMember m)
        {
            float h = m.flownMs / 3600000f;
            int i = 0;
            while (i < TitleHours.Length && h >= TitleHours[i]) i++;
            return i;
        }

        public static string Title(CrewMember m) { int i = TitleIndex(m); return Localization.Extra(TitleKeys[i], TitleTexts[i]); }

        // ---- pay ---------------------------------------------------------------------------------------------------

        /// <summary>The difficulty's pay factor: Easy 0.8, Normal 1, Hard 1.25, Extreme 1.6 (the shops' prices don't change with
        /// it, the danger does).</summary>
        public static float DifficultyPay => Rules.difficultyPay[Session.Difficulty < 0.25f ? 0 : Session.Difficulty < 0.75f ? 1 : Session.Difficulty < 1.25f ? 2 : 3];

        /// <summary>Loyalty: 2 % off per hour flown together, at most 25 %.</summary>
        public static float Loyalty(CrewMember m) => m == null ? 0f : Mathf.Min(Rules.maximumLoyalty, Rules.loyaltyPerHour * m.flownMs / 3600000f);

        /// <summary>Credits per flight minute: ~8 % of what an hour of missions pays at that level (crewsim.py).</summary>
        public static int WagePerMinute(int level, CrewMember m = null)
        {
            double w = (Rules.baseWage + Rules.wageLevelCubed * (double)level * level * level) * DifficultyPay * Rules.wageMultiplier * (1f - Loyalty(m));
            return (int)Math.Min(1000000, Math.Max(Rules.minimumWage, Math.Round(w / 10.0) * 10.0));
        }

        /// <summary>A block of paid flight time (a contract extension); 120 minutes at 10 % off.</summary>
        public static int BlockPrice(int level, int minutes, CrewMember m = null) =>
            (int)Math.Min(1000000000, Math.Round(WagePerMinute(level, m) * (double)Math.Max(0, minutes) * (minutes >= Rules.longBlockMinutes ? 1.0 - Rules.longBlockDiscount : 1.0) / 50.0) * 50.0);

        /// <summary>The bar's price: a signing fee of 15 minutes' wage and the first HireMinutes.</summary>
        public static int HirePrice(int level) => BlockPrice(level, Rules.signingMinutes) + BlockPrice(level, HireMinutes);

        /// <summary>Paid flight time is capped (the user's choice 2026-11-29): no buying hours ahead at a low level's wage.</summary>
        public static int MaxPaidMinutes => Rules.maxPaidMinutes;

        /// <summary>How many of 'minutes' fit under MaxPaidMinutes (whole minutes; 0 = fully paid).</summary>
        public static int ExtendableMinutes(CrewMember m, int minutes) =>
            m == null ? 0 : Mathf.Clamp(Mathf.FloorToInt((MaxPaidMinutes * 60000f - m.paidMs) / 60000f), 0, minutes);

        /// <summary>Their unused paid time's worth, as paid (CrewMember.paidValue): given back on dismissal (Leave), not on
        /// death.</summary>
        public static long Refund(CrewMember m) => m == null || m.paidMs <= 0f ? 0 : (long)Math.Round(m.paidValue * (double)Rules.dismissalRefund);

        /// <summary>More paid flight time, up to MaxPaidMinutes (the price of the minutes that fit). False when fully paid or
        /// too dear.</summary>
        public static bool Extend(CrewMember m, int minutes)
        {
            if (!Enabled) return false;
            minutes = ExtendableMinutes(m, minutes);
            if (minutes <= 0) return false;
            int price = BlockPrice(m.Level, minutes, m);
            if (Session.Credits < price) return false;
            Session.Credits -= price;
            m.paidMs += minutes * 60000f;
            m.paidValue += price;
            m.graceMs = GraceMs;
            m.unpaidSaid = m.lowPaySaid = false;
            return true;
        }

        // ---- hiring --------------------------------------------------------------------------------------------------

        /// <summary>A bar visitor's level: the player's, 0-3 lower (1.5 on average), at least 1.</summary>
        public static int OfferLevel(Func<int, int> random) => Mathf.Clamp(Session.Rank - random(Rules.offerRankBelow + 1), 1, MaximumLevel);

        /// <summary>The pilot the agent is: name, face and race, the offered level, starting skills and a starting ship (a
        /// cheap hull and a gun or two of their tier), from a generator seeded by the agent so the bar shows what joins.</summary>
        public static CrewMember FromAgent(Database db, Agent a)
        {
            var rng = new System.Random(Seed(a));
            int level = Mathf.Clamp(a.crewLevel, 1, MaximumLevel);
            var m = new CrewMember
            {
                id = NextId(), name = a.name, race = a.race, male = a.male,
                portrait = a.portrait != null ? (int[])a.portrait.Clone() : new int[5],
                xp = Session.RankStartXp(level), voice = rng.Next(1 << 20), paidMs = HireMinutes * 60000f, paidValue = BlockPrice(level, HireMinutes), graceMs = GraceMs,
            };
            // 2 + level / 4 points over the 1s, within the level's cap: an "unknown" whatever the level
            for (int p = Rules.startingSkillPoints + level / Rules.startingSkillLevelsPerPoint; p > 0; p--) AddSkill(m, rng.Next(3), level);
            m.ship = a.crewShip >= 0 && db.Ship(a.crewShip) != null ? a.crewShip : StartingShip(db, rng);   // (a mod crew's, "crewChance")
            m.equipment = StartingGear(db, m.ship, level, rng);
            return m;
        }

        static int Seed(Agent a) => unchecked((a.name ?? "").GetHashCode() * 31 + a.station * 7 + a.crewLevel);

        static int NextId() => Session.CrewMembers.Count == 0 ? 1 : Session.CrewMembers.Max(c => c.id) + 1;

        /// <summary>A hull from the cheapest of the dealers' (16 200 - 60 000 credits, a named one) with a primary slot.</summary>
        public static int StartingShip(Database db, System.Random rng)
        {
            var pool = db.Ships.Where(s => s != null && s.price >= Rules.minimumStartingShipPrice && s.price <= Rules.maximumStartingShipPrice && s.slots != null && s.slots.primary > 0
                                           && !string.IsNullOrEmpty(s.name) && s.name != "-").ToList();   // (13-15: NPC-only hulls)
            if (pool.Count == 0) pool = db.Ships.Where(s => s != null && s.price > 0).OrderBy(s => s.price).Take(5).ToList();
            return pool.Count > 0 ? pool[rng.Next(pool.Count)].index : 0;
        }

        /// <summary>One gun of tech level 1 .. 2 + level / 6 (no EMP); from level 10 a light armour plating too.</summary>
        public static List<ItemStack> StartingGear(Database db, int ship, int level, System.Random rng)
        {
            var gear = new List<ItemStack>();
            int tech = 2 + level / 6;
            var guns = db.Items.Where(i => i != null && i.TypeId == 0 && i.techLevel <= tech && i.Attr(9) > 0 && i.occurrence > 0 && i.index < 232).ToList();
            if (guns.Count > 0) gear.Add(new ItemStack(guns[rng.Next(guns.Count)].index, 1) { slot = 1 });
            int primaries = db.Ship(ship)?.slots?.primary ?? 1;
            if (level >= 6 && primaries > 1 && guns.Count > 0) gear.Add(new ItemStack(guns[rng.Next(guns.Count)].index, 1) { slot = 2 });
            if (level >= 10 && db.Item(55) != null) gear.Add(new ItemStack(55, 1) { slot = 1 });   // E2 Exoclad
            return gear;
        }

        public static CrewMember Hire(Database db, Agent a)
        {
            if (!CanHire(a)) return null;
            var m = FromAgent(db, a);
            Session.CrewMembers.Add(m);
            Session.WingmenHired++;
            Modding.ModScripts.Raise("crewHired", m);   // the mod scripts
            return m;
        }

        // ---- experience ---------------------------------------------------------------------------------------------

        /// <summary>Experience, at most up to the player's own level. True = a new level (a skill point or two).</summary>
        public static bool AddXp(CrewMember m, float amount)
        {
            if (m == null || amount <= 0f || !Enabled) return false;
            amount *= Rules.xpMultiplier;
            int cap = Rules.capAtPlayerRank ? Mathf.Min(MaximumLevel, Mathf.Max(1, Session.Rank)) : MaximumLevel;
            float max = cap >= Session.MaxRank ? Session.RankStartXp(Session.MaxRank) : Session.RankStartXp(cap + 1) - 0.01f;
            int before = m.Level;
            double total = m.xp + m.xpRemainder + amount;
            m.xp = Mathf.Max(m.xp, (float)Math.Min(max, total));
            m.xpRemainder = total >= max ? 0 : total - m.xp;
            int after = m.Level;
            for (int l = before + 1; l <= after; l++) GainLevel(m, l);
            if (after > before) Modding.ModScripts.Raise("crewLevelUp", m, after);
            return after > before;
        }

        /// <summary>A kill of their own (+1, as the player's), the player's kill while they fly (+0.5), a flight minute (+1/4).</summary>
        public static bool OnKill(CrewMember m) { if (m == null) return false; m.kills++; m.gunneryUse++; return AddXp(m, Rules.killXp); }
        public static bool OnAssist(CrewMember m) => AddXp(m, Rules.assistXp);
        public static float XpPerFlightMs => Rules.flightXpPerMinute / 60000f;

        /// <summary>A level: one point to the skill used most since the last, one to a random one (each within the cap).</summary>
        static void GainLevel(CrewMember m, int level)
        {
            int used = m.gunneryUse >= m.pilotingUse && m.gunneryUse >= m.nerveUse ? 0 : m.pilotingUse >= m.nerveUse ? 1 : 2;
            for (int i = 0; i < Rules.skillPointsPerLevel; i++) AddSkill(m, i == 0 ? used : UnityEngine.Random.Range(0, 3), level);
            m.gunneryUse = m.pilotingUse = m.nerveUse = 0;
        }

        static void AddSkill(CrewMember m, int which, int level)
        {
            int cap = SkillCap(level);
            for (int k = 0; k < 3; k++)
            {
                int s = (which + k) % 3;
                if (s == 0 && m.gunnery < cap) { m.gunnery++; return; }
                if (s == 1 && m.piloting < cap) { m.piloting++; return; }
                if (s == 2 && m.nerve < cap) { m.nerve++; return; }
            }
        }

        // ---- flight ---------------------------------------------------------------------------------------------------

        /// <summary>Who launches with the player: the paid ones, in list order, in the slots the hired guns leave.</summary>
        public static List<CrewMember> Flying() => Enabled ? Session.CrewMembers.Where(c => c.Paid && c.ship >= 0).Take(Mathf.Max(0, SharesWingmen ? Mathf.Min(MaxSlots, SharedLimit - Session.Wingmen.Count) : MaxSlots)).ToList() : new List<CrewMember>();

        /// <summary>A frame of flight: the paid ones' clock, time together and experience; the unpaid ones' wait.</summary>
        public static List<CrewMember> Tick(float dtMs, IList<CrewMember> flying)
        {
            if (!Enabled || dtMs <= 0f) return null;
            List<CrewMember> levelled = null;
            foreach (var m in Session.CrewMembers)
            {
                if (flying != null && flying.Contains(m))
                {
                    float left = Mathf.Max(0f, m.paidMs - dtMs);
                    m.paidValue = m.paidMs > 0f ? m.paidValue * left / m.paidMs : 0f;   // the unused time's worth, flown off
                    m.paidMs = left;
                    m.flownMs += dtMs;
                    if (AddXp(m, dtMs * XpPerFlightMs)) (levelled ??= new List<CrewMember>()).Add(m);
                }
                else if (!m.Paid) m.graceMs = Mathf.Max(0f, m.graceMs - dtMs);
            }
            return levelled;
        }

        /// <summary>Hull in flight: an NPC hull of their level (NpcTables.Hull without the difficulty) + twice the ship's armour
        /// and its armour plating, times the piloting factor; at least 300.</summary>
        public static int Hull(Database db, CrewMember m)
        {
            int level = m.Level, campaign = Mathf.Min(42, Session.CampaignMission);
            float hp = 4 * campaign + 14 * level + 20 + Rules.armorMultiplier * ShipArmor(db, m);
            return Mathf.Max(300, Mathf.RoundToInt(hp * HullFactor(m.piloting)));
        }

        /// <summary>Their ship's armour as the hangar shows the player's: the hull's (+40 per hull upgrade) + the plating.</summary>
        public static int ShipArmor(Database db, CrewMember m)
        {
            int armor = Modding.KitRules.Armor(db.Ship(m.ship), 0) + 40 * Session.ModLevel(m.mods, 0);
            var plate = m.equipment.Select(e => db.Item(e.item)).FirstOrDefault(i => i != null && i.categoryId == 10);
            return armor + (plate != null ? plate.Attr(20) : 0);
        }

        /// <summary>Shield: twice the mounted shield's capacity, recharging over its time.</summary>
        public static (int capacity, float rechargeMs) Shield(Database db, CrewMember m)
        {
            var s = m.equipment.Select(e => db.Item(e.item)).FirstOrDefault(i => i != null && i.categoryId == 9);
            return s == null ? (0, 0f) : (Mathf.RoundToInt(Rules.shieldMultiplier * s.Attr(18)), Mathf.Max(5000f, s.Attr(19)));
        }

        /// <summary>The guns they fire: the mounted primaries as one gun (the best one's look and reload, the sum of their
        /// damage a second), and the first secondary; the damage at their gunnery's share. A weapon mod (sort 28, the Nirai
        /// Overdrive / Overcharge) works as the player's (WeaponSystem, Ship::refreshValue: the last mounted one): the reload x
        /// (1 - attr 39 / 100), the damage x (1 + attr 40 / 100).</summary>
        public static (int item, float damage, float reloadMs) Primary(Database db, CrewMember m)
        {
            int best = -1; float dps = 0f, bestDps = 0f, reload = 0f, reloadF = 1f, damageF = 1f;
            foreach (var e in m.equipment)
            {
                var it = db.Item(e.item);
                if (it != null && it.categoryId == 28) { reloadF = 1f - it.Attr(39) / 100f; damageF = 1f + it.Attr(40) / 100f; }
                if (it == null || it.TypeId != 0) continue;
                float r = Mathf.Max(50f, it.Attr(11)), d = it.Attr(9) * 1000f / r;
                dps += d;
                if (best < 0 || d > bestDps) { best = it.index; bestDps = d; reload = r; }
            }
            return best < 0 ? (-1, 0f, 0f) : (best, dps * reload / 1000f * GunFactor(m.gunnery) * damageF, Mathf.Max(50f, reload * reloadF));
        }

        /// <summary>Their mounted turret items (category 8), in mount order: on their ship's turret mounts in flight
        /// (SpawnSpec.turretItems, NpcMountedTurrets), as the player's ship carries them.</summary>
        public static List<int> Turrets(Database db, CrewMember m)
        {
            var list = new List<int>();
            if (m?.equipment != null) foreach (var e in m.equipment) if (db.Item(e.item)?.categoryId == 8) list.Add(e.item);
            return list;
        }

        public static (int item, float damage) Secondary(Database db, CrewMember m)
        {
            foreach (var e in m.equipment)
            {
                var it = db.Item(e.item);
                if (it != null && it.TypeId == 1 && it.Attr(9) > 0) return (it.index, it.Attr(9) * GunFactor(m.gunnery));
            }
            return (-1, 0f);
        }

        // ---- crew-only orders (the user's request 2026-11-29: "helping with asteroid mining etc.", not the hired guns) ----

        /// <summary>The flight menu's crew orders (NpcShip.WingmanCommand): form up, mine asteroids, collect cargo, cover
        /// (the locked friend, else the player), guard (the locked object, else the spot), fall back, salvage a derelict, haul
        /// (sell their hold at the orbit's station and come back); and the toggles (Traffic.CommandWingmen, CrewMember's
        /// holdMissiles / holdFire / holdGear).</summary>
        public const int OrderFormUp = 4, OrderMine = 5, OrderCollect = 6, OrderMissiles = 7, OrderCover = 8, OrderGuard = 9,
                         OrderFallBack = 10, OrderSalvage = 11, OrderHaul = 12, OrderHoldFire = 13, OrderGear = 14;

        /// <summary>The flight menu's addressee (the user's wish: "pilot 1 mines while 2 and 3 cover you"): null = the whole
        /// crew (and the hired guns, for the orders they know). Not saved.</summary>
        public static CrewMember OrdersTo;

        public static bool IsToggle(int order) => order == OrderMissiles || order == OrderHoldFire || order == OrderGear;

        /// <summary>A toggle's state for one pilot: true = held (missiles, fire, equipment).</summary>
        public static bool Held(CrewMember m, int order) => m != null && (order == OrderMissiles ? m.holdMissiles
                                                                       : order == OrderHoldFire ? m.holdFire : order == OrderGear && m.holdGear);

        /// <summary>A toggle for these pilots: held for all of them unless all of them hold it already (then released).</summary>
        public static void Toggle(IList<CrewMember> pilots, int order)
        {
            bool hold = pilots.Any(m => !Held(m, order));
            foreach (var m in pilots)
            {
                if (order == OrderMissiles) m.holdMissiles = hold;
                else if (order == OrderHoldFire) m.holdFire = hold;
                else if (order == OrderGear) m.holdGear = hold;
            }
        }

        /// <summary>A crew pilot's salvage of a derelict (Settings.DerelictWrecks) takes this long at the wreck, less 2 s a
        /// piloting point (at least 12 s); the player's hacking game is quicker and also finds blueprints.</summary>
        public static float SalvageMs(CrewMember m) => Rules.salvageTimeMultiplier * Mathf.Max(12000f, 40000f - 2000f * (m?.piloting ?? 0));

        /// <summary>Haul: docked this long at the station before they fly back.</summary>
        public static float HaulDockedMs => Rules.haulDockSeconds * 1000f;

        /// <summary>Haul: their hold's goods sold at that station's prices (or stored at the owned Kaamo Club), as the hangar's
        /// SELL ALL CARGO does (commodities only: their missiles and gear stay). The credits are the player's.</summary>
        public static (int units, long credits, bool stored) SellHold(Database db, CrewMember m, int station)
        {
            var stock = Session.RecentStations.Find(s => s.station == station);
            if (m == null || stock == null || HoldLoad(m) <= 0) return (0, 0, false);
            if (KaamoClub.StorageAt(station)) stock.items = station == Valkyrie.Station ? Session.ValkyrieItems : Session.KaamoItems;
            var partner = CargoPartner;
            long before = Session.Credits;
            int units = 0;
            bool stored = false;
            SwapCargoWith(m);
            try
            {
                var h = new Hangar(db, stock);
                stored = h.Storage;
                units = h.SellAllCommodities();
            }
            finally
            {
                EndCargoSwap();
                if (partner != null) SwapCargoWith(partner);
            }
            return (units, Session.Credits - before, stored);
        }

        /// <summary>Their mounted drill (category 19), null = none: mining needs one, as the player's does.</summary>
        public static ItemData Drill(Database db, CrewMember m)
        {
            if (m == null) return null;
            foreach (var e in m.equipment) if (db.Item(e.item) is ItemData it && it.categoryId == 19) return it;
            return null;
        }

        /// <summary>A crew pilot's mining: one tonne every this many ms at the rock, 4 s less 250 ms per drill tech level
        /// (at least 1.5 s), about a third of the player's minigame rate.</summary>
        public static float MineTickMs(ItemData drill) => Rules.miningTimeMultiplier * Mathf.Max(1500f, 4000f - 250f * (drill?.techLevel ?? 0));

        /// <summary>What one rock gives a crew pilot before it breaks up: class D (quality 4) 6 t .. A (7) 15 t, under half
        /// a perfect run of the player's (D 14 .. A 37).</summary>
        public static int RockTonnes(int quality) => Mathf.RoundToInt(Rules.miningYieldMultiplier * (6 + 3 * Mathf.Clamp(quality - 4, 0, 3)));

        public static int RockTonnes(int quality, ItemData drill)
        {
            if (drill == null || drill.Attr(33) <= 0) return RockTonnes(quality);
            float tonnes = 0f;
            for (int i = 0; i < Mathf.Clamp(quality, 4, 7); i++)
                tonnes += Flight.MiningGame.OreRate(i, drill.Attr(33) / 100f) * Flight.MiningGame.LayerMs / 1000f;
            return Mathf.Max(RockTonnes(quality), Mathf.FloorToInt(tonnes * Rules.miningYieldMultiplier));
        }

        /// <summary>Killed in action: gone for good, with the ship and its gear; their hold as Settings.CrewCargoDrop says
        /// ('dropped': the crates' stacks). Returns the tonnes lost with it.</summary>
        public static int Died(CrewMember m) => Died(m, out _);

        public static int Died(CrewMember m, out List<ItemStack> dropped)
        {
            dropped = Dropped(m, Settings.CrewCargoDrop);
            int lost = HoldLoad(m) - dropped.Sum(s => s.amount);
            Session.CrewMembers.Remove(m);
            Session.CrewLost++;
            Modding.ModScripts.Raise("crewDied", m);
            return lost;
        }

        // ---- the crew's holds (the user's choice 2026-11-29: each ship's own, moved between in the hangar) -------------
        // A crew ship's hold is theirs (CrewMember.cargo, saved): what they mine or collect goes in, their missiles reload from
        // it, the hangar's crew hold mode moves goods between it and the player's (Hangar.TransferTo), it is lost with them.

        /// <summary>Their ship's hold size (its cargo, hold upgrades and compression; the ship being equipped by its live gear).</summary>
        public static int HoldOf(Database db, CrewMember m)
        {
            if (m == null) return 0;
            bool live = Editing != null && EditingMember == m;
            int ship = live ? Session.ShipIndex : m.ship;
            if (ship < 0 || db.Ship(ship) == null) return 0;
            return Shop.ShipCargo(db, ship, Session.ModLevel(live ? Session.ShipMods : m.mods, 1), live ? Session.Equipment : m.equipment);
        }

        /// <summary>What of a dead pilot's hold drops as crates: all of it, half of each stack (rounded up), or none.</summary>
        public static List<ItemStack> Dropped(CrewMember m, int mode)
        {
            var list = new List<ItemStack>();
            if (m?.cargo == null || mode == Settings.CrewCargoNone) return list;
            foreach (var s in m.cargo)
                if (s != null && s.amount > 0) list.Add(new ItemStack(s.item, mode == Settings.CrewCargoAll ? s.amount : (s.amount + 1) / 2));
            return list;
        }

        public static int HoldLoad(CrewMember m)
        {
            int n = 0;
            if (m?.cargo != null) foreach (var s in m.cargo) n += Math.Max(0, s.amount);
            return n;
        }

        public static int HoldFree(Database db, CrewMember m) => Math.Max(0, HoldOf(db, m) - HoldLoad(m));

        /// <summary>Up to 'amount' of 'item' into their hold, as far as it has room (in item order). Returns the units added.</summary>
        public static int AddToHold(Database db, CrewMember m, int item, int amount)
        {
            int n = Math.Min(amount, HoldFree(db, m));
            if (n <= 0 || db.Item(item) == null) return 0;
            var row = m.cargo.Find(s => s.item == item);
            if (row != null) { row.amount += n; return n; }
            int at = m.cargo.FindIndex(s => s.item > item);
            m.cargo.Insert(at < 0 ? m.cargo.Count : at, new ItemStack(item, n));
            return n;
        }

        /// <summary>A crate's loot into their hold (the Collect cargo order), as far as it has room; the crate's race minds as
        /// it minds the player's beam (Standing::applyStealCargo, not for jettisoned cargo). The (item, units) taken.</summary>
        public static List<(int item, int units)> TakeLoot(Database db, CrewMember m, List<ItemStack> loot, bool jettisoned, int race)
        {
            var taken = new List<(int, int)>();
            foreach (var s in loot)
            {
                if (s.amount <= 0) continue;
                int n = AddToHold(db, m, s.item, s.amount);
                if (n <= 0) break;
                s.amount -= n;
                if (jettisoned) Career.RecoverCost(s, n);
                taken.Add((s.item, n));
            }
            if (taken.Count > 0 && !jettisoned) GoF2Remake.Flight.Standing.ApplyDelict(race, 2);
            return taken;
        }

        /// <summary>Their mounted launcher's rounds topped up from their hold (all of that item in it). False = none left.</summary>
        /// <summary>Their first mounted item of this kind (Shop.KindOf: 37 repair beam, 43 shield injector, 27 emergency system).</summary>
        public static ItemData Mounted(Database db, CrewMember m, int kind)
        {
            if (m?.equipment == null) return null;
            foreach (var e in m.equipment) if (db.Item(e.item) is ItemData it && Shop.KindOf(it) == kind) return it;
            foreach (var e in db.BuiltInItems(m.ship)) if (db.Item(e.item) is ItemData built && Shop.KindOf(built) == kind) return built;
            return null;
        }

        public static int HoldCount(CrewMember m, int item)
        {
            int n = 0;
            if (m?.cargo != null) foreach (var s in m.cargo) if (s.item == item) n += Math.Max(0, s.amount);
            return n;
        }

        /// <summary>Up to 'units' of 'item' out of their hold; returns how many.</summary>
        public static int TakeFromHold(CrewMember m, int item, int units)
        {
            int taken = 0;
            if (m?.cargo == null) return 0;
            foreach (var s in m.cargo)
            {
                if (s.item != item || taken >= units) continue;
                int t = Math.Min(units - taken, Math.Max(0, s.amount));
                s.amount -= t;
                taken += t;
            }
            m.cargo.RemoveAll(s => s.amount <= 0);
            return taken;
        }

        public static bool ReloadSecondary(CrewMember m, ItemStack mounted)
        {
            if (m == null || mounted == null) return false;
            var row = m.cargo.Find(s => s.item == mounted.item && s.amount > 0);
            if (row != null) { mounted.amount += row.amount; m.cargo.Remove(row); }
            return mounted.amount > 0;
        }

        // ---- leaving --------------------------------------------------------------------------------------------------

        /// <summary>They leave (dismissed, or unpaid too long): the ship to the Kaamo Club with its gear when owned and none of
        /// its type is there, else ship and gear sold for the player at half price. Returns what happened, for a notice.</summary>
        public static string Leave(Database db, CrewMember m)
        {
            // their unused paid time back (the user's wish: a dismissal is fair; a death isn't refunded)
            long refund = Refund(m);
            Session.Credits += refund;
            m.paidValue = 0f;
            string text = LeaveShip(db, m);
            return refund > 0 ? text + " " + string.Format(Localization.Extra("crewRefund", "Unused paid time refunded: {0}."), GameNames.Credits(refund)) : text;
        }

        static string LeaveShip(Database db, CrewMember m)
        {
            Session.CrewMembers.Remove(m);
            Modding.ModScripts.Raise("crewLeft", m);
            if (m.ship < 0 || db.Ship(m.ship) == null) return string.Format(Localization.Extra("crewLeft", "{0} left your crew."), m.name);
            string shipName = GameNames.Ship(m.ship);
            if (KaamoClub.HasStorage && KaamoClub.Store(m.ship, 0, m.mods, m.equipment.Where(e => !e.builtIn).ToList()))
            {
                KaamoClub.AddToStorage(m.cargo);   // their hold's goods into the club's storage with the ship
                return string.Format(KaamoClub.HomeIsValkyrie ? Localization.Extra("crewLeftStoredValkyrie", "{0} left your crew. Their {1} is parked on the Valkyrie.")
                    : Localization.Extra("crewLeftStored", "{0} left your crew. Their {1} is parked in the Kaamo Club."), m.name, shipName);
            }
            long value = (long)((db.Ship(m.ship)?.price ?? 0) * (double)Rules.liquidationFraction);
            foreach (var e in m.equipment)
                if (!e.builtIn && db.Item(e.item) is ItemData it) value += (long)(AgentGenerator.SinglePrice(it) * (double)Rules.liquidationFraction) * Math.Max(1, Hangar.UnitsOf(db, e));
            foreach (var e in m.cargo)
                if (db.Item(e.item) is ItemData it) value += (long)(AgentGenerator.SinglePrice(it) * (double)Rules.liquidationFraction) * Math.Max(0, e.amount);
            Session.Credits += value;
            return string.Format(Localization.Extra("crewLeftSold", "{0} left your crew. Their {1} and its gear were sold for {2}."), m.name, shipName, GameNames.Credits(value));
        }

        /// <summary>At docking: the notices about pay (out of paid time, a few minutes left) and the unpaid who left.</summary>
        public static List<string> DockingNotices(Database db)
        {
            var notes = new List<string>();
            if (!Enabled) return notes;
            foreach (var m in Session.CrewMembers.ToList())
            {
                if (!m.Paid && m.graceMs <= 0f) { notes.Add(Leave(db, m)); continue; }
                if (!m.Paid && !m.unpaidSaid)
                {
                    m.unpaidSaid = true;
                    notes.Add(string.Format(Localization.Extra("crewUnpaid", "{0}'s paid time is up. They wait in your crew list and leave after {1} of flight unless you extend their contract."),
                        m.name, Duration(m.graceMs)));
                }
                else if (m.Paid && m.paidMs < LowPayMs && !m.lowPaySaid)
                {
                    m.lowPaySaid = true;
                    notes.Add(string.Format(Localization.Extra("crewLowPay", "{0} has {1} of paid flight time left."), m.name, Duration(m.paidMs)));
                }
            }
            return notes;
        }

        /// <summary>"1 h 05 min" / "42 min".</summary>
        public static string Duration(float ms)
        {
            int min = Mathf.CeilToInt(Mathf.Max(0f, ms) / 60000f);
            return min >= 60 ? string.Format(Localization.Extra("durationHoursMin", "{0} h {1:00} min"), min / 60, min % 60)
                             : string.Format(Localization.Extra("durationMin", "{0} min"), min);
        }

        // ---- editing a crew ship in the hangar ------------------------------------------------------------------------
        // The hangar's Ship and Shop tabs work on Session's flown ship; while a crew member's ship is edited their ship is
        // put there and the player's own waits in Editing (the hold stays the player's: gear moves between it and theirs).

        /// <summary>The player's own ship while a crew ship is edited, null otherwise.</summary>
        static int savedSecondary;
        public static ParkedShip Editing { get; private set; }
        public static CrewMember EditingMember { get; private set; }

        public static void BeginEdit(Database db, CrewMember m)
        {
            if (Editing != null) EndEdit();
            savedSecondary = Session.SelectedSecondary;
            Editing = new ParkedShip
            {
                ship = Session.ShipIndex, equipment = Session.Equipment, mods = Session.ShipMods,
                hull = Session.PlayerHull, armor = Session.PlayerArmor, shield = Session.PlayerShield,
            };
            EditingMember = m;
            Session.ShipIndex = m.ship;
            Session.Equipment = m.equipment ?? new List<ItemStack>();
            Session.ShipMods = m.mods ?? new List<int>();
            Session.SelectedSecondary = -1;
            Hangar.SyncBuiltIn(db);
        }

        /// <summary>Their ship (maybe a new one, bought meanwhile) back to them, the player's back in the hangar.</summary>
        public static void EndEdit()
        {
            var p = Editing;
            if (p == null) return;
            var m = EditingMember;
            if (m != null)
            {
                m.ship = Session.ShipIndex;
                m.equipment = Session.Equipment;
                m.mods = Session.ShipMods;
            }
            Session.ShipIndex = p.ship;
            Session.Equipment = p.equipment ?? new List<ItemStack>();
            Session.ShipMods = p.mods ?? new List<int>();
            Session.PlayerHull = p.hull;
            Session.PlayerArmor = p.armor;
            Session.PlayerShield = p.shield;
            Session.SelectedSecondary = savedSecondary;
            Editing = null;
            EditingMember = null;
        }

        /// <summary>Runs 'action' with the player's own ship and hold in place (a save written while a crew ship is edited or a
        /// crew hold stands in for the player's).</summary>
        public static void WithPlayerShip(Action action)
        {
            if (Editing == null && CargoPartner == null) { action(); return; }
            var m = EditingMember;
            var partner = CargoPartner;
            EndCargoSwap();
            if (m != null) EndEdit();
            try { action(); }
            finally
            {
                if (m != null) BeginEdit(Database.Shared, m);
                if (partner != null) SwapCargoWith(partner);
            }
        }

        // ---- a crew hold to and from another (the user's wish: "from crew 1 to crew 2") --------------------------------
        // The hangar's crew hold mode moves goods between a pilot's hold (the Store) and Session.Cargo; with another pilot
        // picked ("With"), their hold stands in for the player's meanwhile (Shop.MaxLoad: theirs) and is put back after.

        /// <summary>The crew pilot whose hold stands in for the player's (Session.Cargo), null = the player's own.</summary>
        public static CrewMember CargoPartner { get; private set; }
        static List<ItemStack> playerCargo;

        public static void SwapCargoWith(CrewMember m)
        {
            EndCargoSwap();
            if (m == null) return;
            playerCargo = Session.Cargo;
            Session.Cargo = m.cargo ?? (m.cargo = new List<ItemStack>());
            CargoPartner = m;
        }

        public static void EndCargoSwap()
        {
            if (CargoPartner == null) return;
            CargoPartner.cargo = Session.Cargo;
            Session.Cargo = playerCargo ?? new List<ItemStack>();
            playerCargo = null;
            CargoPartner = null;
        }

        /// <summary>A new game or a loaded save: nothing is being edited.</summary>
        public static void Reset() { Editing = null; EditingMember = null; OrdersTo = null; CargoPartner = null; playerCargo = null; }

        // ---- radio --------------------------------------------------------------------------------------------------
        // Lines by kind; each pilot has two thirds of each kind (by 'voice'), so two of them don't say the same things.

        public const string Kill = "kill", Help = "help", Thanks = "thanks", Warn = "warn", LevelUp = "level", Mourn = "mourn",
                            Death = "death", Static = "static";
        /// <summary>A line now and then: one in three events, at most one crew line every QuietMs.</summary>
        public static float Chance => Rules.radioChance;
        public static float QuietMs => Rules.radioCooldownSeconds * 1000f;

        static readonly Dictionary<string, string[]> Lines = new Dictionary<string, string[]>
        {
            [Kill] = new[] { "Got one!", "Scratch that one.", "Target down.", "That's one less pirate.", "Splash one!", "Did you see that? Clean hit!" },
            [Help] = new[] { "I'm taking a beating here!", "Need some help over here!", "My hull won't take much more!", "They're all over me!" },
            [Thanks] = new[] { "Thanks, that one was on me.", "I owe you one.", "Good shot, boss!", "Phew. Thanks for the cover." },
            [Warn] = new[] { "Watch your six!", "One on your tail!", "Behind you!", "Break off, they're on you!" },
            [LevelUp] = new[] { "Feels like I'm finally getting the hang of this.", "I'm getting better at this, boss.", "Level {0}. Not bad, huh?", "Starting to feel like a real pilot." },
            [Mourn] = new[] { "{0}... no!", "We lost {0}.", "{0} is gone. Damn it.", "I'll miss {0}.", },
            [Death] = new[] { "Mayday, mayday! I'm going down!", "Help! I can't hold it together!", "No, no, no! Eject won't-", "Tell my family I-", "Hull's breaking up! Get me out of here!",
                              "I can't see! Everything's on fire!", "This is it, boss... it was an honour.", "Somebody help me!" },
            [Static] = new[] { "[static]", "[the channel goes silent]", "[only static on the channel]", "[signal lost]" },
        };

        public static int LineCount(string kind) => Lines.TryGetValue(kind, out var l) ? l.Length : 0;

        /// <summary>One of the pilot's lines of that kind (its Extra text "crew_{kind}{i}"), null = none.</summary>
        public static string Line(CrewMember m, string kind, Func<int, int> random)
        {
            if (!Lines.TryGetValue(kind, out var pool) || pool.Length == 0) return null;
            var mine = new List<int>();
            for (int i = 0; i < pool.Length; i++) if (kind == Death || kind == Static || m == null || ((m.voice >> i) * 7 + i) % 3 != 0) mine.Add(i);
            if (mine.Count == 0) mine.Add(0);
            int k = mine[random(mine.Count)];
            return Localization.Extra("crew_" + kind + k, pool[k]);
        }
    }
}
