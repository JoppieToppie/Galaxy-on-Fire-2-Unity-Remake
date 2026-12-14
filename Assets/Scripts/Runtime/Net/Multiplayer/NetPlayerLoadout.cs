// NetPlayerLoadout.cs
// NetPlayer: The loadout shared with the others: packed turrets and weapons, their stacks, a kit ship's build text (part of the partial NetPlayer; its fields are in NetPlayer.cs).

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    public partial class NetPlayer
    {
        // ---- Loadout: turrets, weapons, kit builds ---------------------------------------------------------------
        /// <summary>Turret items in hardpoint order, including -1 for an empty hardpoint.</summary>
        public static FixedString512Bytes PackTurrets(IList<int> items)
        {
            return new FixedString512Bytes(items == null ? "" : string.Join(",", items.Take(44)));
        }

        public static int[] UnpackTurrets(FixedString512Bytes packed)
        {
            if (packed.Length == 0) return System.Array.Empty<int>();
            return packed.ToString().Split(',').Select(part => int.TryParse(part, out int item) && item >= 0 ? item : -1).ToArray();
        }
        /// <summary>The mounted primary and secondary weapons, "p,p|s,s" (PackWeapons): a kit ship shows them as models
        /// (Modding.ModHardpoints), on its model in space and in the hangar (NetHangar).</summary>
        public string Weapons => weapons.Value.ToString();
        /// <summary>Server-side validation that a reported weapon belongs to this player's synchronised loadout.</summary>
        public bool HasWeaponItem(int item)
        {
            if (item < 0) return false;
            var saved = NetProfiles.CargoScanProfile(OwnerClientId);
            if (NetProfiles.Enabled)
                return (saved?.equipment?.Exists(e => e != null && e.item == item) == true) || (saved?.ship == 14 && BuiltInWeapon(item));
            foreach (int turret in UnpackTurrets(turretItem.Value)) if (turret == item) return true;
            // The flyable capital hulls have built-in turrets and the Intelli Jet / S'koonn salvo outside the normal loadout.
            if (ship.Value == 14 && (item == World.CapitalShips.TerranMissile || item == World.CapitalShips.VosskMissile || item == 48 || item == 49)) return true;
            foreach (var stack in WeaponStacks(NetGame.Db, weapons.Value.ToString())) if (stack.item == item) return true;
            return false;
        }

        bool BuiltInWeapon(int item) => ship.Value == 14 &&
            (item == World.CapitalShips.TerranMissile || item == World.CapitalShips.VosskMissile || item == 48 || item == 49);

        internal float DamageLimit(ItemData weapon)
        {
            float damage = Mathf.Max(0f, weapon.AttrF(9));
            if ((Gun.Kind)weapon.categoryId is not (Gun.Kind.Laser or Gun.Kind.Blaster or Gun.Kind.AutoCannon or Gun.Kind.Thermo or Gun.Kind.ScatterGun or Gun.Kind.Ionizing))
                return damage;
            var db = NetGame.Db ?? Database.Shared;
            var profile = NetProfiles.CargoScanProfile(OwnerClientId);
            var hull = db.Ship(profile?.ship ?? ShipIndex);
            float stop = (hull?.flightBoth?.fullStopDamage ?? 0f) +
                Mathf.Max(hull?.flightOriginal?.fullStopDamage ?? 0f, hull?.flightFree?.fullStopDamage ?? 0f);
            float boost = 1f;
            var equipment = profile?.equipment ?? (IsOwner ? Session.Equipment : null);
            if (equipment != null)
                foreach (var stack in equipment)
                {
                    var item = stack == null ? null : db.Item(stack.item);
                    if (item == null) continue;
                    stop += item.Attr(138);
                    if (Shop.DeviceType(item) == Device.Type.StrikeCharge)
                        boost = Mathf.Max(boost, item.Attr(Device.DamagePercentAttr, 100) / 100f);
                }
            return damage * boost * Mathf.Max(1f, 1f + stop / 100f);
        }

        internal int MaxWeaponEmpDamage()
        {
            int max = 0;
            var db = NetGame.Db ?? Database.Shared;
            var equipment = NetProfiles.Enabled ? NetProfiles.CargoScanProfile(OwnerClientId)?.equipment : null;
            if (NetProfiles.Enabled && equipment == null) return 0;
            if (equipment != null)
            {
                foreach (var stack in equipment)
                    if (stack != null) max = Mathf.Max(max, db?.Item(stack.item)?.Attr(10) ?? 0);
            }
            else
            {
                foreach (int item in TurretItems) max = Mathf.Max(max, db?.Item(item)?.Attr(10) ?? 0);
                foreach (var stack in WeaponStacks(db, weapons.Value.ToString())) max = Mathf.Max(max, db?.Item(stack.item)?.Attr(10) ?? 0);
            }
            return max;
        }
        /// <summary>The build of this player's customizable ship (Modding.ModShipKits: parts, tier, colours, the save's text),
        /// "" = not a kit ship or its default build; the others show their ship so (its parts load on demand).</summary>
        public string BuildText => build.Value.ToString();
        /// <summary>This player's ship build as the others' games show it (normalized; the default for "" or unknown parts),
        /// null = no kit ship.</summary>
        public Modding.ModShipKits.Build ShownBuild => Modding.ModShipKits.RemoteBuild(ship.Value, BuildText);
        /// <summary>The local player's build text to share: their kit ship's build, "" for another ship (or a text past the
        /// variable's 512 bytes: the default build shows then).</summary>
        static string LocalBuildText()
        {
            if (Modding.ModShipKits.CustomizationOf(Session.ShipIndex) == null) return "";
            string text = Modding.ModShipKits.PlayerBuild(Session.ShipIndex)?.ToString() ?? "";
            return System.Text.Encoding.UTF8.GetByteCount(text) <= 500 ? text : "";
        }
        /// <summary>The primary and secondary weapon items of 'equipment' on their mounts, -1 for an empty slot between two
        /// (at most 12 of each, within the variable's 128 bytes); "" = none.</summary>
        public static string PackWeapons(Database db, System.Collections.Generic.IList<ItemStack> equipment)
        {
            string List(bool secondary) => string.Join(",", Modding.ModHardpoints.WeaponItems(db, equipment, secondary).Take(12).Select(i => i?.index ?? -1));
            string text = List(false) + "|" + List(true);
            if (text == "|") return "";
            if (text.Length > 120) text = text.Substring(0, text.LastIndexOf(',', 120));   // never a cut number
            return text;
        }
        /// <summary>PackWeapons' text as equipment stacks, each in the slot of its place (an empty slot's -1, unknown or
        /// unreadable numbers left out; an older version's text has no -1: its weapons side by side).</summary>
        public static System.Collections.Generic.List<ItemStack> WeaponStacks(Database db, string packed)
        {
            var list = new System.Collections.Generic.List<ItemStack>();
            if (string.IsNullOrEmpty(packed) || db == null) return list;
            foreach (var half in packed.Split('|'))
            {
                var parts = half.Split(',');
                for (int place = 0; place < parts.Length; place++)
                    if (int.TryParse(parts[place], out int n) && n >= 0 && db.Item(n) is ItemData it && (it.type == "primary" || it.type == "secondary"))
                        list.Add(new ItemStack(n, 1) { slot = place + 1 });
            }
            return list;
        }
        /// <summary>The packed turret items as equipment stacks (PlayerTurret.BuildStatic).</summary>
        public static ItemStack[] TurretStacks(FixedString512Bytes packed)
        {
            var items = UnpackTurrets(packed);
            var stacks = new List<ItemStack>(items.Length);
            for (int i = 0; i < items.Length; i++) if (items[i] >= 0) stacks.Add(new ItemStack(items[i], 1) { slot = i + 1 });
            return stacks.ToArray();
        }
    }
}
