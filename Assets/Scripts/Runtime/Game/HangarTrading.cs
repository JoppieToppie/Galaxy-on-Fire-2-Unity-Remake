// HangarTrading.cs
// Hangar: trading, blueprint ingredients and mounting (part of the partial Hangar; its fields are in Hangar.cs).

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
            if (!batching) { GameHooks.StockItemChanged?.Invoke(Station, item, delta, price); return; }
            if (batchItem >= 0 && batchItem != item) { EndBatch(); batching = true; }   // (never in a shop's batch: one item)
            batchItem = item;
            batchDelta += delta;
            batchPrice = price;
        }
        /// <summary>Buy one unit (Item::transaction(true)). 'need' = missing credits on NoCredits.</summary>
        public Result Buy(int item, out int need)
        {
            need = 0;
            var row = Stock.items.Find(s => s.item == item && s.amount > 0);
            if (row == null) return Result.NoStock;
            if (Settings.MountedAmmoCargo && Shop.FreeCargo(db) <= 0) return Result.HoldFull;
            if (Crew.CargoPartner != null && Crew.HoldFree(db, Crew.CargoPartner) <= 0) return Result.HoldFull;   // remake: another crew hold's room
            bool free = !Storage && Stock.FreeOf(item) > 0;   // step 67's gifted mines (StationStock.freeUnits)
            int price = Storage || Cheats.FreeShopping || free ? 0 : PriceOf(item);
            if (GameHooks.FactionBuyPrice != null && !free) price = GameHooks.FactionBuyPrice(Station, price);   // multiplayer: a faction station's cut / tax
            if (Session.Credits < price) { need = (int)(price - Session.Credits); return Result.NoCredits; }
            row.amount--;
            if (row.amount <= 0) Stock.items.Remove(row);
            if (free) Stock.TakeFree(item);
            if (!Storage) Shared(item, -1, price);   // multiplayer: the shared stock
            AddToCargo(item, 1);
            if (price > 0) ChangeCredits(-price);
            if (!Storage) Career.Bought(item, price);   // remake multiplayer career: what it cost, for the profit of its sale
            Session.SeenItems.Add(item);
            if (Session.IsBooze(item)) Session.BoozeTypes.Add(item);   // HangarWindow::transaction: Status+0xac
            return Result.Ok;
        }
        /// <summary>Sell one unit (Item::transaction(false)): same price as buying, the unit joins the station's stock.</summary>
        public Result Sell(int item)
        {
            var stack = Session.Cargo.Find(s => s.item == item && s.amount > 0);
            if (stack == null) return Result.NothingToSell;
            if (!IsSaleable(item)) return Result.NotSaleable;
            if (TransferTo != null && Crew.HoldFree(db, TransferTo) <= 0) return Result.HoldFull;   // remake: a crew hold's room
            stack.amount--;
            if (stack.amount <= 0) Session.Cargo.Remove(stack);
            var row = Stock.items.Find(s => s.item == item);
            if (row != null) row.amount++;
            else
            {
                int at = Stock.items.FindIndex(s => s.item > item);
                Stock.items.Insert(at < 0 ? Stock.items.Count : at, new ItemStack(item, 1));   // the stock stays in index order
            }
            if (!Storage) Shared(item, 1, 0);   // multiplayer: the shared stock
            if (!Storage)
            {
                int got = GameHooks.FactionSellPrice != null ? GameHooks.FactionSellPrice(Station, PriceOf(item)) : PriceOf(item);   // multiplayer: no more than a member pays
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
        /// <summary>Can a cargo item be mounted? Swap: a one-per-ship item of the same category is mounted at 'swapWith'.</summary>
        public Result CanMount(int item, out int swapWith)
        {
            swapWith = -1;
            var it = db.Item(item);
            if (it == null || CargoOf(item) <= 0) return Result.NothingToSell;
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
                swapWith = perSlot ? -1 : Session.Equipment.FindIndex(e => !e.builtIn && Shop.Replaces(it, db.Item(e.item)));
                if (swapWith >= 0) return PlaceTakes(swapWith, item) ? Result.Swap : Result.NotMountable;
            }
            if (BayTakes(db, Session.ShipIndex, item, Session.Equipment)) return Result.Ok;   // the cloak bay (remake option)
            if (MountedOfType(type).Count >= SlotCount(type)) return Result.NoFreeSlot;
            return type > 2 || FreePlaceFor(item) >= 0 ? Result.Ok : Result.NotMountable;   // a hardpoint's item list (remake mods)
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
            int place = TypeOf(item) <= 2 ? FreePlaceFor(item) : -1, before = Session.Equipment.Count;
            MountFromCargo(item);   // Ship::addEquipment: into the type's first empty slot
            if (place >= 0 && Session.Equipment.Count > before) Session.Equipment[before].slot = place + 1;   // one that takes it
            SyncBuiltIn(db);   // in a built-in one's place: that one steps aside
            return true;
        }
        /// <summary>Text 287: demount the mounted one-per-ship item and mount the cargo one.</summary>
        public bool Swap(int equipmentIndex, int item)
        {
            if (equipmentIndex < 0 || equipmentIndex >= Session.Equipment.Count || CargoOf(item) <= 0 || Session.Equipment[equipmentIndex].builtIn) return false;
            if (!string.IsNullOrEmpty(ClassRefusal(db, Session.ShipIndex, item)) || !PlaceTakes(equipmentIndex, item)) return false;
            PinSlots(db, Session.Equipment);
            int slot = Session.Equipment[equipmentIndex].slot;
            Demount(equipmentIndex);
            MountFromCargo(item);
            Session.Equipment[Session.Equipment.Count - 1].slot = slot;   // the new one in the old one's slot
            SyncBuiltIn(db);
            return true;
        }
        void MountFromCargo(int item)
        {
            var stack = Session.Cargo.Find(s => s.item == item);
            int amount = Stacked(db, item) ? stack.amount : 1;
            stack.amount -= amount;
            if (stack.amount <= 0) Session.Cargo.Remove(stack);
            var mounted = Shop.IsConsumableDevice(db.Item(item)) ? Session.Equipment.Find(e => e.item == item) : null;
            if (mounted != null) { mounted.amount += amount; return; }   // remake: a consumable device's uses join the mounted stack
            Session.Equipment.Add(new ItemStack(item, amount));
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
            SyncBuiltIn(db);   // a fitted item in a built-in one's place gone: the built-in one is back
        }
        /// <summary>autoEquipSecondaryWeapons: bought missiles of a mounted type join the mounted stack. Returns the items moved.</summary>
        public List<int> AutoEquipSecondaries()
        {
            var moved = new List<int>();
            foreach (var stack in Session.Cargo.ToList())
            {
                if (!Stacked(db, stack.item)) continue;   // (remake: a mounted consumable device's bought uses too)
                var mounted = Session.Equipment.Find(e => e.item == stack.item);
                if (mounted == null) continue;
                mounted.amount += stack.amount;
                Session.Cargo.Remove(stack);
                moved.Add(stack.item);
            }
            return moved;
        }
    }
}
