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
        public static bool SlotAccepts(Database db, int ship, IList<ItemStack> equipment, int type, int place, int item) =>
            SlotAccepts(db, ship, equipment, type, place, item, ship == Session.ShipIndex && equipment == Session.Equipment && Session.DeathLoaner);

        public static bool SlotAccepts(Database db, int ship, IList<ItemStack> equipment, int type, int place, int item, bool loaner)
        {
            if (db == null || type < 0 || type > 2 || place < 0) return true;
            var mounts = db.MountsOf(ship, type);
            if (mounts.Count == 0) return true;
            int builtIn = 0;
            if (equipment != null) foreach (var e in equipment)
                if (e != null && TypeOfItem(db, e.item) == type && (e.builtIn || IntegratedItemDefault(db, ship, e) != null)
                    && !RentalSlot(db, ship, e, loaner)) builtIn++;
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
                    bool Fits(int place) => place >= 0 && place < count &&
                        (type != 1 || Modding.ShipClassRules.SecondarySlotFits(db.Item(e.item), db.Ship(Session.ShipIndex), place + 1)) &&
                        SlotAccepts(db, Session.ShipIndex, Session.Equipment, type, place, e.item);
                    if (Fits(e.slot - 1)) continue;
                    int free = -1;
                    for (int p = 0; p < count && free < 0; p++)
                        if (!stacks.Exists(x => x.slot == p + 1) && Fits(p)) free = p;
                    if (free >= 0) { e.slot = free + 1; continue; }
                    if (!e.builtIn && !IsSaleable(e.item)) continue;
                    stacks.Remove(e);
                    Session.Equipment.Remove(e);
                    if (e.builtIn) continue;   // a rejected rental never becomes owned cargo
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
                            || lastShip != Session.ShipIndex || values.Count != n * 5;
                lastDb = db;
                lastList = equipment;
                lastShip = Session.ShipIndex;
                if (values.Count != n * 5)
                {
                    values.Clear();
                    for (int i = 0; i < n * 5; i++) values.Add(int.MinValue);
                }
                for (int i = 0; i < n; i++)
                {
                    var e = equipment[i];
                    changed |= Set(i * 5, e == null ? 1 : 0) | Set(i * 5 + 1, e?.item ?? 0)
                             | Set(i * 5 + 2, e != null && e.builtIn ? 1 : 0) | Set(i * 5 + 3, e?.slot ?? 0)
                             | Set(i * 5 + 4, e?.integratedMount ?? 0);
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
        public static int[] SlotPositions(Database db, IList<ItemStack> equipment) =>
            SlotPositions(db, equipment, e => HasSlot(db, e));

        public static int[] WeaponSlotPositions(Database db, int ship, IList<ItemStack> equipment, bool loaner) =>
            SlotPositions(db, equipment, e => e != null && TypeOfItem(db, e.item) <= 2 &&
                (e.builtIn ? RentalSlot(db, ship, e, loaner) : IntegratedItemDefault(db, ship, e) == null));

        static int[] SlotPositions(Database db, IList<ItemStack> equipment, System.Func<ItemStack, bool> takes)
        {
            var at = new int[equipment?.Count ?? 0];
            var taken = new HashSet<(int type, int place)>();
            for (int i = 0; i < at.Length; i++)
            {
                at[i] = -1;
                var e = equipment[i];
                if (e != null && e.slot > 0 && takes(e) && taken.Add((TypeOfItem(db, e.item), e.slot - 1))) at[i] = e.slot - 1;
            }
            for (int i = 0; i < at.Length; i++)
            {
                if (at[i] >= 0 || !takes(equipment[i])) continue;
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
                if ((equipment[i].builtIn || IntegratedItemDefault(db, Session.ShipIndex, equipment[i]) != null) &&
                    !TakesSlot(db, equipment[i]) && TypeOfItem(db, equipment[i].item) == type) order.Add(i);
            // A replacement stays on its original physical mount, even when identical factory weapons are present.
            order = order.OrderBy(i => equipment[i].integratedMount > 0 ? equipment[i].integratedMount : int.MaxValue).ToList();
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
            if (e.builtIn || !HasSlot(db, e)) return false;
            int type = TypeOf(e.item);
            if (place < 0 || place >= SlotCount(type) || !CanMoveTo(equipmentIndex, place) || !CanMoveSecondary(equipmentIndex, place)) return false;
            PinSlots(db, Session.Equipment);
            if (e.slot == place + 1) return false;
            var other = Session.Equipment.Find(x => x != e && x.slot == place + 1 && HasSlot(db, x) && TypeOf(x.item) == type);
            if (other?.builtIn == true) return false;
            if (other != null) other.slot = e.slot;
            e.slot = place + 1;
            return true;
        }


        bool CanMoveSecondary(int equipmentIndex, int place)
        {
            var e = Session.Equipment[equipmentIndex];
            if (TypeOf(e.item) != 1) return true;
            var ship = db.Ship(Session.ShipIndex);
            if (!Modding.ShipClassRules.HasSecondaryReservations(ship)) return true;
            if (!Modding.ShipClassRules.SecondarySlotFits(db.Item(e.item), ship, place + 1)) return false;
            var positions = SlotPositions(db, Session.Equipment);
            int from = positions[equipmentIndex];
            for (int i = 0; i < positions.Length; i++)
                if (positions[i] == place && TypeOf(Session.Equipment[i].item) == 1 &&
                    !Modding.ShipClassRules.SecondarySlotFits(db.Item(Session.Equipment[i].item), ship, from + 1)) return false;
            return true;
        }


        int NextLegalSlot(int equipmentIndex, int direction)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count) return -1;
            var e = Session.Equipment[equipmentIndex];
            int at = SlotPositions(db, Session.Equipment)[equipmentIndex], count = SlotCount(TypeOf(e.item));
            if (e.builtIn || at < 0 || at >= count || count <= 1) return -1;
            for (int i = 1; i < count; i++)
            {
                int to = (at + direction * i + count) % count;
                if (CanMoveTo(equipmentIndex, to) && CanMoveSecondary(equipmentIndex, to)) return to;
            }
            return -1;
        }
        /// <summary>The slot after the one of the mounted item at 'equipmentIndex' (the last one wraps to the first); -1 when
        /// its type has a single slot or the item has none (the Ship tab's MOVE).</summary>
        public int NextSlot(int equipmentIndex)
        {
            return NextLegalSlot(equipmentIndex, 1);
        }
        /// <summary>Modified: the slot before the one of the mounted item at 'equipmentIndex' (the first one wraps to the last);
        /// -1 as NextSlot (the Ship tab's up arrow).</summary>
        public int PrevSlot(int equipmentIndex)
        {
            return NextLegalSlot(equipmentIndex, -1);
        }
        /// <summary>Indices into Session.Equipment of the flown ship's built-in items and of the fitted items in their places
        /// (InBuiltInPlace), in the order of the ship's list.</summary>
        public List<int> BuiltInStacks()
        {
            var list = new List<int>();
            for (int i = 0; i < Session.Equipment.Count; i++)
                if (!TakesSlot(db, Session.Equipment[i]) && (Session.Equipment[i].builtIn || InBuiltInPlace(db, Session.Equipment[i]))) list.Add(i);
            return list.OrderBy(i => Session.Equipment[i].integratedMount > 0 ? Session.Equipment[i].integratedMount : int.MaxValue).ToList();
        }


        /// <summary>The original item for a dedicated factory mount on this hull, or null for ordinary fittings and rentals.</summary>
        public static ItemStack IntegratedItemDefault(Database db, int ship, ItemStack stack)
        {
            if (db == null || stack == null || stack.integratedMount <= 0) return null;
            var list = db.BuiltInItems(ship);
            if (stack.integratedMount > list.Count) return null;
            var original = list[stack.integratedMount - 1];
            var factory = db.Item(original.item);
            var fitted = db.Item(stack.item);
            return CompatibleIntegratedItem(factory, fitted) && (!stack.builtIn || original.item == stack.item) ? original : null;
        }


        // Weapons match their hardpoint type; equipment must fulfil the same role (including mod device kinds).
        static bool CompatibleIntegratedItem(ItemData factory, ItemData fitted) => factory != null && fitted != null &&
            factory.TypeId >= 0 && factory.TypeId <= 3 && fitted.TypeId == factory.TypeId &&
            (factory.TypeId != 3 || Shop.KindOf(factory) == Shop.KindOf(fitted));


        // Preserve the public weapon helpers used by existing integrations and tests.
        public static ItemStack IntegratedWeaponDefault(Database db, int ship, ItemStack stack) =>
            TypeOfItem(db, stack?.item ?? -1) <= 2 ? IntegratedItemDefault(db, ship, stack) : null;

        public bool CanReplaceIntegratedWeapon(int equipmentIndex, int item) => TypeOf(item) <= 2 && CanReplaceIntegratedItem(equipmentIndex, item);

        public bool ReplaceIntegratedWeapon(int equipmentIndex, int item) => TypeOf(item) <= 2 && ReplaceIntegratedItem(equipmentIndex, item);

        public int[] IntegratedWeaponReplacements(int equipmentIndex) => IntegratedItemReplacements(equipmentIndex).Where(item => TypeOf(item) <= 2).ToArray();
        /// <summary>Remake mods: a built-in item a fitted one can take over from, like the Specter's cloak (the cloak bay):
        /// one-per-ship equipment (a shield, armor, booster, scanner, drill, cloak...). Built-in weapons and turrets add to
        /// the ship's slots instead.</summary>
        public static bool Replaceable(ItemData it) => it != null && it.TypeId == 3 && !Shop.CanInstallMultiple(Shop.KindOf(it));
        /// <summary>'e' is a fitted item in the place of one of the flown ship's built-in items (the same one-per-ship kind):
        /// it takes no slot, and the built-in one steps aside while it is there (SyncBuiltIn).</summary>
        public static bool InBuiltInPlace(Database db, ItemStack e)
        {
            if (e == null || e.builtIn || db == null) return false;
            if (IntegratedItemDefault(db, Session.ShipIndex, e) != null) return true;
            var it = db.Item(e.item);
            if (!Replaceable(it)) return false;
            var factory = db.BuiltInItems(Session.ShipIndex);
            for (int j = 0; j < factory.Count; j++)
                if (CompatibleIntegratedItem(db.Item(factory[j].item), it) &&
                    !Session.Equipment.Exists(x => !x.builtIn && x.integratedMount == j + 1 && IntegratedItemDefault(db, Session.ShipIndex, x) != null)) return true;
            // Legacy rental integrations retain their existing one-per-ship replacement rule.
            if (!Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots)
                foreach (var b in HullBuiltInItems(db, Session.ShipIndex, Session.DeathLoaner).Skip(factory.Count))
                    if (Shop.KindOf(db.Item(b.item)) == Shop.KindOf(it)) return true;
            return false;
        }


        /// <summary>Whether a mounted stack takes one of the ship's slots: not a built-in one, nor a fitted one in a built-in
        /// one's place.</summary>
        // Emergency rentals occupy normal slots; true hull integrations retain their dedicated mounts.
        static bool RentalSlot(Database db, int ship, ItemStack e, bool loaner) =>
            loaner && e.builtIn && Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots && !db.BuiltInItems(ship).Exists(b => b.item == e.item);

        static bool RentalBuiltIn(Database db, ItemStack e) =>
            e != null && e.builtIn && Session.DeathLoaner && db != null &&
            !db.BuiltInItems(Session.ShipIndex).Exists(b => b.item == e.item);
        /// <summary>Whether a mounted stack takes one of the ship's slots: not a built-in one, nor a fitted one in a built-in
        /// one's place.</summary>
        public static bool TakesSlot(Database db, ItemStack e) =>
            e != null && (e.builtIn ? Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots && RentalBuiltIn(db, e) : !InBuiltInPlace(db, e));


        /// <summary>Remake mods: the flown ship's built-in items (ships.json "integrated": "items", Database.BuiltInItems) as
        /// built-in stacks first in Session.Equipment, so everything that reads the mounted items (stats, guns, devices) has
        /// them, while they take no slot (MountedOfType, FitToSlots) and can't be demounted, sold, stored or carried to another
        /// ship (SwitchTo, EquipmentToStore). A built-in stack of another ship goes, a missing one comes (a secondary with its
        /// starting ammo; one kept keeps what is left, the shops' missiles of its type join it); so an item used up (an
        /// emergency system) is back at the next docking. Called where the flown ship can change and as levels start.
        /// Returns whether anything changed.</summary>
        static int ReturnForbiddenFitted(Database db)
        {
            int moved = 0;
            for (int i = Session.Equipment.Count - 1; i >= 0; i--)
            {
                var e = Session.Equipment[i];
                // Integrated hull equipment is separate from player-fittable hardpoints.
                if (e.builtIn || string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, e.item))) continue;
                int amount = UnitsOf(db, e);
                Session.Equipment.RemoveAt(i);
                RestoreIntegratedItem(db, e);
                if (amount > 0) Shop.AddToCargo(e.item, amount);
                moved++;
            }
            return moved;
        }


        // Emergency equipment is tied to the loaned hull, never a recoverable or tradeable asset.
        // Build the owned fitting before adding rental items. No live Session state is used,
        // so this works for remote profiles, the host and journal replay.
        public static List<ItemStack> FitRecoveredLoanerEquipment(Database db, int ship,
            List<ItemStack> recovered, List<ItemStack> overflow)
        {
            var fitted = new List<ItemStack>();
            var hull = db.Ship(ship);
            var slots = Modding.KitRules.Slots(hull);
            var integrated = db.BuiltInItems(ship);
            var capacity = slots == null ? new int[4] : new[] { slots.primary, slots.secondary, slots.turret, slots.equipment };
            var used = new HashSet<(int type, int slot)>();
            foreach (var entry in recovered)
            {
                var item = db.Item(entry.item);
                int type = item?.TypeId ?? -1;
                int slot = 0;
                bool allowed = slots != null && type >= 0 && type <= 3 &&
                    Modding.ModContent.ItemAvailableFor(entry.item, "equipment") &&
                    string.IsNullOrEmpty(ClassRefusal(db, ship, entry.item)) &&
                    !(GalaxyMap.IsKhadorDrive(entry.item) && GalaxyMap.HasIntegratedDrive(ship));
                if (allowed && !Shop.CanInstallMultiple(Shop.KindOf(item)) && type != 2 &&
                    !DuplicateSecondaryMountAllowed(db, entry.item, fitted, Modding.ModContent.MultipleSecondaryMountsEnabled) &&
                    fitted.Exists(e => Shop.Replaces(item, db.Item(e.item)))) allowed = false;
                bool integratedPlace = allowed && Replaceable(item) &&
                    integrated.Exists(e => Shop.KindOf(db.Item(e.item)) == Shop.KindOf(item));
                if (allowed && !integratedPlace && !BayTakes(db, ship, entry.item, fitted))
                {
                    int limit = capacity[type];
                    for (int n = 1; n <= limit; n++)
                        if (!used.Contains((type, n)) && (type != 1 ||
                            Modding.ShipClassRules.SecondarySlotFits(item, hull, n))) { slot = n; break; }
                    if (slot == 0) allowed = false;
                }
                if (!allowed)
                {
                    overflow.Add(new ItemStack(entry.item, entry.amount));
                    continue;
                }
                if (slot > 0) used.Add((type, slot));
                fitted.Add(new ItemStack(entry.item, entry.amount) { slot = slot });
            }
            return fitted;
        }


        public static List<ItemStack> HullBuiltInItems(Database db, int ship, bool deathLoaner,
            List<ItemStack> owned = null)
        {
            var integrated = db.BuiltInItems(ship);
            if (!deathLoaner) return integrated;
            var result = new List<ItemStack>(integrated);
            var hull = db.Ship(ship);
            var slots = Modding.KitRules.Slots(hull);
            if (slots == null) return result;
            var free = new[] { slots.primary, slots.secondary, slots.turret, slots.equipment };
            var secondaryUsed = new HashSet<int>();
            bool fill = Modding.ModPvpPiracy.RentalFillEmptySlotsOnly && owned != null;
            var bayOccupants = owned != null ? new List<ItemStack>(owned) : new List<ItemStack>();
            if (fill) free[3] += BaySlot(db, ship, owned);
            if (fill)
                foreach (var entry in owned)
                {
                    if (entry == null || entry.builtIn) continue;
                    var item = db.Item(entry.item);
                    int type = item?.TypeId ?? -1;
                    if (type < 0 || type > 3) continue;
                    if (IntegratedItemDefault(db, ship, entry) != null || (Replaceable(item) && integrated.Exists(e => Shop.KindOf(db.Item(e.item)) == Shop.KindOf(item)))) continue;
                    free[type]--;
                    if (type == 1 && entry.slot > 0) secondaryUsed.Add(entry.slot);
                }
            foreach (int id in Modding.ModPvpPiracy.RentalLoadout(ship))
            {
                var item = db.Item(id);
                if (item == null || item.TypeId < 0 || item.TypeId > 3 ||
                    !string.IsNullOrEmpty(ClassRefusal(db, ship, id))) continue;
                int type = item.TypeId;
                if (integrated.Exists(e => e.item == id)) continue;
                if (type == 3 && !Shop.CanInstallMultiple(Shop.KindOf(item)) &&
                    (result.Exists(e => Shop.KindOf(db.Item(e.item)) == Shop.KindOf(item)) ||
                     (fill && owned.Exists(e => !e.builtIn && Shop.KindOf(db.Item(e.item)) == Shop.KindOf(item))))) continue;
                bool dedicatedBay = type == 3 && BayTakes(db, ship, id, bayOccupants);
                if ((Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots || fill) && free[type] <= 0 && !dedicatedBay) continue;
                int slot = 0;
                if (type == 1)
                {
                    for (int n = 1; n <= slots.secondary; n++)
                        if (!secondaryUsed.Contains(n) && Modding.ShipClassRules.SecondarySlotFits(item, hull, n))
                        { slot = n; break; }
                    if (slot == 0) continue;
                    secondaryUsed.Add(slot);
                }
                if (!dedicatedBay) free[type]--;
                var rental = new ItemStack(id, 1) { builtIn = true, slot = slot };
                result.Add(rental);
                bayOccupants.Add(rental);
            }
            return result;
        }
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
            bool changed = ReturnForbiddenFitted(db) > 0;
            var want = HullBuiltInItems(db, Session.ShipIndex, Session.DeathLoaner, Session.Equipment);
            var matched = new bool[want.Count];
            var replaced = new bool[want.Count];
            int integratedCount = db.BuiltInItems(Session.ShipIndex).Count;
            // Validate saved dedicated mount claims; at most one owned replacement per factory mount.
            foreach (var e in Session.Equipment)
            {
                if (e.builtIn || e.integratedMount == 0) continue;
                if (IntegratedItemDefault(db, Session.ShipIndex, e) != null && !replaced[e.integratedMount - 1])
                    replaced[e.integratedMount - 1] = true;
                else { e.integratedMount = 0; e.integratedAmmo = 0; changed = true; }
            }
            for (int j = 0; j < want.Count; j++)
            {
                var it = db.Item(want[j].item);
                if (replaced[j] || !Replaceable(it)) continue;
                // Old saves used a kind-only substitution. Bind each owned item to at most one factory mount.
                var legacy = Session.Equipment.Find(e => !e.builtIn && e.integratedMount == 0 && Shop.KindOf(db.Item(e.item)) == Shop.KindOf(it));
                if (legacy == null) continue;
                replaced[j] = true;
                if (j < integratedCount)
                {
                    var original = Session.Equipment.Find(e => e.builtIn && (e.integratedMount == j + 1 || e.integratedMount == 0 && e.item == want[j].item));
                    legacy.integratedMount = j + 1;
                    legacy.integratedAmmo = Stacked(db, want[j].item) ? Mathf.Max(0, original?.amount ?? want[j].amount) : 0;
                    changed = true;
                }
            }
            // Match identified factory items first, so repeated identical items cannot take each other's mounts.
            for (int i = 0; i < Session.Equipment.Count; i++)
            {
                var e = Session.Equipment[i];
                if (!e.builtIn || e.integratedMount == 0) continue;
                int k = e.integratedMount - 1;
                if (IntegratedItemDefault(db, Session.ShipIndex, e) != null && !matched[k] && !replaced[k]) matched[k] = true;
                else { Session.Equipment.RemoveAt(i--); changed = true; }
            }
            for (int i = 0; i < Session.Equipment.Count; i++)
            {
                var e = Session.Equipment[i];
                if (!e.builtIn || e.integratedMount != 0) continue;
                int k = -1;
                for (int j = 0; j < want.Count; j++) if (!matched[j] && !replaced[j] && want[j].item == e.item) { k = j; break; }
                if (k < 0) { Session.Equipment.RemoveAt(i--); changed = true; continue; }
                matched[k] = true;
                if (k < integratedCount && TypeOfItem(db, e.item) <= 3) { e.integratedMount = k + 1; changed = true; }
            }
            int at = 0;
            while (at < Session.Equipment.Count && Session.Equipment[at].builtIn) at++;
            for (int j = 0; j < want.Count; j++)
            {
                if (matched[j] || replaced[j]) continue;
                if (Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots && RentalBuiltIn(db, new ItemStack(want[j].item, want[j].amount) { builtIn = true }))
                {
                    int type = TypeOfItem(db, want[j].item);
                    var capacity = Modding.KitRules.Slots(db.Ship(Session.ShipIndex));
                    int limit = type switch { 0 => capacity?.primary ?? 0, 1 => capacity?.secondary ?? 0, 2 => capacity?.turret ?? 0,
                        3 => (capacity?.equipment ?? 0) + Session.ModLevel(2) + BaySlot(db, Session.ShipIndex, Session.Equipment), _ => 0 };
                    if (Session.Equipment.Count(e => TakesSlot(db, e) && TypeOfItem(db, e.item) == type) >= limit &&
                        !(type == 3 && BayTakes(db, Session.ShipIndex, want[j].item, Session.Equipment))) continue;
                }
                Session.Equipment.Insert(at++, new ItemStack(want[j].item, want[j].amount) { builtIn = true, slot = want[j].slot,
                    integratedMount = j < integratedCount && TypeOfItem(db, want[j].item) <= 3 ? j + 1 : 0 });
                changed = true;
            }
            var slots = Modding.KitRules.Slots(db.Ship(Session.ShipIndex));
            if (Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots && Session.DeathLoaner && slots != null)
            {
                for (int type = 0; type <= 3; type++)
                {
                    int limit = type switch { 0 => slots.primary, 1 => slots.secondary, 2 => slots.turret, 3 => slots.equipment + Session.ModLevel(2) + BaySlot(db, Session.ShipIndex, Session.Equipment), _ => 0 };
                    while (Session.Equipment.Count(e => TakesSlot(db, e) && TypeOfItem(db, e.item) == type) >
                        (type == 3 ? slots.equipment + Session.ModLevel(2) + BaySlot(db, Session.ShipIndex, Session.Equipment) : limit))
                    {
                        int rentalIndex = Session.Equipment.FindLastIndex(e => RentalBuiltIn(db, e) && TypeOfItem(db, e.item) == type && !HasEquipmentBay(db, Session.ShipIndex, e.item));
                        if (rentalIndex < 0) rentalIndex = Session.Equipment.FindLastIndex(e => RentalBuiltIn(db, e) && TypeOfItem(db, e.item) == type);
                        if (rentalIndex < 0) break;
                        Session.Equipment.RemoveAt(rentalIndex);
                        changed = true;
                    }
                }
            }
            PinSlots(db, Session.Equipment);
            if (slots != null && FitReservedSecondarySlots(db, slots.secondary) > 0) changed = true;
            if (changed) Session.SelectedSecondary = -1;
            PinSlots(db, Session.Equipment);   // the slots as they are now: an item used up in flight leaves its slot empty
            return changed;
        }
    }
}
