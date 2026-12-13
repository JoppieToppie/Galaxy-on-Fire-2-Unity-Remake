// ItemInfo.cs
// What the shop shows about items and ships (ListItemWindow::set 0x159468, Layout::formatCredits 0xe5bd4):
// icons (Resources/GoF2Icons, made by GoF2 > Build > Item Icons), credits formatting, the stat rows of an item or a ship,
// and the description with the known price range. Labels, units and formulas: Reference/research/shop.md 2.4.

using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ItemInfo
    {
        static readonly Dictionary<string, Texture2D> icons = new Dictionary<string, Texture2D>();

        /// <summary>The item's shop icon: a mod's own ("icon" in items.json), else its base item's (Modding.ModContent.ItemLook).</summary>
        public static Texture2D ItemIcon(int item)
        {
            int bpShip = Modding.ModBlueprints.ShipOf(item);   // a mod's ship blueprint: its ship's icon
            if (bpShip >= 0) return ShipIcon(bpShip);
            var own = Modding.ModContent.ItemIcon(item);   // a mod's own icon (items.json "icon")
            return own != null ? own : Icon($"item_{Modding.ModContent.ItemLook(item):000}");
        }
        /// <summary>The ship's shop icon; a mod's ship its own ("icon" in ships.json), else the one drawn from its model
        /// (Modding.ModShipIcons), else the Phantom's.</summary>
        public static Texture2D ShipIcon(int ship) =>
            Modding.ModContent.IsModShip(ship) ? Modding.ModShips.Icon(ship) ?? ModelShipIcon(ship) ?? Icon("ship_010") : Icon($"ship_{ship:000}");

        /// <summary>A mod ship on one of the game's ship models (Modding.GameModels) without an icon of its own: that ship's.</summary>
        static Texture2D ModelShipIcon(int ship) =>
            CustomShips.Get(ship) is CustomShipData c && c.gameModelShip >= 0 ? Icon($"ship_{c.gameModelShip:000}") : null;

        /// <summary>The icon of a hull with no shop image of its own (the Debug Ships tab's freighters and capital ships, by
        /// World.PlayerHull's key; "GoF2 > Build > Hull Icons"), null without one.</summary>
        public static Texture2D HullIcon(string key) => Icon("hull_" + key);

        static Texture2D Icon(string name)
        {
            if (!icons.TryGetValue(name, out var t)) icons[name] = t = GoF2Remake.Data.OriginalTextures.Image("GoF2Icons/" + name);
            return t;
        }

        /// <summary>Layout::formatCredits: thousands separated, "$" after ("," in English, "." in the other languages).</summary>
        public static string Credits(long value) => GameNames.Credits(value);

        public static string ItemName(int item) => GameNames.Item(item);
        public static string ShipName(int ship) => GameNames.Ship(ship);
        /// <summary>Remake (TorchOP's request, 2026-10-23): the name with its mod's tag after it, smaller and half transparent
        /// ("Veteran [GoF3]"), as rich text for a Label; the plain name without a tag (GameNames.ShipTag / ItemTag).</summary>
        public static string TaggedShipName(int ship) => WithTag(GameNames.Ship(ship), GameNames.ShipTag(ship));
        public static string TaggedItemName(int item) => WithTag(GameNames.Item(item), GameNames.ItemTag(item));
        public static string TaggedWantedName(WantedData w, bool upper = false) =>
            w == null ? "" : WithTag(upper ? w.name.UiCaps() : w.name, GameNames.WantedTag(w));
        public static string WithTag(string name, string tag) =>
            string.IsNullOrEmpty(tag) ? name : $"{name} <alpha=#80><size=80%><noparse>[{tag}]</noparse></size></alpha>";

        /// <summary>The ship's race under its name ("" = none, Shop.ShipMakerRace): the four races, Grey and pirates.</summary>
        public static string ShipRaceText(int ship)
        {
            int race = Shop.ShipMakerRace(ship);
            return race >= 0 && (race <= 3 || race == 7 || race == 8) ? Localization.Get(406 + race) : "";
        }
        public static string Category(ItemData it) => it == null ? "" : Modding.ModBlueprints.ShipOf(it.index) >= 0
            ? Localization.Extra("bpShipBlueprint", "Ship blueprint")   // a mod's ship blueprint (its hidden item)
            : it.Attr(Flight.PointDefense.Attribute) > 0 ? Localization.Extra("catMissileDefense", "Missile defense")   // (a mod's, on a seatless cabin)
            : Shop.IsCruiseDrive(it) ? Localization.Extra("catCruiseDrive", "Cruise drive")   // (a mod's, made from the Khador Drive)
            : Shop.IsStabilizer(it) ? Localization.Extra("catStabilizer", "Cargo stabilizer")   // (the Ka'ruuk, a mod's: a seatless cabin)
            : CargoSpoof.IsSpoofer(it) ? Localization.Extra("catSpoofer", "Cargo spoofer")   // (the Masquerade: a seatless cabin)
            : Shop.IsDevice(it) ? Localization.Extra("catDevice", "Device")   // (a mod's active device, Flight.Device)
            : Localization.Get(221 + it.categoryId);

        /// <summary>Attributes the details never list (index, type, price systems, occurrence, prices, Vossk flag, home station).</summary>
        static readonly HashSet<int> Hidden = new HashSet<int> { 0, 1, 4, 5, 6, 7, 8, 60, 61, 100, 102, 103 };

        /// <summary>Remake (a player's report 2026-11-03): the millisecond rows (a gun's reload, a booster's, cloak's or time
        /// extender's recharge) read "Loading time"; the original's label 149 says "Loading speed" for a time.</summary>
        static string LoadingTime => Localization.Extra("statLoadingTime", "Loading time");

        /// <summary>ListItemWindow::set, items: label (DAT_0025875c) and value + unit (LISTITEMWINDOW_UNITS) per attribute.</summary>
        /// <summary>Remake mods: a stat with a fraction (ItemData.exactAttrs) as given, "2.5"; else the whole number.</summary>
        static string Exact(ItemData it, int id, int v) => it.exactAttrs != null && it.exactAttrs.TryGetValue(id, out var f)
            ? f.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) : v.ToString();

        public static List<(string label, string value)> ItemStats(ItemData it)
        {
            var rows = new List<(string, string)>();
            string T(int id) => Localization.Get(id);
            string YesNo(int v) => T(v != 0 ? 134 : 135);
            string Signed(int v) => v < 0 ? v.ToString() : "+" + v;   // a weapon mod's factor: +20 or -10
            bool beam = it.index >= 9 && it.index <= 11 || it.index == 228;
            for (int n = 0; n < it.attrKeys.Length; n++)
            {
                int k = it.attrKeys[n], v = it.attrValues[n];
                if (Hidden.Contains(k) || (k == 13 && beam)) continue;
                switch (k)
                {
                    case 2: rows.Add((T(320), Category(it))); break;
                    case 3: rows.Add((T(133), v.ToString())); break;
                    case 9: rows.Add((T(146), Exact(it, 9, v))); break;
                    case 10: rows.Add((T(138), Exact(it, 10, v))); break;
                    case 11:
                        rows.Add((LoadingTime, $"{v} ms"));
                        if ((it.TypeId == 0 || it.TypeId == 2 || it.categoryId == 39) && v > 0)
                        {
                            int dmg = it.HasAttr(9) ? it.Attr(9) : it.Attr(10);
                            rows.Add((T(188), OriginalDecimals(dmg / (float)v * 1000f)));
                        }
                        break;
                    case 12:
                        if (it.categoryId == 11) rows.Add((T(157), $"{v / 1000} s"));   // mines: how long they stay
                        else
                        {
                            // ListItemWindow::set 0x15a09c: (int)(attr12 / 3600f * (float)(attr13 * 250)), then to the hundred below;
                            // a remainder of exactly 50 goes up instead (r + r % 100 when that is a round hundred): 1250 reads 1300.
                            int range = (int)(v / 3600f * (it.Attr(13) * 250));
                            int shown = range % 100 == 50 ? range + 50 : range - range % 100;
                            rows.Add((T(151), $"{shown} m"));
                        }
                        break;
                    case 13: rows.Add((T(156), $"{v * 250} km/h")); break;
                    case 14: rows.Add((T(139), $"{(int)(v * 0.5f)} m")); break;   // ListItemWindow::set 0x159f4e: x 0.5f, cut to an int
                    case 15: rows.Add((T(158), YesNo(v))); break;
                    case 16: rows.Add((T(153), YesNo(v))); break;
                    case 30: rows.Add((T(142), YesNo(v))); break;
                    case 31: rows.Add((T(143), YesNo(v))); break;
                    case 57: rows.Add((T(162), YesNo(v))); break;
                    case 58: rows.Add((T(159), YesNo(v))); break;
                    case 23: rows.Add((T(153), v == 0 ? T(135) : v == 1 ? T(154) : T(155))); break;
                    case 17: rows.Add((T(164), v.ToString())); break;
                    case 18: rows.Add((T(148), v.ToString())); break;
                    case 20: rows.Add((T(165), v.ToString())); break;
                    case 19 when it.Attr(18) > 0 && v > 0:
                        // Remake (a player's suggestion): a shield's full recharge time (the original's "speed") and its rate, the
                        // shield points per second (Hitpoints.RegenerateShield: max / (attr 19 / 100) per 100 ms), like weapons' DPS.
                        rows.Add((Localization.Extra("statFullRecharge", "Full recharge"), $"{v} ms"));
                        rows.Add((Localization.Extra("statShieldPerSecond", "Shield per second"), (it.Attr(18) * 1000f / v).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                        break;
                    case 19: case 26: case 36: case 37: case 43: rows.Add((LoadingTime, $"{v} ms")); break;
                    case 21: rows.Add((T(140), $"{v} %")); break;
                    case 54 when it.categoryId == 37:
                        rows.Add((T(157), $"{v} %"));
                        // RepairBeam heals 30 hull points per second per target at 100% efficiency.
                        rows.Add((Localization.Extra("statHullRepair", "Hull repair per second"),
                            (30f * v / 100f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
                        break;
                    case 54 when it.categoryId == 41:
                        rows.Add((T(157), $"{v} %"));
                        // Each active target supplies the same shield and takes the same damage per second.
                        string drainRate = (v / 10f).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
                        rows.Add((Localization.Extra("statShieldPerSecond", "Shield per second"), drainRate));
                        rows.Add((T(188), drainRate));
                        break;
                    case 22: case 25: case 28: rows.Add((T(157), v > 0 ? Signed(v) + " %" : $"{v} %")); break;
                    case 46: case 54: case 56: rows.Add((T(157), $"{v} %")); break;
                    case 24: case 29: rows.Add((T(141), $"{v} ms")); break;
                    case 27: rows.Add((T(152), $"{v} ms")); break;
                    case 32: if (it.Attr(100) != 1) rows.Add((T(164), $"{v} %")); break;   // a mining beam has no drill handling
                    case 101: if (it.Attr(100) == 1) rows.Add((T(151), $"{v / 20} m")); break;   // remake: the mining beam's reach
                    case 33: rows.Add((T(144), $"{v} %")); break;
                    case 34: if (v > 0 || (it.Attr(Flight.PointDefense.Attribute) <= 0 && !Shop.IsDevice(it) && !Shop.IsStabilizer(it) && !CargoSpoof.IsSpoofer(it))) rows.Add((T(145), v.ToString())); break;   // (not a missile defense's, a device's, a stabilizer's or a spoofer's seatless cabin)
                    // Remake: a cargo stabilizer (the Ka'ruuk): how much slower the volatile goods build up.
                    case ItemData.VolatileDampingAttr:
                        rows.Add((Localization.Extra("statVolatileDamping", "Volatile goods build-up"), "-" + Mathf.Clamp(v, 0, 100) + " %"));
                        break;
                    case CargoSpoof.PenetrationAttr:
                        if (v > 0) rows.Add((Localization.Extra("statCargoSpoofPenetration", "Cargo spoofing detection"), Mathf.Clamp(v, 0, 100) + " %"));
                        break;
                    case CargoSpoof.ChanceAttr:   // remake: a cargo spoofer, the chance a customs scan is fooled
                        rows.Add((Localization.Extra("statCargoSpoof", "Customs scans fooled"), Mathf.Clamp(v, 0, 100) + " %"));
                        break;
                    case 48: rows.Add((T(145), $"{v} t")); break;
                    case 35: case 41: case 42: rows.Add((T(157), $"{v} ms")); break;
                    case 38: if (it.categoryId != 43 || Flight.PlayerHealth.InjectorFuelItem(it) == 122) rows.Add((T(150), v.ToString())); break;
                    case 39: rows.Add((T(147), Signed(v) + " %")); break;   // #105: a negative factor read "+-10 %"
                    case 40: rows.Add((T(146), Signed(v) + " %")); break;
                    case 44: case 47: rows.Add((T(151), $"{v} m")); break;
                    // A plasma collector's (51) and a repair / transfusion beam's (53) reach: ListItemWindow::set 0x159f7e takes
                    // these two x 0.1f (DAT_00159818), cut to an int (vcvt.s32): the SPP-C1's 15000 reads 1500 m.
                    case 51: case 53: rows.Add((T(151), $"{(int)(v * 0.1f)} m")); break;
                    case 49: rows.Add((T(156), $"{v * 50} km/h")); break;
                    case 50: rows.Add((T(139), $"{v} %")); break;
                    case 52: rows.Add((T(160), $"{v} %")); break;
                    case 55: rows.Add((T(161), v.ToString())); break;
                    case 59: if (it.categoryId != 43 || Flight.PlayerHealth.InjectorFuelItem(it) == 202) rows.Add((T(163), $"{v} t")); break;
                    // Remake: a cruise drive (Flight.CruiseDrive): the speed factor and the distance a leg of energy cells buys.
                    case Flight.CruiseDrive.SpeedAttr:
                        rows.Add((Localization.Extra("statCruiseSpeed", "Cruise speed"), "x " + (v / 100f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture)));
                        break;
                    case Flight.CruiseDrive.InterstellarAttr:
                        rows.Add((Localization.Extra("statInterstellar", "Interstellar flight"), Localization.Extra("statInterstellarOn", "Between the systems")));
                        break;
                    // Remake: an active device (Flight.Device) and a cloak's own cooldown.
                    case Flight.Device.TypeAttr: rows.Add((Localization.Extra("statDevice", "Effect"), DeviceEffect(Shop.DeviceType(it)))); break;
                    case Flight.Device.CooldownAttr: case Flight.Cloak.CooldownAttr:
                        if (it.categoryId != 43) rows.Add((Localization.Extra("statDeviceCooldown", "Cooldown"), Seconds(v))); break;
                    case Flight.Device.DurationAttr: if (v > 0) rows.Add((Localization.Extra("statDeviceDuration", "Duration"), Seconds(v))); break;
                    case Flight.Device.RadiusAttr: rows.Add((T(151), $"{Mathf.RoundToInt(v * Flight.Gun.MetersPerUnit)} m")); break;
                    case Flight.Device.SlowAttr: rows.Add((Localization.Extra("statDeviceSlow", "Enemy speed"), $"{v} %")); break;
                    case Flight.Device.ShieldCostAttr: rows.Add((Localization.Extra("statDeviceShieldCost", "Shield spent"), $"{v} %")); break;
                    case Flight.Device.DamagePercentAttr:
                        rows.Add((Shop.DeviceType(it) == Flight.Device.Type.StrikeCharge ? T(146) : Localization.Extra("statDeviceDamage", "Damage dealt"), $"{v} %")); break;
                    case Flight.Device.ChargeAttr: if (v > 0) rows.Add((Localization.Extra("statDeviceCharge", "Charged by damage dealt"), v.ToString())); break;
                    case Flight.Device.ConeAttr: if (Shop.DeviceType(it) == Flight.Device.Type.OverchargeBeam) rows.Add((Localization.Extra("statDeviceCone", "Beam angle"), $"{v}°")); break;
                    case Flight.CruiseDrive.RangeAttr:
                        rows.Add((Localization.Extra("statCruiseRange", "Range per energy cell leg"), $"{Mathf.RoundToInt(v * Flight.Gun.MetersPerUnit)} m"));   // 20 units a metre
                        break;
                }
            }
            if (it.categoryId == 43)
                rows.Add((Localization.Extra("statInjectorCooldownTime", "Cooldown time"), $"{Flight.PlayerHealth.InjectorCooldownMs(it)} ms"));
            if (it.categoryId == 13)
            {
                int count = Flight.CombatRadar.TractorTargets(it);
                rows.Add((Localization.Extra("statTractorCount", "Beam count"), count.ToString()));
                float range = Flight.CombatRadar.TractorRangeMeters(it);
                rows.Add((T(151), range > 0f ? $"{range:0.##} m" : Localization.Extra("statTractorUnlimited", "Unlimited")));
                rows.Add((Localization.Extra("statTractorPullSpeed", "Pull speed"), $"{Flight.CombatRadar.TractorPullSpeed(it)} m/s"));
            }
            if (it.categoryId == 19)
                rows.Add((Localization.Extra("statCoreYield", "Core yield"), it.CoreYield.ToString()));
            // Remake: a weapon's damage to shields (Flight.Gun.ShieldFactor: the Disruptor's 200 %, a mod's shieldDamage), or
            // through them (shieldBypass); its slow (slowMs / slowPercent).
            float shieldFactor = Flight.Gun.ShieldFactor(it);
            if (it.TypeId <= 2 && shieldFactor <= 0f)
                rows.Add((Localization.Extra("statShieldBypass", "Shields"), Localization.Extra("statShieldBypassOn", "Passes through")));
            else if ((it.TypeId == 0 || it.TypeId == 2) && Mathf.Abs(shieldFactor - 1f) > 0.001f)
                rows.Add((Localization.Extra("statShieldDamage", "Damage to shields"), $"{Mathf.RoundToInt(shieldFactor * 100f)} %"));
            static string Sec(int ms) => (ms / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";
            if (it.TypeId <= 2 && it.Attr(Flight.Gun.SlowMsAttr) > 0)
            {
                if (it.Attr(Flight.Gun.SlowFreezeAttr) > 0)
                    rows.Add((Localization.Extra("statFreeze", "Freezes the target"), $"{it.Attr(Flight.Gun.SlowPercentAttr, 50)} % · {Sec(it.Attr(Flight.Gun.SlowMsAttr))}"));
                else
                    rows.Add((Localization.Extra("statSlow", "Slows the target"), $"{it.Attr(Flight.Gun.SlowPercentAttr, 50)} % · {Sec(it.Attr(Flight.Gun.SlowMsAttr))}"));
            }
            // remake (2026-11-02): damage over time and the damage-taken increase (Flight.Debuffs)
            if (it.TypeId <= 2 && it.Attr(Flight.Gun.DotDamageAttr) > 0 && it.Attr(Flight.Gun.DotMsAttr) > 0)
                rows.Add((Localization.Extra("statDot", "Damage over time"), $"{it.Attr(Flight.Gun.DotDamageAttr)} / s · {Sec(it.Attr(Flight.Gun.DotMsAttr))}"));
            if (it.TypeId <= 2 && it.Attr(Flight.Gun.VulnerablePercentAttr) > 0 && it.Attr(Flight.Gun.VulnerableMsAttr) > 0)
                rows.Add((Localization.Extra("statVulnerable", "Target takes more damage"), $"+{it.Attr(Flight.Gun.VulnerablePercentAttr)} % · {Sec(it.Attr(Flight.Gun.VulnerableMsAttr))}"));
            // Remake (a player's suggestion): a repair bot's rates (PlayerHealth.RepairRates), hull, then armor once the hull is full.
            if (it.categoryId == 15)
            {
                Flight.PlayerHealth.RepairRates(it, out float hullMs, out float armorMs);
                var inv = System.Globalization.CultureInfo.InvariantCulture;
                rows.Add((Localization.Extra("statHullRepair", "Hull repair per second"), (1000f / hullMs).ToString("0.00", inv)));
                rows.Add((Localization.Extra("statArmorRepair", "Armor repair per second"), (2000f / armorMs).ToString("0.00", inv)));
            }
            if (it.categoryId == 43)
                rows.Add((Localization.Extra("statShieldInjectionPerSecond", "Shield injection per second"), Flight.PlayerHealth.InjectorRate(it).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)));
            int defense = it.Attr(Flight.PointDefense.Attribute);
            if (defense > 0)
                rows.Add((Localization.Extra("statMissileDefense", "Shoots down missiles within"), $"{Mathf.RoundToInt(defense * Flight.Gun.MetersPerUnit)} m"));
            // Remake (PR #284): a weapon mod's combined damage per second change. The mod shortens the reload rather than
            // multiplying the shots per second (Level::createPlayer, Shop.FirePower): (1 + attr 40 %) / (1 - attr 39 %) - 1,
            // before the guns' integer rounding. The label is the original's own DPS text (188).
            if (it.categoryId == 28)
            {
                float reloadFactor = 1f - it.Attr(39) / 100f;
                string change = "—";   // no reload left: no weapon-independent percentage
                if (reloadFactor > 0f)
                {
                    float percent = ((1f + it.Attr(40) / 100f) / reloadFactor - 1f) * 100f;
                    change = (percent >= 0f ? "+" : "") + percent.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " %";
                }
                rows.Add((T(188), change));
            }
            return rows;
        }

        /// <summary>The original's decimals (ListItemWindow::set 0x159dcc, the DPS row; StatusWindow::draw 0x1840e2, the fire
        /// power): the whole part, ".", then the first two characters of (int)(fraction x 100), not zero-padded: 33.333 reads
        /// "33.33", 12.0 "12.0" and 12.05 "12.5" (the decompile drops the x 100).</summary>
        public static string OriginalDecimals(float value)
        {
            int whole = (int)value;
            string fraction = ((int)((value - whole) * 100f)).ToString(System.Globalization.CultureInfo.InvariantCulture);
            return whole.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + (fraction.Length > 2 ? fraction.Substring(0, 2) : fraction);
        }

        static string Seconds(int ms) =>(ms / 1000f).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture) + " s";

        /// <summary>What a device does, for its details (Flight.Device.Type).</summary>
        public static string DeviceEffect(Flight.Device.Type type) => type switch
        {
            Flight.Device.Type.AreaEmp => Localization.Extra("deviceAreaEmp", "EMP wave: slows enemies, stops their turns"),
            Flight.Device.Type.EmpShot => Localization.Extra("deviceEmpShot", "Homing EMP shot: slows enemies around its hit"),
            Flight.Device.Type.ShieldDisruptor => Localization.Extra("deviceShieldDisruptor", "Homing shot: drains the target's shield"),
            Flight.Device.Type.OverchargeArea => Localization.Extra("deviceOverchargeArea", "Spends shield as a blast around the ship"),
            Flight.Device.Type.OverchargeBeam => Localization.Extra("deviceOverchargeBeam", "Spends shield as beams at enemies ahead"),
            Flight.Device.Type.StrikeCharge => Localization.Extra("deviceStrikeCharge", "Charged by hits, then boosts the guns' damage"),
            Flight.Device.Type.Deflector => Localization.Extra("deviceDeflector", "Turns enemy shots back at their shooters"),
            Flight.Device.Type.ShieldOvercharge => Localization.Extra("deviceShieldOvercharge", "Fills the shield; nothing gets past it for a while"),
            _ => "",
        };

        /// <summary>ListItemWindow::set, ships: armor, cargo hold, slots per type, handling, price.</summary>
        /// <summary>'mods': the hull's Kaamo Club mods (the player's own ship, a traded-in or stored hull): their values added
        /// with "(+)", like the item window's (ListItemWindow::set).</summary>
        public static List<(string label, string value)> ShipStats(ShipData s, int price, IEnumerable<int> mods = null)
        {
            var rows = new List<(string, string)>();
            foreach (var (label, value, _) in ShipStatsCompared(s, price, mods, null, null)) rows.Add((label, value));
            return rows;
        }

        /// <summary>ShipStats with each row compared to 'current' (with its mods 'currentMods'), as ListItemWindow::set's
        /// arrows 0x512 / 0x513 / 0x514: -1 worse, 1 better, 0 equal, 2 none (no current ship; the price). Remake (#62): the
        /// hangar's details panel shows them too (the original only in its item window), with the Kaamo upgrades counted on
        /// both sides; a slot row shows when either ship has such slots.</summary>
        public static List<(string label, string value, int compare)> ShipStatsCompared(ShipData s, int price, IEnumerable<int> mods,
            ShipData current, IEnumerable<int> currentMods)
        {
            string T(int id) => Localization.Get(id);
            s = Modding.ModShipKits.Effective(s);   // a customizable ship: as its build makes it
            current = Modding.ModShipKits.Effective(current);
            int Lv(int mod) => Session.ModLevel(mods, mod);
            int CurLv(int mod) => Session.ModLevel(currentMods, mod);
            string Plus(int mod) => Lv(mod) > 0 ? " (+)" : "";
            int Cmp(float v, float c) => current == null ? 2 : v < c ? -1 : v > c ? 1 : 0;
            var rows = new List<(string, string, int)>();
            int armor = s.armor + 40 * Lv(0), cargo = s.cargo + 30 * Lv(1), equipment = s.slots.equipment + Lv(2);
            int handling = Mathf.RoundToInt(s.handling) + 20 * Lv(3);
            rows.Add((T(165), armor + Plus(0), current == null ? 2 : Cmp(armor, current.armor + 40 * CurLv(0))));
            rows.Add((T(166), $"{cargo} t" + Plus(1), current == null ? 2 : Cmp(cargo, current.cargo + 30 * CurLv(1))));
            void Slots(int id, int n, int cur, string plus)
            {
                if (n > 0 || current != null && cur > 0) rows.Add((T(id), n + plus, Cmp(n, cur)));
            }
            Slots(265, s.slots.primary, current?.slots.primary ?? 0, "");
            Slots(266, s.slots.secondary, current?.slots.secondary ?? 0, "");
            rows.Add((T(267), s.slots.turret.ToString(), Cmp(s.slots.turret, current?.slots.turret ?? 0)));
            Slots(269, equipment, current != null ? current.slots.equipment + CurLv(2) : 0, Plus(2));
            rows.Add((T(164), handling + Plus(3), current == null ? 2 : Cmp(handling, Mathf.RoundToInt(current.handling) + 20 * CurLv(3))));
            rows.Add((T(132), Credits(price), 2));
            return rows;
        }

        /// <summary>Item description (1041 + index) and "Known price range:" with the lowest and highest price seen; Space
        /// Waste once the Mining Plant is built: where it is sorted (remake, WasteProcessing).</summary>
        public static string ItemText(Database db, ItemData it, int currentSystem)
        {
            string text = GameNames.ItemDescription(it.index);
            if (it.index == WasteProcessing.Waste && WasteProcessing.PlantBuilt) text += "\n\n" + WasteProcessing.Hint;   // remake
            bool lo = Session.LowestKnownPrice.TryGetValue(it.index, out var low);
            bool hi = Session.HighestKnownPrice.TryGetValue(it.index, out var high);
            if (!lo && !hi) return text;
            string Where(int system) => system == currentSystem ? Localization.Get(215) : db.Systems.Find(s => s.index == system)?.name ?? "";
            text += $"\n\n{Localization.Get(214)}";
            // Remake: "→" in place of the original's "->".
            if (lo) text += $"\n→ {Credits(low.price)} ({Where(low.system)})";
            if (hi) text += $"\n→ {Credits(high.price)} ({Where(high.system)})";
            return text;
        }

        /// <summary>What one level of a Kaamo Club mod adds: 0 +40 hull, 1 +30 t cargo, 2 +1 equipment slot, 3 handling +20.</summary>
        public static int ModAmount(int mod) => mod switch { 0 => 40, 1 => 30, 2 => 1, _ => 20 };

        /// <summary>Remake (players' suggestion): a Kaamo Club mechanic's ship mod as one line for the ship's details, with
        /// what its 'level' (how many times it is fitted, Settings.KaamoStacking) adds in all.</summary>
        public static string ModLine(int mod, int level = 1)
        {
            string line = string.Format(mod switch
            {
                0 => Localization.Extra("kaamoModArmor", "Kaamo Club armor upgrade applied (+{0})"),
                1 => Localization.Extra("kaamoModCargo", "Kaamo Club cargo upgrade applied (+{0} t)"),
                2 => Localization.Extra("kaamoModSlot", "Kaamo Club extra equipment slot upgrade applied (+{0})"),
                _ => Localization.Extra("kaamoModHandling", "Kaamo Club handling upgrade applied (+{0})"),
            }, ModAmount(mod) * level);
            return level > 1 ? line + "  ·  " + string.Format(Localization.Extra("kaamoModLevel", "level {0}"), level) : line;
        }

        /// <summary>Fills 'into' (cleared, hidden without mods) with a line per mod, in the mods' order 0..3: the block at the
        /// bottom of a ship's details (hangar, carrier, item window).</summary>
        public static void FillModLines(UnityEngine.UIElements.VisualElement into, IEnumerable<int> mods)
        {
            into.Clear();
            var sorted = new List<int>();
            if (Session.KaamoUpgradesEnabled && mods != null) foreach (int m in mods) if (m >= 0 && !sorted.Contains(m)) sorted.Add(m);
            sorted.Sort();
            into.style.display = sorted.Count > 0 ? UnityEngine.UIElements.DisplayStyle.Flex : UnityEngine.UIElements.DisplayStyle.None;
            foreach (int m in sorted)
            {
                var line = new UnityEngine.UIElements.Label("+ " + ModLine(m, Session.ModLevel(mods, m))) { pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
                line.AddToClassList("kaamo-mod-line");
                into.Add(line);
            }
        }

        /// <summary>Remake (Settings.KaamoKeepsEquipment): a stored hull's mounted items after its mod lines, "Mounted:" and one
        /// line each ("name (amount)" for a secondary's ammo); the block shows when there is any.</summary>
        public static void AddEquipmentLines(UnityEngine.UIElements.VisualElement into, IEnumerable<ItemStack> equipment)
        {
            if (equipment == null) return;
            bool any = false;
            foreach (var e in equipment)
            {
                if (e == null) continue;
                if (!any)
                {
                    var head = new UnityEngine.UIElements.Label(Localization.Extra("kaamoGearHeader", "Mounted on this ship:")) { pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
                    head.AddToClassList("kaamo-mod-line");
                    into.Add(head);
                    any = true;
                }
                var line = new UnityEngine.UIElements.Label("  " + ItemName(e.item) + (e.amount > 1 ? $" ({e.amount})" : "")) { pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
                line.AddToClassList("kaamo-mod-line");
                into.Add(line);
            }
            if (any) into.style.display = UnityEngine.UIElements.DisplayStyle.Flex;
        }

        /// <summary>The block FillModLines fills (styles .kaamo-mods in GoF2Common.uss).</summary>
        public static UnityEngine.UIElements.VisualElement NewModBlock()
        {
            var block = new UnityEngine.UIElements.VisualElement { pickingMode = UnityEngine.UIElements.PickingMode.Ignore };
            block.AddToClassList("kaamo-mods");
            block.style.display = UnityEngine.UIElements.DisplayStyle.None;
            return block;
        }
    }
}
