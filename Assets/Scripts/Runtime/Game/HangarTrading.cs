// HangarTrading.cs
// Hangar: trading, blueprint ingredients and mounting (part of the partial Hangar; its fields are in Hangar.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    public partial class Hangar
    {
        /// <summary>The trades until EndBatch are of one item, one way: the shared stock hears of them as one change.</summary>
        public void BeginBatch() { batching = true; batchItem = -1; batchDelta = 0; batchPrice = 0; }
        public void EndBatch()
        {
            batching = false;
            if (batchItem >= 0 && batchDelta != 0) GameHooks.StockItemChanged?.Invoke(Station, batchItem, batchDelta, batchPrice);
            batchItem = -1;
            batchDelta = 0;
        }
        /// <summary>A unit bought (-1, at 'price') or sold (+1) for the shared stock: at once, or into the batch.</summary>
        void Shared(int item, int delta, int price)
        {
            Modding.ModScripts.Raise("trade", item, -delta, price, Station);   // the mod scripts: +1 bought, -1 sold
            // Local ledger prices must see each unit before the next quote, including bulk trades.
            if (!batching || !NetSession.Active && Modding.ModAdvancedEconomy.DynamicPricing) { GameHooks.StockItemChanged?.Invoke(Station, item, delta, price); return; }
            if (batchItem >= 0 && batchItem != item) { EndBatch(); batching = true; }   // (never in a shop's batch: one item)
            batchItem = item;
            batchDelta += delta;
            batchPrice = price;
        }
        /// <summary>Buy one unit (Item::transaction(true)). 'need' = missing credits on NoCredits.</summary>
        public Result Buy(int item, out int need)
        {
            need = 0;
            if (!Storage && GameHooks.AdvancedPricedItem?.Invoke(Station, item) == true) return Result.NoStock;
            if (!Storage && !Modding.ModContent.ItemAvailableFor(item, "shops")) return Result.NoStock;
            var row = Stock.items.Find(s => s.item == item && s.amount > 0);
            if (row == null) return Result.NoStock;
            if (Settings.MountedAmmoCargo && Shop.FreeCargo(db) <= 0) return Result.HoldFull;
            if (Crew.CargoPartner != null && Crew.HoldFree(db, Crew.CargoPartner) <= 0) return Result.HoldFull;   // remake: another crew hold's room
            bool free = !Storage && Stock.FreeOf(item) > 0;   // step 67's gifted mines (StationStock.freeUnits)
            int price = Storage || Cheats.FreeShopping || free ? 0 : BuyPriceOf(item);
            if (Session.Credits < price) { need = (int)(price - Session.Credits); return Result.NoCredits; }
            row.amount--;
            if (row.amount <= 0) Stock.items.Remove(row);
            if (free) Stock.TakeFree(item);
            if (!Storage) Shared(item, -1, price);   // multiplayer: the shared stock
            AddToCargo(item, 1);
            if (price > 0) ChangeCredits(-price);
            if (Storage && TransferTo == null) Career.RecoverCost(row, 1);
            if (!Storage) Career.Bought(item, price);   // remake multiplayer career: what it cost, for the profit of its sale
            Session.SeenItems.Add(item);
            if (Session.IsBooze(item)) Session.BoozeTypes.Add(item);   // HangarWindow::transaction: Status+0xac
            return Result.Ok;
        }
        /// <summary>Sell one unit (Item::transaction(false)): same price as buying, the unit joins the station's stock.</summary>
        public Result Sell(int item)
        {
            if (!Storage && GameHooks.AdvancedPricedItem?.Invoke(Station, item) == true) return Result.NothingToSell;
            var stack = Session.Cargo.Find(s => s.item == item && s.amount > 0 && !s.builtIn);
            if (stack == null) return Result.NothingToSell;
            if (!IsSaleable(item)) return Result.NotSaleable;
            int salePrice = Storage ? 0 : SellPriceOf(item);
            if (TransferTo != null && Crew.HoldFree(db, TransferTo) <= 0) return Result.HoldFull;   // remake: a crew hold's room
            stack.amount--;
            if (stack.amount <= 0) Session.Cargo.Remove(stack);
            var row = Stock.items.Find(s => s.item == item);
            if (row != null) row.amount++;
            else
            {
                int at = Stock.items.FindIndex(s => s.item > item);
                row = new ItemStack(item, 1);
                Stock.items.Insert(at < 0 ? Stock.items.Count : at, row);   // the stock stays in index order
            }
            if (Storage && TransferTo == null) Career.StoreCost(row, 1);
            if (!Storage) Shared(item, 1, salePrice);   // multiplayer: the shared stock
            if (!Storage)
            {
                int got = salePrice;
                ChangeCredits(got);
                Career.Sold(item, got);   // remake multiplayer career: the profit over its cost
            }
            Session.SeenItems.Add(item);
            if (Session.IsBooze(item)) Session.BoozeTypes.Add(item);   // HangarWindow::selectItem: a committed booze trade
            return Result.Ok;
        }
        /// <summary>Remake (players' request, the "Sell All" thread 2026-10-22: a big hold of many goods took a held arrow per
        /// stack): every commodity in the hold sold (Storage: stored) at once, the shared stock hearing one message per item.
        /// Kept: Energy Cells (the cloak's and the drives' fuel) and what can't be sold. The units sold.</summary>
        public int SellAllCommodities()
        {
            int sold = 0;
            BeginBatch();
            foreach (var stack in Session.Cargo.ToArray())
            {
                var it = db.Item(stack.item);
                if (it == null || it.TypeId <= 3 || stack.item == Flight.Cloak.EnergyCellItem || !IsSaleable(stack.item)) continue;
                while (Sell(stack.item) == Result.Ok) sold++;
            }
            EndBatch();
            return sold;
        }
        /// <summary>Remake: the hold has a commodity SellAllCommodities would sell.</summary>
        public bool HasCommoditiesToSell() => Session.Cargo.Exists(s => s.amount > 0 && db.Item(s.item) is ItemData it && it.TypeId > 3
                                                                       && s.item != Flight.Cloak.EnergyCellItem && IsSaleable(s.item));
        /// <summary>Status::changeCredits: never below 0. Remake (64-bit credits): the original ignored a change over
        /// 1 000 000 000 as absurd, which let a mod ship priced over that be bought for nothing (and sold for nothing).</summary>
        static void ChangeCredits(long delta)
        {
            Session.Credits = System.Math.Max(0L, Session.SaturatingAdd(Session.Credits, delta));
        }
        static void AddToCargo(int item, int amount) => Shop.AddToCargo(item, amount);
        // ---- blueprint ingredients -----------------------------------------------------------------------------
        // Remake (a player's wish, 2026-10-18: "treat the stuff stored at Kaamo as accessible for blueprint building"): at
        // the owned club a blueprint takes its ingredients from the hold and then from the storage, without the trip
        // through the Store tab.

        /// <summary>The units of 'item' a blueprint can take here: the hold's, at the owned club the storage's too.</summary>
        public int BlueprintSupply(int item) => CargoOf(item) + (Storage ? StockOf(item) : 0);
        /// <summary>One unit of 'item' out for a blueprint: from the hold, else at the owned club from the storage.</summary>
        public bool TakeForBlueprint(int item)
        {
            if (CargoOf(item) > 0) { Shop.RemoveFromCargo(item, 1); return true; }
            var row = Storage ? Stock.items.Find(s => s.item == item && s.amount > 0) : null;
            if (row == null) return false;
            if (--row.amount <= 0) Stock.items.Remove(row);
            return true;
        }
        /// <summary>Units a blueprint hands back (a freight refused): into the hold; at the owned club what the hold has no
        /// room for goes into the storage, where it may have come from.</summary>
        public void ReturnFromBlueprint(int item, int units)
        {
            int store = Storage ? Mathf.Clamp(units - Mathf.Max(0, MaxLoad - Load), 0, units) : 0;
            Shop.AddToCargo(item, units - store);
            if (store > 0) KaamoClub.AddToStorage(new[] { new ItemStack(item, store) });
        }
        // ---- mounting ------------------------------------------------------------------------------------------
        /// <summary>Whether this is a repeated secondary on another hardpoint.</summary>
        public static bool IsDuplicateSecondaryMount(Database db, int item, IList<ItemStack> equipment)
        {
            if (db?.Item(item)?.TypeId != 1 || equipment == null) return false;
            foreach (var e in equipment) if (e != null && e.item == item) return true;
            return false;
        }
        /// <summary>The duplicate mount exception is only available when an active mod explicitly opts in.</summary>
        public static bool DuplicateSecondaryMountAllowed(Database db, int item, IList<ItemStack> equipment, bool enabled) =>
            enabled && IsDuplicateSecondaryMount(db, item, equipment);


        static int FitReservedSecondarySlots(Database db, int capacity)
        {
            var ship = db.Ship(Session.ShipIndex);
            if (!Modding.ShipClassRules.HasSecondaryReservations(ship)) return 0;
            var used = new HashSet<int>();
            var invalid = new List<ItemStack>();
            foreach (var e in Session.Equipment)
            {
                if (e.builtIn || IntegratedItemDefault(db, Session.ShipIndex, e) != null || db.Item(e.item)?.TypeId != 1) continue;
                if (e.slot > 0 && e.slot <= capacity && Modding.ShipClassRules.SecondarySlotFits(db.Item(e.item), ship, e.slot) && used.Add(e.slot)) continue;
                invalid.Add(e);
            }
            int removed = 0;
            foreach (var e in invalid)
            {
                int free = 0;
                for (int slot = 1; slot <= capacity; slot++)
                    if (!used.Contains(slot) && Modding.ShipClassRules.SecondarySlotFits(db.Item(e.item), ship, slot)) { free = slot; break; }
                if (free > 0) { e.slot = free; used.Add(free); continue; }
                Session.Equipment.Remove(e);
                if (e.amount > 0) Shop.AddToCargo(e.item, e.amount);
                removed++;
            }
            return removed;
        }


        int FreeSecondarySlot(int item)
        {
            var places = SlotsOfType(1);
            var ship = db.Ship(Session.ShipIndex);
            for (int i = 0; i < SlotCount(1) && i < places.Length; i++)
                if (places[i] < 0 && Takes(1, i, item) && Modding.ShipClassRules.SecondarySlotFits(db.Item(item), ship, i + 1)) return i + 1;
            return 0;
        }


        /// <summary>Only a compatible owned item can replace the selected dedicated factory mount. Rentals are excluded.</summary>
        public bool CanReplaceIntegratedItem(int equipmentIndex, int item)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count || !Session.Cargo.Exists(e => e.item == item && e.amount > 0 && !e.builtIn)) return false;
            var current = Session.Equipment[equipmentIndex];
            var original = IntegratedItemDefault(db, Session.ShipIndex, current);
            var data = db.Item(item);
            if (original == null || !CompatibleIntegratedItem(db.Item(original.item), data) || current.item == item ||
                (!current.builtIn && !IsSaleable(current.item)) || !Modding.ModContent.ItemAvailableFor(item, "equipment") ||
                !string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, item)) ||
                (GalaxyMap.IsKhadorDrive(item) && GalaxyMap.HasIntegratedDrive(Session.ShipIndex))) return false;
            if (Replaceable(data) && Session.Equipment.Where((e, i) => i != equipmentIndex).Any(e => Shop.Replaces(data, db.Item(e.item)))) return false;
            // Keep the existing secondary duplicate policy; integrated mounts are outside numbered slot reservations.
            if (data.TypeId == 1 && !Shop.CanInstallMultiple(Shop.KindOf(data)) &&
                Session.Equipment.Where((e, i) => i != equipmentIndex).Any(e => Shop.Replaces(data, db.Item(e.item))) &&
                !DuplicateSecondaryMountAllowed(db, item, Session.Equipment, Modding.ModContent.MultipleSecondaryMountsEnabled)) return false;
            return true;
        }


        public int[] IntegratedItemReplacements(int equipmentIndex) => Session.Cargo
            .Where(e => e.amount > 0 && CanReplaceIntegratedItem(equipmentIndex, e.item)).Select(e => e.item).Distinct().ToArray();


        public bool ReplaceIntegratedItem(int equipmentIndex, int item)
        {
            if (!CanReplaceIntegratedItem(equipmentIndex, item)) return false;
            var old = Session.Equipment[equipmentIndex];
            var cargo = Session.Cargo.Find(e => e.item == item && e.amount > 0 && !e.builtIn);
            if (cargo == null) return false;
            int amount = Stacked(db, item) ? cargo.amount : 1;
            cargo.amount -= amount;
            if (cargo.amount <= 0) Session.Cargo.Remove(cargo);
            // The factory item never enters cargo. Only a previously purchased replacement can be returned.
            var replacement = new ItemStack(item, amount) { integratedMount = old.integratedMount,
                integratedAmmo = old.builtIn ? (Stacked(db, old.item) ? Mathf.Max(0, old.amount) : 0) : old.integratedAmmo };
            Session.Equipment[equipmentIndex] = replacement;
            if (!old.builtIn && UnitsOf(db, old) > 0) AddToCargo(old.item, UnitsOf(db, old));
            Session.SeenItems.Add(item);
            SyncBuiltIn(db);
            Session.SelectedSecondary = -1;
            return true;
        }


        internal static void RestoreIntegratedItem(Database db, ItemStack replacement)
        {
            if (replacement.builtIn) return;
            var original = IntegratedItemDefault(db, Session.ShipIndex, replacement);
            if (original == null || Session.Equipment.Exists(e => e.integratedMount == replacement.integratedMount)) return;
            Session.Equipment.Add(new ItemStack(original.item, Stacked(db, original.item) ?
                Mathf.Max(0, replacement.integratedAmmo) : original.amount) { builtIn = true, integratedMount = replacement.integratedMount });
        }
        /// <summary>Can a cargo item be mounted? Swap: a one-per-ship item of the same category is mounted at 'swapWith'.</summary>
        public Result CanMount(int item, out int swapWith)
        {
            swapWith = -1;
            var it = db.Item(item);
            if (it == null || CargoOf(item) <= 0) return Result.NothingToSell;
            if (!Modding.ModContent.ItemAvailableFor(item, "equipment")) return Result.NotMountable;
            int type = it.TypeId;
            if (type > 3) return Result.NotMountable;
            if (!string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, item))) return Result.NotMountable;
            // Modified: one jump drive aboard: a mod jump drive (based on the Khador Drive) doesn't go on a ship with the Khador
            // Drive built in; a mounted Khador Drive and a mod one swap (category 18 is one per ship).
            if (GalaxyMap.IsKhadorDrive(item) && GalaxyMap.HasIntegratedDrive(Session.ShipIndex)) return Result.NotMountable;
            // A one-per-ship item the ship has built in (a shield, a scanner...): it takes the built-in one's place, no slot
            // (SyncBuiltIn sets the built-in one aside); one fitted there already is swapped as usual.
            // Remake: more of a mounted consumable device join its stack (like bought missiles of a mounted type).
            if (Shop.IsConsumableDevice(it) && Session.Equipment.Exists(e => e.item == item)) return Result.Ok;
            // Single-install equipment upgrades must replace the factory fitting, even if ordinary slots are free.
            if (Replaceable(it))
            {
                int integrated = Session.Equipment.FindIndex(e => IntegratedItemDefault(db, Session.ShipIndex, e) != null &&
                    CompatibleIntegratedItem(db.Item(e.item), it));
                if (integrated >= 0)
                {
                    if (!CanReplaceIntegratedItem(integrated, item)) return Result.NotMountable;
                    swapWith = integrated;
                    return Result.Swap;
                }
            }
            if (InBuiltInPlace(db, new ItemStack(item, 1)))
            {
                swapWith = Session.Equipment.FindIndex(e => !e.builtIn && Shop.KindOf(db.Item(e.item)) == Shop.KindOf(it));
                return swapWith >= 0 ? Result.Swap : Result.Ok;
            }
            bool duplicateSecondary = DuplicateSecondaryMountAllowed(db, item, Session.Equipment,
                Settings.MultipleSecondaryMounts);
            if (!Shop.CanInstallMultiple(Shop.KindOf(it)) && !duplicateSecondary)
            {
                // Remake: turrets (8) and plasma collectors (35) are one per turret slot, not one per ship, so a ship with
                // two turret slots (a custom ship) takes a second one; the swap only once every turret slot is taken.
                bool perSlot = type == 2 && SlotCount(2) > 1 && MountedOfType(2).Count < SlotCount(2);
                if (!perSlot)
                {
                    var positions = type == 1 ? SlotPositions(db, Session.Equipment) : null;
                    for (int i = 0; i < Session.Equipment.Count; i++)
                    {
                        var e = Session.Equipment[i];
                        if (IntegratedItemDefault(db, Session.ShipIndex, e) != null ||
                            (e.builtIn ? !RentalBuiltIn(db, e) : !IsSaleable(e.item)) || !Shop.Replaces(it, db.Item(e.item))) continue;
                        if (type == 1 && (positions[i] < 0 || positions[i] >= SlotCount(1) ||
                            !Modding.ShipClassRules.SecondarySlotFits(it, db.Ship(Session.ShipIndex), positions[i] + 1))) continue;
                        if (!PlaceTakes(i, item)) continue;
                        // A different device kind cannot take a reserved bay when ordinary slots are full.
                        if (type == 3 && HasEquipmentBay(db, Session.ShipIndex, e.item) && !HasEquipmentBay(db, Session.ShipIndex, item) &&
                            TakesSlot(db, e) && MountedOfType(type).Count >= SlotCount(type)) continue;
                        swapWith = i;
                        return Result.Swap;
                    }
                }
            }
            if (BayTakes(db, Session.ShipIndex, item, Session.Equipment)) return Result.Ok;   // the cloak bay (remake option)
            if (type == 1 ? FreeSecondarySlot(item) > 0 : MountedOfType(type).Count < SlotCount(type) && (type > 2 || FreePlaceFor(item) >= 0)) return Result.Ok;
            // Prefer ordinary fitting slots; offer a compatible dedicated swap when none are available.
            for (int i = 0; i < Session.Equipment.Count; i++)
                if (CanReplaceIntegratedItem(i, item)) { swapWith = i; return Result.Swap; }
            if (type == 1) return Result.NoFreeSlot;
            // A paid primary (or another compatible fitting type) may displace a rental
            // when all ordinary slots are occupied. The rental never enters the hold.
            swapWith = Session.Equipment.FindIndex(e => Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots && RentalBuiltIn(db, e) &&
                TypeOf(e.item) == type && PlaceTakes(Session.Equipment.IndexOf(e), item) &&
                (type != 3 || !HasEquipmentBay(db, Session.ShipIndex, e.item) || HasEquipmentBay(db, Session.ShipIndex, item)));
            return swapWith >= 0 ? Result.Swap : Result.NoFreeSlot;
        }
        /// <summary>Remake (a player's suggestion): after a blueprint run finished at its production station, whether to ask
        /// "Mount it now?": only when the product can go into a free slot (not a swap, not a commodity; a secondary of a
        /// mounted type already joined that stack in Blueprints.Produce, so none is left in the hold).</summary>
        public bool OffersMountAfterBuild(int item) => CanMount(item, out _) == Result.Ok;
        /// <summary>mountItem: secondaries move the whole stack (the amount is the ammo), everything else one unit.</summary>
        public bool Mount(int item)
        {
            if (CanMount(item, out _) != Result.Ok) return false;
            PinSlots(db, Session.Equipment);
            MountFromCargo(item, TypeOf(item) == 1 ? FreeSecondarySlot(item) : TypeOf(item) <= 2 ? FreePlaceFor(item) + 1 : 0);   // Ship::addEquipment: into the type's first empty slot
            SyncBuiltIn(db);   // in a built-in one's place: that one steps aside
            return true;
        }
        /// <summary>Text 287: demount the mounted one-per-ship item and mount the cargo one.</summary>
        public bool Swap(int equipmentIndex, int item)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count || CargoOf(item) <= 0) return false;
            if (!PlaceTakes(equipmentIndex, item)) return false;
            if (IntegratedItemDefault(db, Session.ShipIndex, Session.Equipment[equipmentIndex]) != null)
                return ReplaceIntegratedItem(equipmentIndex, item);
            bool rental = RentalBuiltIn(db, Session.Equipment[equipmentIndex]);
            if (Session.Equipment[equipmentIndex].builtIn && !rental) return false;
            if (CanMount(item, out int expected) != Result.Swap || expected != equipmentIndex ||
                (!rental && !IsSaleable(Session.Equipment[equipmentIndex].item))) return false;
            PinSlots(db, Session.Equipment);
            int slot = Session.Equipment[equipmentIndex].slot;
            if (TypeOf(item) == 1 && !Modding.ShipClassRules.SecondarySlotFits(db.Item(item), db.Ship(Session.ShipIndex), slot)) return false;
            if (rental) Session.Equipment.RemoveAt(equipmentIndex);
            else Demount(equipmentIndex);
            MountFromCargo(item, slot);
            SyncBuiltIn(db);
            return true;
        }
        


        void MountFromCargo(int item, int slot = 0)
        {
            var stack = Session.Cargo.Find(s => s.item == item);
            int amount = Stacked(db, item) ? stack.amount : 1;
            stack.amount -= amount;
            if (stack.amount <= 0) Session.Cargo.Remove(stack);
            var mounted = Shop.IsConsumableDevice(db.Item(item)) ? Session.Equipment.Find(e => e.item == item) : null;
            if (mounted != null) { mounted.amount += amount; return; }   // remake: a consumable device's uses join the mounted stack
            Session.Equipment.Add(new ItemStack(item, amount) { slot = slot });
            PinSlots(db, Session.Equipment);   // the new stack's slot: the first free one
            Session.SeenItems.Add(item);
        }
        /// <summary>demountItem 0x178674: to cargo, secondaries with their ammo.</summary>
        public void Demount(int equipmentIndex)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count) return;
            var e = Session.Equipment[equipmentIndex];
            if (e.builtIn) return;   // built into the ship (SyncBuiltIn)
            PinSlots(db, Session.Equipment);   // Ship::removeEquipment: its slot stays empty, the others stay where they are
            Session.Equipment.RemoveAt(equipmentIndex);
            // HangarWindow::demountItem: a secondary goes with its ammo, nothing when it is empty (#132: Max(1, ...) handed
            // out a free missile); other items as 1 unit.
            int amount = UnitsOf(db, e);
            if (amount > 0) AddToCargo(e.item, amount);
            RestoreIntegratedItem(db, e);
            SyncBuiltIn(db);   // a fitted item in a built-in one's place gone: the built-in one is back
        }


        /// <summary>autoEquipSecondaryWeapons: bought missiles of a mounted type join the mounted stack. Returns the items moved.</summary>
        public const bool NativeSecondaryDistribution = true;


        /// <summary>Eligible numbered secondary slots, occupied by this item or empty; never replace a different weapon.
        /// A mod can reserve slots via ShipClassRules.SecondarySlotFits.</summary>
        public int[] SecondaryDistributionSlots(int item)
        {
            if (!Modding.ModContent.MultipleSecondaryMountsEnabled || TypeOf(item) != 1 ||
                !Modding.ModContent.ItemAvailableFor(item, "equipment") ||
                !string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, item))) return Array.Empty<int>();
            return DistributionSlots(db, item);
        }


        static int[] DistributionSlots(Database db, int item)
        {
            var ship = db.Ship(Session.ShipIndex);
            int capacity = Modding.KitRules.Slots(ship)?.secondary ?? 0;
            var positions = SlotPositions(db, Session.Equipment);
            var occupied = new Dictionary<int, ItemStack>();
            for (int i = 0; i < positions.Length; i++)
                if (positions[i] >= 0 && db.Item(Session.Equipment[i].item)?.TypeId == 1)
                    occupied[positions[i] + 1] = Session.Equipment[i];
            var result = new List<int>();
            for (int slot = 1; slot <= capacity; slot++)
                if (Modding.ShipClassRules.SecondarySlotFits(db.Item(item), ship, slot) &&
                    SlotAccepts(db, Session.ShipIndex, Session.Equipment, 1, slot - 1, item) &&
                    (!occupied.TryGetValue(slot, out var stack) || stack.item == item)) result.Add(slot);
            return result.ToArray();
        }


        internal static ItemStack SecondaryReplenishmentTarget(Database db, int item)
        {
            var data = db.Item(item);
            if (data?.TypeId != 1 || !Modding.ModContent.ItemAvailableFor(item, "equipment") ||
                !string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, item))) return null;
            var ship = db.Ship(Session.ShipIndex);
            var positions = SlotPositions(db, Session.Equipment);
            int capacity = Modding.KitRules.Slots(ship)?.secondary ?? 0;
            ItemStack target = null;
            for (int i = 0; i < Session.Equipment.Count; i++)
            {
                var e = Session.Equipment[i];
                if (e.item != item) continue;
                if (!e.builtIn && IntegratedItemDefault(db, Session.ShipIndex, e) == null && (positions[i] < 0 || positions[i] >= capacity ||
                    !Modding.ShipClassRules.SecondarySlotFits(data, ship, positions[i] + 1))) continue;
                target ??= e;
            }
            // Integrated weapons are not user-selectable fitting slots.
            if (Modding.ModContent.MultipleSecondaryMountsEnabled &&
                DistributionSlots(db, item).Length >= 2) return null;
            return target;
        }


        /// <summary>Evenly allocate cargo and the rounds in only the selected slots. Revalidate on apply; no stock, money
        /// or other weapon changes. The first slots receive the indivisible remainder.</summary>
        public bool TryPreviewSecondaryDistribution(int item, IEnumerable<int> slots,
            out Dictionary<int, int> allocation, out long cargo, out long mounted)
        {
            allocation = new Dictionary<int, int>();
            cargo = Session.Cargo.Where(s => s.item == item && s.amount > 0).Sum(s => (long)s.amount);
            mounted = 0;
            if (slots == null) return false;
            var chosen = slots.Distinct().OrderBy(x => x).ToArray();
            var eligible = SecondaryDistributionSlots(item);
            if (chosen.Length == 0 || chosen.Any(x => !eligible.Contains(x))) return false;
            var places = SlotsOfType(1);
            foreach (int slot in chosen)
                if (places[slot - 1] >= 0) mounted += Math.Max(0, Session.Equipment[places[slot - 1]].amount);
            long total = cargo + mounted;
            if (total < chosen.Length || total > int.MaxValue) return false;
            int each = (int)(total / chosen.Length), extra = (int)(total % chosen.Length);
            for (int i = 0; i < chosen.Length; i++) allocation.Add(chosen[i], each + (i < extra ? 1 : 0));
            return true;
        }


        public bool DistributeSecondaries(int item, IEnumerable<int> slots)
        {
            if (!TryPreviewSecondaryDistribution(item, slots, out var allocation, out long cargo, out _)) return false;
            var places = SlotsOfType(1);
            PinSlots(db, Session.Equipment);
            if (cargo > 0) Shop.RemoveFromCargo(item, (int)cargo);
            foreach (var pair in allocation.OrderBy(x => x.Key))
            {
                int existing = places[pair.Key - 1];
                if (existing >= 0) Session.Equipment[existing].amount = pair.Value;
                else Session.Equipment.Add(new ItemStack(item, pair.Value) { slot = pair.Key });
            }
            Session.SeenItems.Add(item);
            Session.SelectedSecondary = -1;
            return true;
        }
        /// <summary>autoEquipSecondaryWeapons: bought missiles of a mounted type join the mounted stack. Returns the items moved.</summary>
        public List<int> AutoEquipSecondaries()
        {
            var moved = new List<int>();
            foreach (var stack in Session.Cargo.ToList())
            {
                if (!Stacked(db, stack.item)) continue;   // (remake: a mounted consumable device's bought uses too)
                var mounted = db.Item(stack.item)?.TypeId == 1
                    ? SecondaryReplenishmentTarget(db, stack.item)
                    : Session.Equipment.Find(e => e.item == stack.item);
                if (mounted == null || stack.amount <= 0 || mounted.amount > int.MaxValue - stack.amount) continue;
                mounted.amount += stack.amount;
                Session.Cargo.Remove(stack);
                moved.Add(stack.item);
            }
            return moved;
        }
    }
}
