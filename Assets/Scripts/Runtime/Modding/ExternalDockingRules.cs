// ExternalDockingRules.cs
// External docking follows canonical large ship classes. The hardpoint and station attachment are also required.
using System;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;

namespace GoF2Remake.Modding
{
    public static class ExternalDockingRules
    {
        /// <summary>Only the four canonical large classes may dock externally, including when a legacy role field is absent.</summary>
        public static bool CanDockExternally(ShipData ship) => ShipClassRules.IsLargeShipClass(ship);

        /// <summary>Noncapital roles remain internal only. Oversized internal hulls are fitted to the hangar by PlayerHull.FitHangar.</summary>
        public static bool CanDockInternally(ShipData ship) => !CanDockExternally(ship);

        /// <summary>Compatibility overload: hull size no longer prevents an internal-role ship from landing.</summary>
        public static bool CanDockInternally(ShipData ship, bool largeHull) => CanDockInternally(ship);

        /// <summary>ModContent.ParseShips: accept only the documented per-ship docking roles.</summary>
        public static void CheckShip(JObject o, string where, ModInfo mod, string file)
        {
            ModJson.Bool(o, "canMine", true, file);
            ModJson.Bool(o, "canHack", true, file);
            ModJson.Bool(o, "canDockObjects", true, file);
            ModJson.Int(o, "turretHitpoints", 0, file);
            var token = ModJson.Get(o, "dockingRole");
            if (token == null || token.Type == JTokenType.Null) return;
            if (token.Type != JTokenType.String)
                throw new ModJsonException($"{ModJson.Where(token, file)}: \"dockingRole\" must be \"internal\" or \"external\"");
            string role = ((string)token ?? "").Trim();
            if (role.Length == 0) return;
            if (!role.Equals("internal", StringComparison.OrdinalIgnoreCase) &&
                !role.Equals("external", StringComparison.OrdinalIgnoreCase))
                throw new ModJsonException($"{ModJson.Where(token, file)}: \"dockingRole\" must be \"internal\" or \"external\"");
        }

        /// <summary>Remake (ShipData.noMining / noHacking / noObjectDocking): ships.json "canMine", "canHack",
        /// "canDockObjects" (true / false; left out = as before).</summary>
        public static void ApplyLimits(ShipData ship, JObject o, string file)
        {
            if (ModJson.Has(o, "canMine")) ship.noMining = !ModJson.Bool(o, "canMine", true, file);
            if (ModJson.Has(o, "canHack")) ship.noHacking = !ModJson.Bool(o, "canHack", true, file);
            if (ModJson.Has(o, "canDockObjects")) ship.noObjectDocking = !ModJson.Bool(o, "canDockObjects", true, file);
            if (ModJson.Has(o, "turretHitpoints")) ship.turretHitpoints = Math.Max(0, ModJson.Int(o, "turretHitpoints", 0, file));
        }

        /// <summary>Apply an optional role; null or an empty string clears an earlier mod's setting.</summary>
        public static void ApplyShip(ShipData ship, JObject o)
        {
            if (!o.TryGetValue("dockingRole", StringComparison.OrdinalIgnoreCase, out _)) return;
            string role = ModJson.Str(o, "dockingRole")?.Trim();
            ship.dockingRole = string.IsNullOrEmpty(role) ? null : role.ToLowerInvariant();
        }
    }
}
