// HangarSlots.cs
// Hangar: hardpoint item lists and slot positions (part of the partial Hangar; its fields are in Hangar.cs).

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    public partial class Hangar
    {
        // ---- hardpoint item lists (remake mods) -----------------------------------------------------------------
        /// <summary>Remake mods (players' request 2026-11-13, "Third type of hardpoint"; WeaponMount.accepts): whether slot
        /// 'place' (0-based) of 'type' on 'ship' takes 'item'. A slot's mount is the one MountOrder puts its weapon on (the
        /// built-in ones first, extra slots reusing the mounts in turn); a mount without a list takes anything, so every
        /// original ship does.</summary>
        public static bool SlotAccepts(Database db, int ship, IList<ItemStack> equipment, int type, int place, int item)
        {
            if (db == null || type < 0 || type > 2 || place < 0) return true;
            var mounts = db.MountsOf(ship, type);
            if (mounts.Count == 0) return true;
            int builtIn = 0;
            if (equipment != null) foreach (var e in equipment) if (e != null && e.builtIn && TypeOfItem(db, e.item) == type) builtIn++;
            return mounts[(builtIn + place) % mounts.Count].Accepts(item);
        }
        bool Takes(int type, int place, int item) => SlotAccepts(db, Session.ShipIndex, Session.Equipment, type, place, item);
        /// <summary>The first empty slot of the item's type that takes it, -1 when none.</summary>
        int FreePlaceFor(int item)
        {
            int type = TypeOf(item);
            var slots = SlotsOfType(type);
            for (int p = 0; p < SlotCount(type); p++) if ((p >= slots.Length || slots[p] < 0) && Takes(type, p, item)) return p;
            return -1;
        }
        /// <summary>The slot of the mounted item at 'equipmentIndex' takes 'item' (a swap into it).</summary>
        bool PlaceTakes(int equipmentIndex, int item)
        {
            int at = SlotPositions(db, Session.Equipment)[equipmentIndex];
            return at < 0 || Takes(TypeOf(Session.Equipment[equipmentIndex].item), at, item);
        }
        /// <summary>The mounted item at 'equipmentIndex' may go to slot 'place': that slot takes it, and the one there (if
        /// any) takes its slot in turn.</summary>
        bool CanMoveTo(int equipmentIndex, int place)
        {
            var e = Session.Equipment[equipmentIndex];
            int type = TypeOf(e.item), from = SlotPositions(db, Session.Equipment)[equipmentIndex];
            if (!Takes(type, place, e.item)) return false;
            var slots = SlotsOfType(type);
            int other = place < slots.Length ? slots[place] : -1;
            return other < 0 || other == equipmentIndex || Takes(type, from, Session.Equipment[other].item);
        }
        /// <summary>No slot of this ship takes the weapon at all (the Hangar's "no hardpoint takes it").</summary>
        public bool NoMountTakes(int item)
        {
            int type = TypeOf(item);
            if (type > 2) return false;
            for (int p = 0; p < SlotCount(type); p++) if (Takes(type, p, item)) return false;
            return SlotCount(type) > 0;
        }
        /// <summary>The flown ship's weapons each in a slot that takes it: one that sits in a slot refusing it moves to an
        /// empty one that takes it, else to the hold (the story's unsaleable ones stay). Returns how many went to the hold.</summary>
        public static int FitToMounts(Database db)
        {
            var s = Modding.KitRules.Slots(db.Ship(Session.ShipIndex));
            if (s == null) return 0;
            PinSlots(db, Session.Equipment);
            int moved = 0;
            for (int type = 0; type <= 2; type++)
            {
                int count = type == 0 ? s.primary : type == 1 ? s.secondary : s.turret;
                var stacks = Session.Equipment.Where(e => HasSlot(db, e) && TypeOfItem(db, e.item) == type).OrderBy(e => e.slot).ToList();
                foreach (var e in stacks.ToList())
                {
                    if (SlotAccepts(db, Session.ShipIndex, Session.Equipment, type, e.slot - 1, e.item)) continue;
                    int free = -1;
                    for (int p = 0; p < count && free < 0; p++)
                        if (!stacks.Exists(x => x.slot == p + 1) && SlotAccepts(db, Session.ShipIndex, Session.Equipment, type, p, e.item)) free = p;
                    if (free >= 0) { e.slot = free + 1; continue; }
                    if (!IsSaleable(e.item)) continue;
                    stacks.Remove(e);
                    Session.Equipment.Remove(e);
                    int n = UnitsOf(db, e);
                    if (n > 0) Shop.AddToCargo(e.item, n);
                    moved++;
                }
            }
            return moved;
        }
        /// <summary>Remake (CPU): tells whether anything MountOrder / SlotPositions read changed since the last Changed call (the
        /// database, the equipment list, each stack's presence / item / builtIn / slot, and Session.ShipIndex for
        /// InBuiltInPlace), so a per-frame reader rebuilds its mount-order lists (MountOrder, TurretItems, WeaponItems) only
        /// then. Allocates nothing once its list has grown. Exact (it keeps the values, no hash).</summary>
        public sealed class EquipmentWatch
        {
            Database lastDb;
            IList<ItemStack> lastList;
            int lastShip = int.MinValue;
            readonly List<int> values = new List<int>();

            public bool Changed(Database db, IList<ItemStack> equipment)
            {
                int n = equipment?.Count ?? 0;
                bool changed = !ReferenceEquals(lastDb, db) || !ReferenceEquals(lastList, equipment)
                            || lastShip != Session.ShipIndex || values.Count != n * 4;
                lastDb = db;
                lastList = equipment;
                lastShip = Session.ShipIndex;
                if (values.Count != n * 4)
                {
                    values.Clear();
                    for (int i = 0; i < n * 4; i++) values.Add(int.MinValue);
                }
                for (int i = 0; i < n; i++)
                {
                    var e = equipment[i];
                    changed |= Set(i * 4, e == null ? 1 : 0) | Set(i * 4 + 1, e?.item ?? 0)
                             | Set(i * 4 + 2, e != null && e.builtIn ? 1 : 0) | Set(i * 4 + 3, e?.slot ?? 0);
                }
                return changed;
            }
            bool Set(int at, int value)
            {
                if (values[at] == value) return false;
                values[at] = value;
                return true;
            }
        }
        // ---- slot positions ------------------------------------------------------------------------------------
        static int TypeOfItem(Database db, int item) => db?.Item(item)?.TypeId ?? 4;
        static bool HasSlot(Database db, ItemStack e) => TakesSlot(db, e) && TypeOfItem(db, e.item) <= 3;
        /// <summary>Ship::getSlotPos 0x1a3f8c: each mounted stack's place among its type's slots (0-based; -1 = none: built
        /// in, in a built-in one's place, not mountable). The original keeps one place per slot (Ship+0x6c, null when empty):
        /// Ship::removeEquipment 0x1a3e4c empties the slot and leaves the others where they are, Ship::addEquipment 0x1a4088
        /// fills the type's first empty one, and Level::createPlayer puts each gun on the mount of its slot (Gun::setOffset).
        /// Remake: a stack's 'slot' says its place; one without (0, or a place another stack took first) gets the first free
        /// one, in list order (so an old save's gear stays in the order it had).</summary>
        public static int[] SlotPositions(Database db, IList<ItemStack> equipment)
        {
            var at = new int[equipment?.Count ?? 0];
            var taken = new HashSet<(int type, int place)>();
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = -1;
                var e = equipment[i];
                if (e.slot > 0 && HasSlot(db, e) && taken.Add((TypeOfItem(db, e.item), e.slot - 1))) at[i] = e.slot - 1;
            }
            for (int i = 0; i < at.Length; i++)
            {
                if (at[i] >= 0 || !HasSlot(db, equipment[i])) continue;
                int type = TypeOfItem(db, equipment[i].item), p = 0;
                while (!taken.Add((type, p))) p++;
                at[i] = p;
            }
            return at;
        }
        /// <summary>Writes SlotPositions into the stacks' 'slot' (0 on the ones without a slot), so a later removal leaves its
        /// slot empty instead of moving the others up. Done before every change of the mounted items and on docking.</summary>
        public static void PinSlots(Database db, IList<ItemStack> equipment)
        {
            if (equipment == null) return;
            var at = SlotPositions(db, equipment);
            for (int i = 0; i < at.Length; i++) equipment[i].slot = at[i] + 1;
        }
        /// <summary>The weapons of 'type' (0 primary, 1 secondary) on the ship's mounts: the index into 'equipment' of each
        /// mount's weapon, -1 for an empty slot between them (Level::createPlayer: Gun::setOffset(mounts[getSlotPos])). The
        /// ship's built-in ones (remake mods; they add to its slots) take the first mounts, the slots follow.</summary>
        public static List<int> MountOrder(Database db, IList<ItemStack> equipment, int type)
        {
            var order = new List<int>();
            if (equipment == null) return order;
            for (int i = 0; i < equipment.Count; i++)
                if (equipment[i].builtIn && TypeOfItem(db, equipment[i].item) == type) order.Add(i);
            int first = order.Count;
            var at = SlotPositions(db, equipment);
            for (int i = 0; i < at.Length; i++)
            {
                if (at[i] < 0 || TypeOfItem(db, equipment[i].item) != type) continue;
                while (order.Count <= first + at[i]) order.Add(-1);
                order[first + at[i]] = i;
            }
            return order;
        }
        /// <summary>Remake (players' feedback): the mounted item at 'equipmentIndex' to slot 'place' of its type, changing
        /// places with the item there (if any). Empty slots stay where they are, as in the original; this only adds a way to
        /// rearrange without demounting.</summary>
        public bool MoveToSlot(int equipmentIndex, int place)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count) return false;
            var e = Session.Equipment[equipmentIndex];
            if (!HasSlot(db, e)) return false;
            int type = TypeOf(e.item);
            if (place < 0 || place >= SlotCount(type) || !CanMoveTo(equipmentIndex, place)) return false;
            PinSlots(db, Session.Equipment);
            if (e.slot == place + 1) return false;
            var other = Session.Equipment.Find(x => x != e && x.slot == place + 1 && HasSlot(db, x) && TypeOf(x.item) == type);
            if (other != null) other.slot = e.slot;
            e.slot = place + 1;
            return true;
        }
        /// <summary>The slot after the one of the mounted item at 'equipmentIndex' (the last one wraps to the first); -1 when
        /// its type has a single slot or the item has none (the Ship tab's MOVE).</summary>
        public int NextSlot(int equipmentIndex)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count) return -1;
            var e = Session.Equipment[equipmentIndex];
            int at = SlotPositions(db, Session.Equipment)[equipmentIndex], count = SlotCount(TypeOf(e.item));
            if (at < 0 || count <= 1) return -1;
            for (int k = 1; k < count; k++) if (CanMoveTo(equipmentIndex, (at + k) % count)) return (at + k) % count;   // past slots that refuse it
            return -1;
        }
        /// <summary>Modified: the slot before the one of the mounted item at 'equipmentIndex' (the first one wraps to the last);
        /// -1 as NextSlot (the Ship tab's up arrow).</summary>
        public int PrevSlot(int equipmentIndex)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count) return -1;
            var e = Session.Equipment[equipmentIndex];
            int at = SlotPositions(db, Session.Equipment)[equipmentIndex], count = SlotCount(TypeOf(e.item));
            if (at < 0 || count <= 1) return -1;
            for (int k = 1; k < count; k++) if (CanMoveTo(equipmentIndex, (at + count - k) % count)) return (at + count - k) % count;
            return -1;
        }
        /// <summary>Indices into Session.Equipment of the flown ship's built-in items and of the fitted items in their places
        /// (InBuiltInPlace), in the order of the ship's list.</summary>
        public List<int> BuiltInStacks()
        {
            var list = new List<int>();
            for (int i = 0; i < Session.Equipment.Count; i++)
                if (Session.Equipment[i].builtIn || InBuiltInPlace(db, Session.Equipment[i])) list.Add(i);
            return list;
        }
        /// <summary>Remake mods: a built-in item a fitted one can take over from, like the Specter's cloak (the cloak bay):
        /// one-per-ship equipment (a shield, armor, booster, scanner, drill, cloak...). Built-in weapons and turrets add to
        /// the ship's slots instead.</summary>
        public static bool Replaceable(ItemData it) => it != null && it.TypeId == 3 && !Shop.CanInstallMultiple(Shop.KindOf(it));
        /// <summary>'e' is a fitted item in the place of one of the flown ship's built-in items (the same one-per-ship kind):
        /// it takes no slot, and the built-in one steps aside while it is there (SyncBuiltIn).</summary>
        public static bool InBuiltInPlace(Database db, ItemStack e)
        {
            if (e == null || e.builtIn || db == null) return false;
            var it = db.Item(e.item);
            if (!Replaceable(it)) return false;
            foreach (var b in db.BuiltInItems(Session.ShipIndex)) if (Shop.KindOf(db.Item(b.item)) == Shop.KindOf(it)) return true;
            return false;
        }
        /// <summary>Whether a mounted stack takes one of the ship's slots: not a built-in one, nor a fitted one in a built-in
        /// one's place.</summary>
        public static bool TakesSlot(Database db, ItemStack e) => e != null && !e.builtIn && !InBuiltInPlace(db, e);
        /// <summary>Remake mods: the flown ship's built-in items (ships.json "integrated": "items", Database.BuiltInItems) as
        /// built-in stacks first in Session.Equipment, so everything that reads the mounted items (stats, guns, devices) has
        /// them, while they take no slot (MountedOfType, FitToSlots) and can't be demounted, sold, stored or carried to another
        /// ship (SwitchTo, EquipmentToStore). A built-in stack of another ship goes, a missing one comes (a secondary with its
        /// starting ammo; one kept keeps what is left, the shops' missiles of its type join it); so an item used up (an
        /// emergency system) is back at the next docking. Called where the flown ship can change and as levels start.
        /// Returns whether anything changed.</summary>
        public static bool SyncBuiltIn(Database db)
        {
            if (db == null || Session.Equipment == null) return false;
            bool changed = false;
            // A ship may have been loaded or swapped into a hull whose mod rules forbid some fitted equipment.
            // Return those items to the hold; never silently delete them.
            for (int i = Session.Equipment.Count - 1; i >= 0; i--)
            {
                var e = Session.Equipment[i];
                if (e.builtIn) continue;
                if (string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, e.item))) continue;
                int amount = UnitsOf(db, e);
                Session.Equipment.RemoveAt(i);
                if (amount > 0) Shop.AddToCargo(e.item, amount);
                changed = true;
            }
            var want = db.BuiltInItems(Session.ShipIndex);
            var matched = new bool[want.Count];
            // A fitted item of the same one-per-ship kind has taken a built-in one's place: that one steps aside (counted as
            // matched, so it isn't added; one present goes below).
            var replaced = new bool[want.Count];
            for (int j = 0; j < want.Count; j++)
            {
                var it = db.Item(want[j].item);
                replaced[j] = Replaceable(it) && Session.Equipment.Exists(e => !e.builtIn && Shop.KindOf(db.Item(e.item)) == Shop.KindOf(it));
            }
            for (int i = Session.Equipment.Count - 1; i >= 0; i--)
            {
                var e = Session.Equipment[i];
                if (!e.builtIn) continue;
                int k = -1;
                for (int j = 0; j < want.Count; j++) if (!matched[j] && want[j].item == e.item) { k = j; break; }
                if (k >= 0 && !replaced[k]) matched[k] = true;
                else { Session.Equipment.RemoveAt(i); changed = true; }
            }
            int at = 0;
            while (at < Session.Equipment.Count && Session.Equipment[at].builtIn) at++;
            for (int j = 0; j < want.Count; j++)
            {
                if (matched[j] || replaced[j]) continue;
                Session.Equipment.Insert(at++, new ItemStack(want[j].item, want[j].amount) { builtIn = true });
                changed = true;
            }
            if (changed) Session.SelectedSecondary = -1;
            PinSlots(db, Session.Equipment);   // the slots as they are now: an item used up in flight leaves its slot empty
            return changed;
        }
    }
}
