// Hangar.cs
// One opening of the station's Hangar window (HangarWindow 0x171630) as plain C#: prices for this station, buying and
// selling one unit at a time, mounting / demounting, and buying ships. Works on Session (credits, cargo, mounted
// equipment, ship) and the station's StationStock. Rules: Reference/research/shop.md sections 3, 5, 6.
//   Item::transaction 0xf4074        buy needs stock and credits (no cargo check); sell pays the same price; anything
//                                    sold joins the station's stock
//   HangarWindow::mountItem 0x178824 first free slot of the item's type; secondaries move the whole stack (ammo)
//   HangarWindow::selectItem         one-per-ship categories swap instead (text 287)
//   autoEquipSecondaryWeapons 0x1761c4  bought missiles of a mounted type join the mounted stack
//   HangarWindow::selectItem / OnTouchEnd (ships): trade-in at full price, equipment moves to the new ship's slots,
//                                    the rest to cargo; the dealer then sells your old ship
// Kaamo Club (Reference/research/kaamo_club.md 6): at the owned club (storage mode, HangarWindow+0x11d) transfers are
// free (Item::transaction(.., free = true)); stored hulls can be used (332 / 333: cargo and equipment move over, the old
// hull takes the row) or sold (330 / 334, the ship's price, mods add nothing). Buying a ship elsewhere while owning the
// club can keep the old hull (327 -> 331 Keep: 328 when that type is already stored, else the full price).

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public partial class Hangar
    {
        public enum Result { Ok, NoStock, NoCredits, NothingToSell, NoFreeSlot, Swap, NotMountable, SameShip, NotSaleable, Passengers, AlreadyStored, HoldFull }

        /// <summary>Optional mod rule: why this item cannot be mounted on this ship (null = allowed). Called by every
        /// mounting path and when a ship's built-in equipment is synchronised, so a mod can enforce ship-class rules.</summary>
        public static System.Func<int, int, string> MountRefusal = (ship, item) => null;

        /// <summary>Class compatibility is enforced locally from mod data; the optional refusal hook remains an extension
        /// point for other mod rules.</summary>
        static string ClassRefusal(Database db, int ship, int item)
        {
            if (!Modding.ShipClassRules.Fits(db?.Item(item), db?.Ship(ship)))
                return "This ship's class cannot mount this item.";
            return MountRefusal?.Invoke(ship, item);
        }

        readonly Database db;
        readonly Dictionary<int, int> prices = new Dictionary<int, int>();
        public readonly int Station, SystemIndex;
        public readonly StationStock Stock;

        public Hangar(Database db, StationStock stock)
        {
            this.db = db;
            Stock = stock;
            Station = stock.station;
            SystemIndex = Shop.SystemOf(db, Station);
            // HangarWindow::initialize -> Status::calcCargoPrices: each list priced (the station's price wins in the merged
            // list, Item::mixItems); remake: an item's price no longer depends on the list (Shop.PriceList).
            AddPrices(Session.Equipment.Select(e => e.item).ToList());
            AddPrices(Session.Cargo.Select(e => e.item).ToList());
            AddPrices(stock.items.Select(e => e.item).ToList());
            PinPrices();
            RecordKnownPrices();
            RecordStockSeen();
        }

        /// <summary>Remake (Session.StockSeen): every item this shop has in stock was last seen here (not the Kaamo storage);
        /// only a station the player has visited (the user: a lounge trade's or the debug tools' shop elsewhere doesn't count).</summary>
        void RecordStockSeen()
        {
            if (Storage || Station < 0 || !Session.VisitedStations.Contains(Station)) return;
            foreach (var s in Stock.items) if (s.amount > 0) Session.StockSeen[Session.ItemRef(s.item)] = Station;
            if (Stock.ships != null) foreach (int ship in Stock.ships) if (ship >= 0) Session.StockSeen["ship:" + Session.ShipRef(ship)] = Station;
        }

        // Remake: an item's price is fixed for the docking. Each list's prices come from a fresh Random(station), so an
        // item's price depends on its place in the lists, and a trade moving it between the stock and the hold could
        // shift it by up to +-2 %: in multiplayer the window is priced again after every trade (the host's shared stock),
        // and buying at 724 and selling at 746 at once made money with every click. The first price an item gets at
        // this docking is kept (NewDocking clears them; another station starts afresh).
        static readonly Dictionary<int, int> pinned = new Dictionary<int, int>();
        static int pinnedStation = -1;
        static Economy pinnedEconomy;

        /// <summary>A new docking (StationLevel): its prices are worked out afresh.</summary>
        public static void NewDocking()
        {
            pinned.Clear();
            pinnedStation = -1;
        }

        void PinPrices()
        {
            if (pinnedStation != Station || pinnedEconomy != db.Economy)
            {
                pinned.Clear();
                pinnedStation = Station;
                pinnedEconomy = db.Economy;
            }
            foreach (var item in prices.Keys.ToList())
            {
                if (pinned.TryGetValue(item, out int p)) prices[item] = p;
                else pinned[item] = prices[item];
            }
        }

        void AddPrices(List<int> items)
        {
            var p = Shop.PriceList(db, Station, items);
            for (int i = 0; i < items.Count; i++) prices[items[i]] = p[i];
        }

        /// <summary>Status+0x3c..0x48: the lowest and highest price seen per item (shown in the item details); not in the
        /// black market (HangarWindow::initialize: Loma's maximum prices aren't recorded).</summary>
        void RecordKnownPrices()
        {
            if (SystemIndex == 25) return;
            foreach (var kv in prices)
            {
                if (!Session.LowestKnownPrice.TryGetValue(kv.Key, out var lo) || kv.Value < lo.price)
                    Session.LowestKnownPrice[kv.Key] = (kv.Value, SystemIndex);
                if (!Session.HighestKnownPrice.TryGetValue(kv.Key, out var hi) || kv.Value > hi.price)
                    Session.HighestKnownPrice[kv.Key] = (kv.Value, SystemIndex);
            }
        }

        // ---- queries -----------------------------------------------------------------------------------------

        public ShipData Ship => db.Ship(Session.ShipIndex);
        /// <summary>HangarWindow+0x11d: the owned Kaamo Club's storage (free transfers, no prices).</summary>
        public bool Storage => TransferTo != null || KaamoClub.StorageAt(Station);
        /// <summary>Remake (Data.Crew): the crew pilot whose hold the Stock is (HangarWindow's crew hold mode): a storage, its
        /// STORE limited by their hold's room (Result.HoldFull).</summary>
        public CrewMember TransferTo;
        public int PriceOf(int item)
        {
            if (!Storage && GameHooks.AdvancedBuyQuote?.Invoke(Station, item) is int quote) return quote;
            return ItemMarketPrice(item, true);
        }


        int ItemMarketPrice(int item, bool buy)
        {
            if (!prices.ContainsKey(item)) { AddPrices(new List<int> { item }); PinPrices(); }
            int basis = prices.TryGetValue(item, out int p) ? p : 0;
            int storyPrice = Story.AdjustPrice(Station, item, basis);
            return !Storage && storyPrice == basis
                ? GameHooks.NpcMarketPrice?.Invoke(Station, item, basis, buy) ?? basis : storyPrice;
        }
        /// <summary>What buying one unit costs: 0 while the station has free units of it (StationStock.freeUnits), else
        /// PriceOf. Selling stays at PriceOf.</summary>
        public int BuyPriceOf(int item)
        {
            if (!Storage && Stock.FreeOf(item) > 0) return 0;
            if (!Storage && GameHooks.AdvancedBuyQuote?.Invoke(Station, item) is int quote) return quote;
            int price = ItemMarketPrice(item, true);
            return !Storage ? GameHooks.FactionBuyPrice?.Invoke(Station, price) ?? price : price;
        }


        public int SellPriceOf(int item)
        {
            if (!Storage && GameHooks.AdvancedSellQuote?.Invoke(Station, item) is int quote) return quote;
            int price = ItemMarketPrice(item, false);
            return !Storage ? GameHooks.FactionSellPrice?.Invoke(Station, price) ?? price : price;
        }

        /// <summary>Item::isSaleable: story items (Gunant's Drill, the Alien Remains...) can't be sold or demounted (323).</summary>
        public static bool IsSaleable(int item) => !Session.Unsaleable.Contains(item);
        /// <summary>Held BUY counts the whole stock if the hold is already full at the press.</summary>
        public int HeldBuyUnits(int item)
        {
            int room = MaxLoad - Load;
            return room > 0 ? System.Math.Min(StockOf(item), room) : StockOf(item);
        }

        public int StockOf(int item) => Stock.items.Where(s => s.item == item).Sum(s => s.amount);
        public int CargoOf(int item) => Session.Cargo.Where(s => s.item == item).Sum(s => s.amount);
        public bool IsMounted(int item) => Session.Equipment.Any(e => e.item == item);
        /// <summary>Units of 'item' mounted: a secondary's stack is its remaining ammo.</summary>
        public int MountedOf(int item) => Session.Equipment.Where(e => e.item == item).Sum(e => Mathf.Max(1, e.amount));

        /// <summary>Ship::getCurrentLoad: every unit in cargo weighs 1 t; mounted items weigh nothing.</summary>
        public int Load => Shop.CargoLoad();

        /// <summary>Ship::getMaxLoad: base cargo + (int)(base * sum of mounted compression (attr 22) % / 100). No ship mods yet.</summary>
        public int MaxLoad => Shop.MaxLoad(db);

        public bool Overloaded => Load > MaxLoad;

        /// <summary>Item::mixItems: everything in cargo or in stock, by item index. Remake: an item number the item table
        /// doesn't have is left out (logged once): the window reads every row's item, and one unknown number in the hold
        /// or the stock threw on every trade (crash reports from a Windows build, 2026-10-12, source not found yet).
        /// CLAUDE.md "Shop order": the optional category order also keeps beam/auto families together.
        /// This orders only the returned view; the cargo and stock lists keep their own order.</summary>
        public List<int> ShopItems()
        {
            var items = Session.Cargo.Where(s => s.amount > 0).Select(s => s.item)
                .Concat(Stock.items.Where(s => s.amount > 0).Select(s => s.item)).Distinct().Where(Known);
            return Ordered(db, items);
        }

        /// <summary>The station lists' order within a type (the Shop and Ship tabs; the pause menu's cargo hold uses it too, a
        /// Discord request: the hold in flight was in the order things were picked up).</summary>
        public static List<int> Ordered(Database db, IEnumerable<int> items) =>
            (Settings.ShopByCategory
                ? items.OrderBy(i => db.Item(i).categoryId).ThenBy(i => DisplaySubtype(db.Item(i)))
                    .ThenBy(i => db.Item(i).techLevel).ThenBy(i => i)
                : items.OrderBy(i => i)).ToList();

        /// <summary>Display-only subgroups: ordinary lasers before M6 beams, manual turrets before automatic ones.</summary>
        public static int DisplaySubtype(ItemData item) => item.categoryId switch
        {
            0 => ItemData.IsBeamLook(item.Look) ? 1 : 0,
            8 => item.Attr(16) == 1 ? 1 : 0,
            _ => 0,
        };

        static readonly HashSet<int> reportedUnknown = new HashSet<int>();

        /// <summary>The item is in the item table; else false, with a warning the first time (where it sits).</summary>
        bool Known(int item)
        {
            if (db.Item(item) != null) return true;
            if (reportedUnknown.Add(item))
                Debug.LogWarning($"Hangar: item {item} (hold {CargoOf(item)} t, station {Station} stock {StockOf(item)} t) " +
                                 $"isn't in the item table of {db.Items.Count}: left out of the shop");
            return false;
        }

        public int SlotCount(int type)
        {
            var s = Modding.KitRules.Slots(Ship);   // a kit ship's build decides some (ModShipKits)
            if (s == null) return 0;
            // mod 2: +1 equipment slot per level; the cloak bay (remake option) holds a mounted cloak besides the slots
            return type switch { 0 => s.primary, 1 => s.secondary, 2 => s.turret, 3 => s.equipment + Session.ModLevel(2) + BaySlot(db, Session.ShipIndex, Session.Equipment), _ => 0 };
        }

        /// <summary>Remake option (Settings.CloakBay): the Specter (44) and the Scimitar (49) have the U'tool built in
        /// (Ship::hasCloakIntegrated, PlayerCloak), as has a mod ship with "integrated": "cloak"; a cloak mounted on them goes
        /// into that bay, replacing it, instead of taking one of the equipment slots (the original: a slot like any
        /// equipment).</summary>
        public static bool HasCloakBay(int ship) => Database.Shared.IntegratedCloak(ship) >= 0 && Settings.CloakBay;

        static bool IsCloak(Database db, int item) => db.Item(item)?.categoryId == 21;

        /// <summary>One dedicated place per equipment kind; an unoccupied bay never increases general capacity.</summary>
        public static bool HasEquipmentBay(Database db, int ship, int item)
        {
            var data = db?.Item(item);
            if (data?.TypeId != 3) return false;
            if (data.categoryId == 21 && db.IntegratedCloak(ship) >= 0 && Settings.CloakBay) return true;
            int kind = Shop.KindOf(data);
            return db.EquipmentBays.TryGetValue(ship, out var kinds) && kinds.Contains(kind) &&
                (kind != 18 || GalaxyMap.IsKhadorDrive(item));
        }

        // Count only occupied, slot-consuming bays. Factory integrations are already exempt.
        public static int BaySlot(Database db, int ship, List<ItemStack> equipment)
        {
            if (equipment == null || db == null || equipment.Count == 0) return 0;
            if (!db.EquipmentBays.ContainsKey(ship) && !(Settings.CloakBay && db.IntegratedCloak(ship) >= 0)) return 0;
            var factory = db.BuiltInItems(ship);
            var occupied = new HashSet<int>();
            foreach (var e in equipment)
                if (e != null && HasEquipmentBay(db, ship, e.item) &&
                    (!e.builtIn || Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots) &&
                    IntegratedItemDefault(db, ship, e) == null &&
                    !factory.Exists(b => b.item == e.item || (Replaceable(db.Item(e.item)) && Shop.KindOf(db.Item(b.item)) == Shop.KindOf(db.Item(e.item)))))
                    occupied.Add(Shop.KindOf(db.Item(e.item)));
            return occupied.Count;
        }

        public static bool BayTakes(Database db, int ship, int item, List<ItemStack> equipment) =>
            HasEquipmentBay(db, ship, item) &&
            (equipment == null || !equipment.Exists(e => e != null && Shop.KindOf(db.Item(e.item)) == Shop.KindOf(db.Item(item))));

        public int TypeOf(int item) => db.Item(item)?.TypeId ?? 4;

        /// <summary>The units a mounted stack is worth in the hold or a store: a secondary its rounds (none when it is empty:
        /// HangarWindow::demountItem), anything else one. Every place that moves mounted items off the ship goes through it
        /// (a player's video: an AMR Extinctor fired empty, demounted into the hold as 1 t and mounted again, over and over;
        /// #132 fixed the demount, the club's storage, a hull swap and the story's ship moves still made 1 of 0).</summary>
        public static int UnitsOf(Database db, ItemStack e) =>
            e == null ? 0 : Stacked(db, e.item) ? Mathf.Max(0, e.amount) : Mathf.Max(1, e.amount);

        /// <summary>A mounted stack whose amount counts (a secondary's ammo, a consumable device's uses; remake 2026-11-02).</summary>
        public static bool Stacked(Database db, int item)
        {
            var it = db?.Item(item);
            return it != null && (it.TypeId == 1 || Shop.IsConsumableDevice(it));
        }

        /// <summary>Remake: the flown ship's equipment fitted to its slots on docking (StationLevel). A mod lowering a ship's
        /// slots, or a debug hull swap (PlayerHull), could leave more mounted than it has slots, and in flight each mounted
        /// weapon gets a gun (WeaponSystem reuses the mounts): what is past a type's slots goes to the hold, in slot order,
        /// like a bought ship's (SwitchTo); the story's unsaleable items keep their place. Returns how many moved.</summary>
        public static int FitToSlots(Database db)
        {
            var s = Modding.KitRules.Slots(db.Ship(Session.ShipIndex));   // a kit ship's build decides some (ModShipKits)
            if (s == null) return 0;
            int Slots(int type) => type switch { 0 => s.primary, 1 => s.secondary, 2 => s.turret, 3 => s.equipment + Session.ModLevel(2) + BaySlot(db, Session.ShipIndex, Session.Equipment), _ => int.MaxValue };
            int TypeOfItem(int item) => db.Item(item)?.TypeId ?? 4;
            PinSlots(db, Session.Equipment);
            int forbiddenMoved = ReturnForbiddenFitted(db);
            int reservedMoved = FitReservedSecondarySlots(db, s.secondary);
            var used = new int[5];
            foreach (var e in Session.Equipment) if (TakesSlot(db, e) && (e.builtIn || !IsSaleable(e.item))) used[Mathf.Clamp(TypeOfItem(e.item), 0, 4)]++;
            // In slot order, so what goes is what sits in the last slots (an item past them first takes an empty one below).
            var bySlot = Enumerable.Range(0, Session.Equipment.Count).OrderByDescending(i => HasEquipmentBay(db, Session.ShipIndex, Session.Equipment[i].item)).ThenBy(i => Session.Equipment[i].slot).ToList();
            var drop = new HashSet<ItemStack>();
            int moved = 0;
            foreach (int i in bySlot)
            {
                var e = Session.Equipment[i];
                int type = Mathf.Clamp(TypeOfItem(e.item), 0, 4);
                if (!TakesSlot(db, e) || e.builtIn || !IsSaleable(e.item)) continue;   // no slot (SyncBuiltIn), or the story's: it stays
                if (used[type] < Slots(type)) used[type]++;
                else { drop.Add(e); int n = UnitsOf(db, e); if (n > 0) Shop.AddToCargo(e.item, n); moved++; }
            }
            // Modified: one jump drive aboard: a mod jump drive (GalaxyMap.IsKhadorDrive) mounted on a ship with the Khador
            // Drive built in (a hull bought or swapped with one fitted) goes to the hold (CanMount refuses it there).
            if (GalaxyMap.HasIntegratedDrive(Session.ShipIndex))
                foreach (var e in Session.Equipment)
                    if (!drop.Contains(e) && !e.builtIn && e.item != GalaxyMap.KhadorDriveItem && GalaxyMap.IsKhadorDrive(e.item) && IsSaleable(e.item))
                    { drop.Add(e); Shop.AddToCargo(e.item, Mathf.Max(1, e.amount)); moved++; }
            if (moved > 0) Session.Equipment = Session.Equipment.Where(e => !drop.Contains(e)).ToList();
            // An item in a slot past the ship's (a hull with fewer slots) to the first empty one it has.
            for (int type = 0; type <= 3; type++)
            {
                var stacks = Session.Equipment.Where(e => HasSlot(db, e) && TypeOfItem(e.item) == type).ToList();
                foreach (var e in stacks.Where(x => x.slot > Slots(type)).OrderBy(x => x.slot).ToList())
                {
                    int free = 1;
                    while (free <= Slots(type) && stacks.Exists(x => x.slot == free)) free++;
                    if (free <= Slots(type)) e.slot = free;
                }
            }
            moved += FitToMounts(db);
            if (moved + reservedMoved + forbiddenMoved > 0) Session.SelectedSecondary = -1;
            return moved + reservedMoved + forbiddenMoved;
        }

        /// <summary>Indices into Session.Equipment of the items mounted in slots of this type, in slot order.</summary>
        public List<int> MountedOfType(int type)
        {
            var list = new List<int>();
            var at = SlotPositions(db, Session.Equipment);
            for (int i = 0; i < Session.Equipment.Count; i++)
                if (at[i] >= 0 && TypeOf(Session.Equipment[i].item) == type) list.Add(i);
            list.Sort((a, b) => at[a].CompareTo(at[b]));
            return list;
        }

        /// <summary>The slots of this type, each the index into Session.Equipment of the item in it or -1 when it is empty
        /// (the Ship tab's rows): SlotCount long, longer while more is mounted than the ship has slots (FitToSlots).</summary>
        public int[] SlotsOfType(int type)
        {
            var at = SlotPositions(db, Session.Equipment);
            int length = SlotCount(type);
            for (int i = 0; i < at.Length; i++) if (at[i] >= 0 && TypeOf(Session.Equipment[i].item) == type) length = Mathf.Max(length, at[i] + 1);
            var slots = new int[length];
            for (int n = 0; n < length; n++) slots[n] = -1;
            for (int i = 0; i < at.Length; i++) if (at[i] >= 0 && TypeOf(Session.Equipment[i].item) == type) slots[at[i]] = i;
            return slots;
        }

        // ---- trading -------------------------------------------------------------------------------------------

        // A batch (BeginBatch / EndBatch: a shop's Buy all / Sell all): its units reach the multiplayer host as one message.
        bool batching;
        int batchItem = -1, batchDelta, batchPrice;

    }
}
