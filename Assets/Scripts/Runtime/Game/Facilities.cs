// Facilities.cs
// Remake-only (a player's suggestion on Discord, 2026-10-30: "investments to the station's local facilities"): a facility
// the player pays for at a station, which then makes one product of that station's own, kept there until collected.
//   product      each station makes one thing, picked from the station's number, so stations differ: its kind (Kind:
//                goods, consumables, gear, blueprint parts or, at a few stations, credits; KindWeight), then an item of
//                that kind the shops stock, of the station's tech level or lower (gear down to 3 below); no booze, waste,
//                Buskat (the Kaamo Club's price), plasma, blueprint-made items nor story goods; goods and consumables
//                worth MinValue or more
//   output       worth ValuePerTech x tech level credits an hour of playing time (Session.PlaySeconds) at tier 1, in units
//                of the product (gear GearRate, credits CreditsRate of that: no hauling or selling); tiers 2 / 3 make
//                TierRate times that
//   storage      StorageHours of output at most, then it stops until collected; never put into the hold by itself:
//                Collect takes as much as the hold has room for, the rest stays (credits go to the account)
//   cost         credits worth PaybackHours of tier 1's output (x CostGrowth for every facility already owned) and two
//                construction goods from the hold; an upgrade TierCost x the station's base price: each tier pays back
//                slower than the one before (10 h, ~19 h, ~36 h), so the first facilities are the good investments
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
        public float readyAt;             // playing time (s) the construction or upgrade is done
        public float since;               // playing time (s) the output is counted from
        public float stored;              // units (credits) made and not collected
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class Facilities
    {
        public const int MaxTier = 3;
        public const int ValuePerTech = 6000;
        public const float PaybackHours = 10f, StorageHours = 4f, CostGrowth = 1.25f, MinValue = 50f;
        public const float GearRate = 0.5f, CreditsRate = 0.6f, MaxUnitsPerHour = 80f;
        static readonly float[] TierRate = { 0f, 1f, 1.8f, 2.5f };
        static readonly float[] TierCost = { 0f, 1f, 1.5f, 2.5f };
        static readonly int[] TierMinutes = { 0, 45, 60, 90 };
        public const int Electronics = 118, Nanotech = 121, MechanicalSupplies = 125, Hydraulics = 130;
        static readonly HashSet<int> NotMade = new HashSet<int> { 99, 109, 110, 115, 116, 117, 131, 201, 202, 203, 204, 205, 209, 210 };

        public enum Kind { Goods, Consumables, Gear, Parts, Credits }
        static readonly int[] KindWeight = { 30, 25, 15, 20, 10 };   // of 100
        /// <summary>Facility.item of a facility that makes credits; NoProduct: a station without one.</summary>
        public const int CreditsItem = -1, NoProduct = -2;

        static float Now => Session.PlaySeconds;

        public static Facility At(int station) => Session.Facilities.Find(f => f.station == station);

        static int TechOf(Database db, int station) => db.Stations.Find(s => s.index == station)?.techLevel ?? 0;

        /// <summary>A station that can have one (in multiplayer too: each player's own): a real station of tech level 1 or more with a product, one
        /// of the HostPercent the station's number picks (the user's call: ~50 of the 129 such stations, not every one; a
        /// built facility always stays). A mod's stations.json "facility" decides for its station (Modding.ModWorld.FacilityOf):
        /// "none" never, a product always (even a mobile or tech level 0 station, which then counts as tech level 1).</summary>
        public static bool Offered(Database db, int station)
        {
            if (station < 0 || db.Stations.Find(s => s.index == station) == null) return false;
            string mod = Modding.ModWorld.FacilityOf(station);
            if (mod == NoneKey) return false;
            if (ModProduct(db, mod) != NoProduct) return true;
            return !Modding.ModWorld.IsMobile(station) && TechOf(db, station) >= 1 && (At(station) != null || Hosts(station))
                   && Product(db, station) != NoProduct;
        }

        const string NoneKey = "none", CreditsKey = "credits";

        /// <summary>A mod's product for the station ("credits" or an item with a price), NoProduct: none given or unknown.</summary>
        static int ModProduct(Database db, string key)
        {
            if (key == null || key == NoneKey) return NoProduct;
            if (key == CreditsKey) return CreditsItem;
            return Modding.ModContent.TryResolveItem(key, out int item) && db.Item(item) is ItemData it && it.minPrice > 0 ? item : NoProduct;
        }

        /// <summary>The station is one of those with room for a facility: a hash of its number (each station on its own, so
        /// a mod's stations don't change which of the original's have one).</summary>
        public static bool Hosts(int station)
        {
            uint h = (uint)station * 2654435761u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return h % 100 < HostPercent;
        }
        public const int HostPercent = 36;

        public static float Value(Database db, int item)
        {
            if (item == CreditsItem) return 1f;
            var it = db.Item(item);
            return it == null ? 0f : (it.minPrice + it.maxPrice) / 2f;
        }

        static bool Goods(ItemData it) => it.categoryId >= 22 && it.categoryId <= 24;
        static bool Stocked(ItemData it) => it != null && !it.modded && it.occurrence > 0 && it.minPrice > 0 && !NotMade.Contains(it.index)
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
            float minValue = System.Math.Max(MinValue, ValuePerTech * tech / MaxUnitsPerHour);
            float maxGear = ValuePerTech * tech * GearRate * StorageHours;
            foreach (var it in db.Items)
            {
                if (!Stocked(it) || it.techLevel > tech) continue;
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

        /// <summary>What the station's facility makes (the built one's, else the station's pick): an item, CreditsItem or
        /// NoProduct.</summary>
        public static int Product(Database db, int station)
        {
            if (At(station) is Facility f) return f.item;
            int modItem = ModProduct(db, Modding.ModWorld.FacilityOf(station));
            if (modItem != NoProduct) return modItem;
            int tech = TechOf(db, station);
            var rnd = new JavaRandom(station * 7919L + 104729L);
            int roll = rnd.NextInt(100), k = 0;
            while (k < KindWeight.Length - 1 && roll >= KindWeight[k]) roll -= KindWeight[k++];
            var kind = (Kind)k;
            if (kind == Kind.Credits) return CreditsItem;
            var pool = Products(db, kind, tech);
            if (pool.Count == 0) pool = Products(db, Kind.Goods, tech);
            return pool.Count == 0 ? NoProduct : pool[rnd.NextInt(pool.Count)];
        }

        /// <summary>The share of the base rate this product is made at: gear slower, credits less.</summary>
        static float RateOf(Database db, int item) =>
            item == CreditsItem ? CreditsRate : db.Item(item) is ItemData it && !Goods(it) && it.TypeId != 1 ? GearRate : 1f;

        /// <summary>Credits worth of output an hour at tier 1, before the product's share (RateOf).</summary>
        public static int BaseRate(Database db, int station) => ValuePerTech * System.Math.Max(1, TechOf(db, station));

        public static float UnitsPerHour(Database db, int station, int item, int tier)
        {
            float v = Value(db, item);
            return v <= 0f || tier < 1 ? 0f : BaseRate(db, station) * TierRate[System.Math.Min(tier, MaxTier)] * RateOf(db, item) / v;
        }

        public static int Capacity(Database db, int station, int item, int tier) =>
            System.Math.Max(1, (int)(UnitsPerHour(db, station, item, tier) * StorageHours));

        /// <summary>The price of the next tier (1 = building it).</summary>
        public static long Price(Database db, int station, int tier)
        {
            double basePrice = (double)BaseRate(db, station) * PaybackHours * TierCost[tier];
            if (tier == 1) basePrice *= System.Math.Pow(CostGrowth, Session.Facilities.Count);
            return (long)(System.Math.Round(basePrice / 1000.0) * 1000.0);
        }

        /// <summary>The two construction goods and the tons of each the next tier takes from the hold.</summary>
        public static (int item, int tons)[] Materials(Database db, int station, int tier)
        {
            int tech = TechOf(db, station), tons = (2 + tech / 2) * tier;
            int a = tech >= 4 ? MechanicalSupplies : Hydraulics, b = tech >= 7 ? Nanotech : Electronics;
            return new[] { (a, tons), (b, tons) };
        }

        public static int NextTier(int station) => (At(station)?.tier ?? 0) + 1;
        public static bool Building(Facility f) => f != null && Now < f.readyAt;
        public static int MinutesLeft(Facility f) => f == null ? 0 : System.Math.Max(0, (int)System.Math.Ceiling((f.readyAt - Now) / 60f));

        /// <summary>What stops the next tier: null when it can be bought now.</summary>
        public static string Refusal(Database db, int station)
        {
            int tier = NextTier(station);
            if (tier > MaxTier) return Localization.Extra("facilityMaxTier", "This facility is at its highest tier.");
            if (Building(At(station))) return Localization.Extra("facilityBusy", "The facility is still under construction.");
            var missing = new List<string>();
            long price = Price(db, station, tier);
            if (Session.Credits < price) missing.Add(GameNames.Credits(price - Session.Credits));
            foreach (var (item, tons) in Materials(db, station, tier))
                if (Shop.CargoOf(item) < tons) missing.Add($"{tons - Shop.CargoOf(item)} t {GameNames.Item(item)}");
            return missing.Count == 0 ? null
                : string.Format(Localization.Extra("facilityMissing", "You still need: {0}."), string.Join(", ", missing));
        }

        /// <summary>Units made and not collected by now.</summary>
        public static float Stored(Database db, Facility f)
        {
            if (f == null) return 0f;
            float start = System.Math.Max(f.since, f.readyAt);
            float made = System.Math.Max(0f, Now - start) / 3600f * UnitsPerHour(db, f.station, f.item, f.tier);
            return System.Math.Min(Capacity(db, f.station, f.item, f.tier), f.stored + made);
        }

        static void Settle(Database db, Facility f)
        {
            f.stored = Stored(db, f);
            f.since = Now;
        }

        /// <summary>Builds or upgrades the station's facility (Refusal == null): pays, takes the goods, starts the work.</summary>
        public static bool Buy(Database db, int station)
        {
            if (Refusal(db, station) != null) return false;
            int tier = NextTier(station);
            long price = Price(db, station, tier);
            foreach (var (item, tons) in Materials(db, station, tier)) Shop.RemoveFromCargo(item, tons);
            Session.Credits -= price;
            var f = At(station);
            if (f == null) Session.Facilities.Add(f = new Facility { station = station, item = Product(db, station) });
            else Settle(db, f);   // what was made before the upgrade stays in storage
            f.tier = tier;
            f.readyAt = Now + TierMinutes[tier] * 60f;
            f.since = f.readyAt;
            Modding.ModScripts.Raise("facilityBuilt", f);   // the mods' scripts (tier 1 = built, 2 / 3 = upgraded)
            return true;
        }

        /// <summary>Moves as much of the stored output as the hold has room for into it (credits: all of it, to the
        /// account); returns the units moved.</summary>
        public static int Collect(Database db, int station)
        {
            var f = At(station);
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

        // ---- texts (the station menu's Facility button and screen, StationMenu, FacilityScreen) --------------------------------------------------

        public static string ButtonText => Localization.Extra("facilityButton", "FACILITY");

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
            if (perHour <= 0f || Building(f)) return -1f;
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
