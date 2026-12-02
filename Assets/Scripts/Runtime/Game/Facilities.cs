// Facilities.cs
// Remake-only (a player's suggestion on Discord, 2026-10-30: "investments to the station's local facilities"): a facility
// the player pays for at a station, which then makes one product of that station's own, kept there until collected.
//   slots        like the crew (the user's design 2026-11-30): one facility a slot, up to MaxSlots, each slot a building
//                licence the stations' owners sell (SlotPrices, none free), at any station of tech level 1 or more (not a mobile one; a mod's stations.json "facility"
//                decides for its station); Demolish frees a slot and pays DemolishRefund of what was spent back
//   product      each station offers up to ChoiceCount things of its own, picked from the station's number, so stations
//                differ: its kind (Kind: goods, consumables, gear, blueprint parts or, at a few stations, credits;
//                KindWeight), then items of that kind the shops stock, up to one tech level above the station's (gear
//                down to 3 below); the player picks one when building. No booze, waste, Buskat (the Kaamo Club's price),
//                plasma, blueprint-made items nor story goods; goods and consumables worth MinValue or more
//   output       worth ValuePerTech x (TechBase + tech level) credits an hour of playing time (Session.PlaySeconds) at tier 1, in units
//                of the product (gear GearRate, credits CreditsRate of that: no hauling or selling); tiers 2 / 3 make
//                TierRate times that
//   storage      StorageHours of output at most, then it stops until collected; never put into the hold by itself:
//                Collect takes as much as the hold has room for, the rest stays (credits go to the account)
//   cost         credits worth PaybackHours of tier 1's output and two construction goods from the hold; an upgrade
//                TierCost x the station's base price: each tier pays back slower than the one before (10 h, ~19 h, ~36 h);
//                the slots double in price, so the cap on facilities is also the cost ladder: the sixth alone takes
//                ~70 h of play to pay back (docs/notes/shop.md, the balance sim)
//   building     TierMinutes of playing time per tier, making nothing meanwhile
// Multiplayer: each player's own, kept in their game like their credits and hold (a dedicated server's profile; the
// upload checks, SaveGame.TryParse and NetProfiles' worth limit, guard them as the rest of the client-run economy).
// The numbers: docs/notes/shop.md "Station facilities".

using System.Collections.Generic;

namespace GoF2Remake.Data
{
    /// <summary>One station's facility (Session.Facilities, saved).</summary>
    [System.Serializable]
    public class Facility
    {
        public int station, item, tier;   // item: Facilities.CreditsItem for credits; tier 1..Facilities.MaxTier
        public int bay;                   // which of the station's spots: 0, or 0..Valkyrie.HomeBays - 1 at the Valkyrie
        public float readyAt;             // playing time (s) the construction or upgrade is done
        public float since;               // playing time (s) the output is counted from
        public float stored;              // units (credits) made and not collected
        public long invested;             // credits paid for it (its tiers): what Demolish pays a share of back
        public float wornSince;           // playing time (s) its wear counts from (built, upgraded or repaired; readyAt at the latest)
        public float breaksAt;            // playing time (s) it breaks down unless repaired before (Facilities.Broken)
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Facilities
    {
        public const int MaxTier = 3;
        /// <summary>Output a tier 1 facility is worth an hour: ValuePerTech x (TechBase + tech level). The base flattens
        /// the tech levels (with slots at any station, a plain x tech level sent every facility to tech level 10; now
        /// tech level 1 makes a third of tech level 10's, so a station on the player's own routes is worth it).</summary>
        static Modding.FacilityModRules Rules => Modding.ModContent.FacilityRules;
        public static int ValuePerTech => Rules.valuePerTech;
        public static int TechBase => Rules.techBase;
        public static float PaybackHours => Rules.paybackHours;
        public static float StorageHours => Rules.storageHours;
        public static float MinValue => Rules.minimumProductValue;
        public static float DemolishRefund => Rules.demolitionRefund;
        public const int MaxSlots = 6; // save format safety ceiling
        public static int SlotLimit => Rules.slotLimit;
        public static int ChoiceCount => Rules.choiceCount;
        /// <summary>The price of slot n (index 1..MaxSlots): a building licence, doubling, from ~4 hours of a tech level 10
        /// facility's output to a late-game goal (the user: "the station owners don't just allow you to build for free").</summary>
        static long[] SlotPrices => Rules.slotPrices;
        public static float GearRate => Rules.gearRate;
        public static float CreditsRate => Rules.creditsRate;
        public static float MaxUnitsPerHour => Rules.maxUnitsPerHour;
        static float[] TierRate => Rules.tierRate;
        static float[] TierCost => Rules.tierCost;
        static int[] TierMinutes => Rules.tierMinutes;
        public const int Electronics = 118, Nanotech = 121, MechanicalSupplies = 125, Hydraulics = 130;
        static readonly HashSet<int> NotMade = new HashSet<int> { 99, 109, 110, 115, 116, 117, 131, 201, 202, 203, 204, 205, 209, 210 };

        public enum Kind { Goods, Consumables, Gear, Parts, Credits }
        static int[] KindWeight => Rules.kindWeights;
        /// <summary>Facility.item of a facility that makes credits; NoProduct: a station without one.</summary>
        public const int CreditsItem = -1, NoProduct = -2;

        static float Now => Session.PlaySeconds;

        /// <summary>The game's rule (Settings.FacilitiesRule, part of the remake extras): off = the original, no Facility
        /// button anywhere; what was built stays saved and waits.</summary>
        public static bool Enabled => Settings.FacilitiesRule;

        public static Facility At(int station, int bay = 0) => Session.Facilities.Find(f => f.station == station && f.bay == bay);
        /// <summary>The spots a station has: one, Valkyrie.HomeBays at the rebuilt Valkyrie.</summary>
        public static int Bays(int station) => Valkyrie.IsHome(station) ? Valkyrie.HomeBays : 1;
        /// <summary>The first spot without a facility, -1 when all are taken.</summary>
        public static int FreeBay(int station)
        {
            for (int b = 0; b < Bays(station); b++) if (At(station, b) == null) return b;
            return -1;
        }

        /// <summary>The station's tech level; the rebuilt Valkyrie's own counts as the top one (HomeTech).</summary>
        static int TechOf(Database db, int station) => Valkyrie.IsHome(station) ? HomeTech : db.Stations.Find(s => s.index == station)?.techLevel ?? 0;
        const int HomeTech = 10;

        /// <summary>A station that can have one (in multiplayer too: each player's own): a real station of tech level 1 or
        /// more, not a mobile one, with something to make; a built one always stays. A mod's stations.json "facility" decides
        /// for its station (Modding.ModWorld.FacilityOf): "none" never, a product always (even a mobile or tech level 0
        /// station, which then counts as tech level 1).</summary>
        public static bool Offered(Database db, int station)
        {
            if (!Enabled || station < 0 || db.Stations.Find(s => s.index == station) == null) return false;
            if (Session.Facilities.Exists(f => f.station == station)) return true;
            if (ConfiguredChoices(db, station) is List<int> configured) return configured.Count > 0;
            string mod = Modding.ModWorld.FacilityOf(station);
            if (mod == NoneKey) return false;
            if (ModProduct(db, mod) != NoProduct) return true;
            return (Rules.allowMobileStations || !Modding.ModWorld.IsMobile(station)) && TechOf(db, station) >= Rules.minimumTech && Choices(db, station).Count > 0;
        }

        // ---- slots (like the crew's) -----------------------------------------------------------------------------------

        /// <summary>The slots the player has unlocked (Session.FacilitySlots, saved; a new game none).</summary>
        public static int Slots => System.Math.Clamp(Session.FacilitySlots, 0, MaxSlots);
        /// <summary>The slots in use: every facility but the Valkyrie's own (Valkyrie.IsHome), which needs none.</summary>
        public static int SlotsUsed => Session.Facilities.FindAll(f => !Valkyrie.IsHome(f.station)).Count;
        public static int FreeSlots => System.Math.Max(0, System.Math.Min(Slots, SlotLimit) - SlotsUsed);
        /// <summary>The next slot's price; -1 = all bought.</summary>
        public static long NextSlotPrice => Slots < SlotLimit ? SlotPrices[Slots + 1] : -1;

        public static bool BuySlot()
        {
            if (!Enabled) return false;
            long price = NextSlotPrice;
            if (price < 0 || Session.Credits < price) return false;
            Session.Credits -= price;
            Session.FacilitySlots = Slots + 1;
            Modding.ModScripts.Raise("facilitySlotBought", Session.FacilitySlots);
            return true;
        }

        const string NoneKey = "none", CreditsKey = "credits";

        /// <summary>A mod's product for the station ("credits" or an item with a price), NoProduct: none given or unknown.</summary>
        static int ModProduct(Database db, string key)
        {
            if (key == null || key == NoneKey) return NoProduct;
            if (key == CreditsKey) return CreditsItem;
            return Modding.ModContent.TryResolveItem(key, out int item) && db.Item(item) is ItemData it && it.minPrice > 0 ? item : NoProduct;
        }

        static List<int> ConfiguredChoices(Database db, int station)
        {
            string key = Modding.ModWorld.StationKey(station) ?? station.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!Rules.stationProducts.TryGetValue(key, out var refs)) return null;
            var products = new List<int>();
            foreach (string reference in refs)
            {
                int item = ModProduct(db, reference);
                if (item != NoProduct && !products.Contains(item)) products.Add(item);
            }
            return products;
        }

        public static float Value(Database db, int item)
        {
            if (item == CreditsItem) return 1f;
            var it = db.Item(item);
            return it == null ? 0f : (it.minPrice + it.maxPrice) / 2f;
        }

        static bool Goods(ItemData it) => it.categoryId >= 22 && it.categoryId <= 24;
        static bool Stocked(ItemData it) => it != null && (Rules.allowModItems || !it.modded) && it.occurrence > 0 && it.minPrice > 0 && !NotMade.Contains(it.index)
                                            && !Session.IsBooze(it.index) && (it.blueprint == null || it.blueprint.Count == 0);

        static HashSet<int> parts;
        /// <summary>The goods the original's blueprints are made of.</summary>
        static bool Part(Database db, ItemData it)
        {
            if (parts == null)
            {
                parts = new HashSet<int>();
                foreach (var b in db.Items)
                    if (b?.blueprint != null && !b.modded) foreach (var p in b.blueprint) parts.Add(p.item);
            }
            return parts.Contains(it.index);
        }

        /// <summary>What a station of this tech level may make of this kind, in item order (credits: none).</summary>
        public static List<int> Products(Database db, Kind kind, int tech)
        {
            var l = new List<int>();
            // The balance sim (2026-11-30): a cheap good at a high tech level made ~970 t an hour, far more than a hold
            // carries, so a station makes only what keeps tier 1 under MaxUnitsPerHour, and gear one piece every
            // StorageHours at least (a 500,000$ gun made one piece in 6 h and stopped).
            float rate = RateAt(tech);
            float minValue = System.Math.Max(MinValue, rate / MaxUnitsPerHour);
            float maxGear = rate * GearRate * StorageHours;
            foreach (var it in db.Items)
            {
                if (!Stocked(it) || it.techLevel > tech + 1) continue;   // one above: a tech level 1 station has goods worth enough
                float v = Value(db, it.index);
                bool ok = kind switch
                {
                    Kind.Goods => Goods(it) && v >= minValue,
                    Kind.Parts => Goods(it) && Part(db, it) && v >= minValue,
                    Kind.Consumables => it.TypeId == 1 && v >= minValue,
                    Kind.Gear => !Goods(it) && it.TypeId != 1 && it.TypeId != 4 && it.techLevel >= tech - 3 && v <= maxGear,
                    _ => false,
                };
                if (ok) l.Add(it.index);
            }
            return l;
        }

        /// <summary>What the station offers to make: the built facility's product alone, a mod's ("facility"), else up to
        /// ChoiceCount items of the station's kind picked from its number (credits: that alone); empty = nothing.</summary>
        public static List<int> Choices(Database db, int station, int bay = 0)
        {
            if (At(station, bay) is Facility f) return new List<int> { f.item };
            if (ConfiguredChoices(db, station) is List<int> configured) return configured;
            if (Modding.ModWorld.FacilityOf(station) == NoneKey) return new List<int>();
            int modItem = ModProduct(db, Modding.ModWorld.FacilityOf(station));
            if (modItem != NoProduct) return new List<int> { modItem };
            int tech = TechOf(db, station);
            var rnd = new JavaRandom(station * 7919L + 104729L);
            if (Valkyrie.IsHome(station)) return HomeChoices(db, tech);
            var weights = KindWeight;
            int total = 0; foreach (int weight in weights) total += weight;
            int roll = rnd.NextInt(total), k = 0;
            while (k < weights.Length - 1 && roll >= weights[k]) roll -= weights[k++];
            var kind = (Kind)k;
            if (kind == Kind.Credits) return new List<int> { CreditsItem };
            var pool = Products(db, kind, tech);
            if (pool.Count == 0) pool = Products(db, Kind.Goods, tech);
            // A partial shuffle, seeded by the station: its own few out of the pool.
            for (int i = 0; i < pool.Count - 1 && i < ChoiceCount; i++)
            {
                int j = i + rnd.NextInt(pool.Count - i);
                (pool[i], pool[j]) = (pool[j], pool[i]);
            }
            return pool.GetRange(0, System.Math.Min(ChoiceCount, pool.Count));
        }

        /// <summary>The Valkyrie's own (the user: "the options ... should be good as well"): the most valuable product of
        /// every kind a tech level 10 station may make (credits last).</summary>
        static List<int> HomeChoices(Database db, int tech)
        {
            var l = new List<int>();
            foreach (var kind in new[] { Kind.Goods, Kind.Consumables, Kind.Gear, Kind.Parts })
            {
                int best = NoProduct;
                foreach (int i in Products(db, kind, tech))
                    if (!l.Contains(i) && (best == NoProduct || Value(db, i) > Value(db, best))) best = i;
                if (best != NoProduct) l.Add(best);
            }
            l.Add(CreditsItem);
            return l;
        }

        /// <summary>What the station's facility makes (the built one's, else the station's first choice): an item,
        /// CreditsItem or NoProduct.</summary>
        public static int Product(Database db, int station)
        {
            var c = Choices(db, station);
            return c.Count > 0 ? c[0] : NoProduct;
        }

        /// <summary>The station's kind (what its choices are), for the screen.</summary>
        public static Kind StationKind(Database db, int station) => KindOf(db, Product(db, station));

        /// <summary>The share of the base rate this product is made at: gear slower, credits less.</summary>
        static float RateOf(Database db, int item) =>
            item == CreditsItem ? CreditsRate : db.Item(item) is ItemData it && !Goods(it) && it.TypeId != 1 ? GearRate : 1f;

        /// <summary>Credits worth of output an hour at tier 1, before the product's share (RateOf).</summary>
        public static int BaseRate(Database db, int station) => RateAt(System.Math.Max(1, TechOf(db, station)));
        static int RateAt(int tech) => ValuePerTech * (TechBase + tech);

        public static float UnitsPerHour(Database db, int station, int item, int tier)
        {
            float v = Value(db, item);
            return v <= 0f || tier < 1 ? 0f : BaseRate(db, station) * TierRate[System.Math.Min(tier, MaxTier)] * RateOf(db, item) / v;
        }

        public static int Capacity(Database db, int station, int item, int tier) =>
            System.Math.Max(1, (int)System.Math.Min(int.MaxValue - 1024.0, (double)UnitsPerHour(db, station, item, tier) * StorageHours));

        /// <summary>The price of the next tier (1 = building it).</summary>
        public static long Price(Database db, int station, int tier)
        {
            double basePrice = (double)BaseRate(db, station) * PaybackHours * TierCost[System.Math.Clamp(tier, 1, MaxTier)];
            return Valkyrie.WithVip((long)(System.Math.Round(basePrice / 1000.0) * 1000.0), station);   // the Valkyrie's VIP Card
        }

        /// <summary>The two construction goods and the tons of each the next tier takes from the hold.</summary>
        public static (int item, int tons)[] Materials(Database db, int station, int tier)
        {
            int tech = TechOf(db, station), tons = (int)System.Math.Ceiling((2 + tech / 2) * tier * Rules.materialMultiplier);
            if (tons == 0) return System.Array.Empty<(int item, int tons)>();
            int a = tech >= 4 ? MechanicalSupplies : Hydraulics, b = tech >= 7 ? Nanotech : Electronics;
            return new[] { (a, tons), (b, tons) };
        }

        public static int NextTier(int station, int bay = 0) => (At(station, bay)?.tier ?? 0) + 1;
        public static bool Building(Facility f) => f != null && Now < f.readyAt;
        public static int MinutesLeft(Facility f) => f == null ? 0 : System.Math.Max(0, (int)System.Math.Ceiling((f.readyAt - Now) / 60f));

        /// <summary>What stops the next tier: null when it can be bought now.</summary>
        public static string Refusal(Database db, int station, int bay = 0)
        {
            if (!Enabled) return Localization.Extra("facilityDisabled", "Station facilities are disabled.");
            if (bay < 0 || bay >= Bays(station)) return Localization.Extra("facilityNoSlot", "All your facility slots are in use.");
            int tier = NextTier(station, bay);
            if (tier == 1 && !Offered(db, station)) return Localization.Extra("facilityUnavailable", "No facility is offered at this station.");
            if (tier > MaxTier) return Localization.Extra("facilityMaxTier", "This facility is at its highest tier.");
            if (Building(At(station, bay))) return Localization.Extra("facilityBusy", "The facility is still under construction.");
            bool home = Valkyrie.IsHome(station);
            if (tier == 1 && !home && Slots == 0) return Localization.Extra("facilityNeedSlot", "Unlock a facility slot first: the station owners sell building licences.");
            if (tier == 1 && !home && FreeSlots == 0) return Localization.Extra("facilityNoSlot", "All your facility slots are in use.");
            var missing = new List<string>();
            long price = Price(db, station, tier);
            if (Session.Credits < price) missing.Add(GameNames.Credits(price - Session.Credits));
            foreach (var (item, tons) in Materials(db, station, tier))
                if (Shop.CargoOf(item) < tons) missing.Add($"{tons - Shop.CargoOf(item)} t {GameNames.Item(item)}");
            return missing.Count == 0 ? null
                : string.Format(Localization.Extra("facilityMissing", "You still need: {0}."), string.Join(", ", missing));
        }

        // ---- wear and breakdowns (the user's design 2026-11-30: "it gets wear over time, the more wear it has, the higher
        // chance it breaks, so you need to fix it up from time to time or fix it when broken"; no shutdown otherwise) ------
        // Wear grows with every hour of play since the facility was built, upgraded or repaired. The chance it breaks grows
        // with it (a Rayleigh life: the risk rises in step with the hours, LifeHours its scale per tier); when it breaks it
        // makes nothing until repaired. The moment it breaks is rolled when it is (re)built or repaired and kept with it,
        // so loading a save doesn't roll again. Repair: a working one for MaintenanceHours of its output's worth at full
        // wear (in step with its wear), a broken one BreakdownHours. Better with each tier ("better the higher tier it
        // is"): longer lives. Visited every 4 h and fixed up, a facility costs ~20 / 11 / 7.5 % of its output on average,
        // breakdowns included; left alone it breaks within half a day.
        public static float MaintenanceHours => Rules.maintenanceHours;
        public static float BreakdownHours => Rules.breakdownHours;
        static float[] LifeHours => Rules.lifeHours;

        public static float LifeHoursOf(int tier) => LifeHours[System.Math.Clamp(tier, 1, MaxTier)];
        /// <summary>A facility's life: its tier's, Valkyrie.HomeLife times that at the Valkyrie (its own crew).</summary>
        public static float LifeOf(Facility f) => LifeHoursOf(f.tier) * (Valkyrie.IsHome(f.station) ? Valkyrie.HomeLife : 1f);

        static double WornFrom(Facility f) => System.Math.Max(f.wornSince, f.readyAt);

        /// <summary>Its wear now, 0..1.</summary>
        public static float Wear(Facility f) => f == null || !Rules.breakdowns ? 0f
            : (float)System.Math.Clamp((Now - WornFrom(f)) / 3600.0 / (2.0 * LifeOf(f)), 0.0, 1.0);   // 100 % at twice the life (86 % broken by then)

        public static bool Broken(Facility f) => Rules.breakdowns && f != null && Now >= f.breaksAt && Now >= f.readyAt;

        /// <summary>The chance it breaks in the next 'hours' of play if not repaired (0 when broken already).</summary>
        public static float BreakChance(Facility f, float hours)
        {
            if (f == null || !Rules.breakdowns || Broken(f)) return 0f;
            double s = LifeOf(f), t = System.Math.Max(0.0, (Now - WornFrom(f)) / 3600.0);
            return (float)(1.0 - System.Math.Exp(-((t + hours) * (t + hours) - t * t) / (2.0 * s * s)));
        }

        /// <summary>When a facility worn from 'from' breaks: a Rayleigh draw seeded by the station, its tier and the time,
        /// so the same repair gives the same life.</summary>
        static float RollBreak(Facility f, float from)
        {
            var rnd = new JavaRandom(f.station * 92821L + f.tier * 7L + (long)(from * 10f) + f.bay * 31337L);
            double u = (rnd.NextInt(1 << 30) + 1.0) / ((1 << 30) + 1.0);   // (0, 1]
            return from + (float)(LifeOf(f) * System.Math.Sqrt(-2.0 * System.Math.Log(u)) * 3600.0);
        }

        /// <summary>Output an hour now (nothing while broken).</summary>
        public static float PerHourNow(Database db, Facility f) => f == null || Broken(f) ? 0f : UnitsPerHour(db, f.station, f.item, f.tier);

        /// <summary>What a repair costs now: a broken one BreakdownHours of its output's worth, a working one in step with
        /// its wear; 'remote' (a crew from the Valkyrie, from another station) Valkyrie.CrewCost times that.</summary>
        public static long RepairCost(Database db, Facility f, bool remote = false)
        {
            if (f == null) return 0;
            double worth = UnitsPerHour(db, f.station, f.item, f.tier) * Value(db, f.item) * (remote ? Valkyrie.CrewCost : 1f);
            return Valkyrie.WithVip((long)System.Math.Round(worth * (Broken(f) ? BreakdownHours : MaintenanceHours * Wear(f))), f.station);
        }

        /// <summary>From another station: a crew from the rebuilt Valkyrie can repair it.</summary>
        public static bool CrewsAvailable => Valkyrie.Rebuilt;

        /// <summary>Repairs the station's facility: wear gone, a new life rolled; false when the credits don't reach (or
        /// nothing to repair; 'remote' without the Valkyrie's crews).</summary>
        public static bool Repair(Database db, int station, bool remote = false, int bay = 0)
        {
            if (!Enabled) return false;
            var f = At(station, bay);
            if (remote && !CrewsAvailable) return false;
            long cost = RepairCost(db, f, remote);
            if (f == null || cost <= 0 || Building(f) || Session.Credits < cost) return false;
            Settle(db, f);   // what it made up to now (or up to its breakdown) stays in storage
            Session.Credits -= cost;
            f.wornSince = Now;
            f.breaksAt = RollBreak(f, Now);
            Modding.ModScripts.Raise("facilityRepaired", f, cost);
            return true;
        }

        /// <summary>Units made and not collected by now (nothing after it broke).</summary>
        public static float Stored(Database db, Facility f)
        {
            if (f == null) return 0f;
            double start = System.Math.Max(f.since, f.readyAt), end = Rules.breakdowns ? System.Math.Min(Now, f.breaksAt) : Now;
            double made = System.Math.Max(0.0, end - start) / 3600.0 * UnitsPerHour(db, f.station, f.item, f.tier);
            return (float)System.Math.Min(Capacity(db, f.station, f.item, f.tier), f.stored + made);
        }

        static void Settle(Database db, Facility f)
        {
            f.stored = Stored(db, f);
            f.since = Now;
        }

        /// <summary>Builds (making 'product', one of the station's Choices; else its first) or upgrades the station's
        /// facility (Refusal == null): pays, takes the goods, starts the work.</summary>
        public static bool Buy(Database db, int station, int product = NoProduct, int bay = 0)
        {
            if (Refusal(db, station, bay) != null) return false;
            int tier = NextTier(station, bay);
            var choices = Choices(db, station, bay);
            if (tier == 1 && !choices.Contains(product)) product = choices.Count > 0 ? choices[0] : NoProduct;
            if (tier == 1 && product == NoProduct) return false;
            long price = Price(db, station, tier);
            foreach (var (item, tons) in Materials(db, station, tier)) Shop.RemoveFromCargo(item, tons);
            Session.Credits -= price;
            var f = At(station, bay);
            if (f == null) Session.Facilities.Add(f = new Facility { station = station, bay = bay, item = product });
            else Settle(db, f);   // what was made before the upgrade stays in storage
            f.invested += price;
            f.tier = tier;
            f.readyAt = Now + TierMinutes[tier] * 60f;
            f.since = f.readyAt;
            f.wornSince = f.readyAt;   // built or upgraded: as new, a new life
            f.breaksAt = RollBreak(f, f.readyAt);
            Modding.ModScripts.Raise("facilityBuilt", f);   // the mods' scripts (tier 1 = built, 2 / 3 = upgraded)
            return true;
        }

        /// <summary>Moves as much of the stored output as the hold has room for into it (credits: all of it, to the
        /// account); returns the units moved.</summary>
        public static int Collect(Database db, int station, int bay = 0)
        {
            if (!Enabled) return 0;
            var f = At(station, bay);
            if (f == null) return 0;
            Settle(db, f);
            int n = f.item == CreditsItem ? (int)f.stored : System.Math.Min((int)f.stored, System.Math.Max(0, Shop.FreeCargo(db)));
            if (n <= 0) return 0;
            if (f.item == CreditsItem) Session.Credits += n;
            else Shop.AddToCargo(f.item, n);
            f.stored -= n;
            Modding.ModScripts.Raise("facilityCollected", f, n);
            return n;
        }

        /// <summary>What Demolish pays back: DemolishRefund of what was spent on its tiers.</summary>
        public static long RefundOf(Facility f) => f == null ? 0 : (long)(f.invested * DemolishRefund);

        /// <summary>Takes the station's facility down: its slot is free again, what it stored is lost, RefundOf paid back.</summary>
        public static long Demolish(int station, int bay = 0)
        {
            if (!Enabled) return 0;
            var f = At(station, bay);
            if (f == null) return 0;
            long refund = RefundOf(f);
            Session.Facilities.Remove(f);
            Session.Credits += refund;
            Modding.ModScripts.Raise("facilityDemolished", f, refund);
            return refund;
        }

        // ---- texts (the station menu's Facility button and screen, StationMenu, FacilityScreen) --------------------------------------------------

        public static string ButtonText => Localization.Extra("facilityButton", "FACILITIES");

        public static string Name(int item) => item == CreditsItem ? Localization.Extra("facilityCredits", "credits") : GameNames.Item(item);

        /// <summary>An amount of the product: credits, tons of goods, pieces of gear and consumables.</summary>
        public static string Amount(Database db, int item, float n)
        {
            if (item == CreditsItem) return GameNames.Credits((long)n);
            string num = n < 10f && n != (int)n ? n.ToString("0.0") : ((int)n).ToString();
            return db.Item(item) is ItemData it && Goods(it) ? num + " t" : string.Format(Localization.Extra("facilityPieces", "{0} pcs"), num);
        }

        /// <summary>An amount an hour ("68 t an hour").</summary>
        public static string PerHour(Database db, int item, float n) =>
            string.Format(Localization.Extra("facilityPerHour", "{0} an hour"), Amount(db, item, n));

        /// <summary>What kind of thing the product is (the screen's tag).</summary>
        public static Kind KindOf(Database db, int item)
        {
            if (item == CreditsItem || !(db.Item(item) is ItemData it)) return Kind.Credits;
            if (Goods(it)) return Part(db, it) ? Kind.Parts : Kind.Goods;
            return it.TypeId == 1 ? Kind.Consumables : Kind.Gear;
        }

        public static string KindName(Kind kind) => kind switch
        {
            Kind.Goods => Localization.Extra("facilityKindGoods", "Goods"),
            Kind.Consumables => Localization.Extra("facilityKindConsumables", "Consumables"),
            Kind.Gear => Localization.Extra("facilityKindGear", "Gear"),
            Kind.Parts => Localization.Extra("facilityKindParts", "Blueprint parts"),
            _ => Localization.Extra("facilityKindCredits", "Credits"),
        };

        /// <summary>Minutes of building for this tier (1 = the facility itself).</summary>
        public static int BuildMinutes(int tier) => TierMinutes[System.Math.Clamp(tier, 1, MaxTier)];

        /// <summary>Hours until the storage is full at the current rate; 0 = full, -1 = nothing made (building).</summary>
        public static float HoursToFull(Database db, Facility f)
        {
            float perHour = UnitsPerHour(db, f.station, f.item, f.tier);
            if (perHour <= 0f || Building(f) || Broken(f)) return -1f;
            return System.Math.Max(0f, (Capacity(db, f.station, f.item, f.tier) - Stored(db, f)) / perHour);
        }

        public static string CollectText => Localization.Extra("facilityCollect", "Collect");
        public static string Title(int item)
        {
            string name = Name(item);
            if (name.Length > 0) name = char.ToUpper(name[0]) + name.Substring(1);
            return string.Format(Localization.Extra("facilityTitle", "{0} Facility"), name);
        }
        public static string UpgradeText => Localization.Extra("facilityUpgrade", "Upgrade");
        public static string BuildText => Localization.Extra("facilityBuild", "Build");
        public static string Collected(Database db, int n, int item) => item == CreditsItem
            ? string.Format(Localization.Extra("facilityCollectedCredits", "{0} added to your credits."), GameNames.Credits(n))
            : string.Format(Localization.Extra("facilityCollected", "{0} {1} moved to your hold."), Amount(db, item, n), GameNames.Item(item));
        public static string NothingCollected => Localization.Extra("facilityNothing", "Nothing to collect, or no room in your hold.");
        public static string BuiltToast => Localization.Extra("facilityStarted", "Construction started.");
    }
}
