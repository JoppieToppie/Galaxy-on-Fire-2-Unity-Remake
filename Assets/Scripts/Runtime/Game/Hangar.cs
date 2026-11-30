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

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class Hangar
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

        /// <summary>A new docking (StationLevel): its prices are worked out afresh.</summary>
        public static void NewDocking()
        {
            pinned.Clear();
            pinnedStation = -1;
        }

        void PinPrices()
        {
            if (pinnedStation != Station) { pinned.Clear(); pinnedStation = Station; }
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
            return (Settings.ShopByCategory
                ? items.OrderBy(i => db.Item(i).categoryId).ThenBy(i => DisplaySubtype(db.Item(i)))
                    .ThenBy(i => db.Item(i).techLevel).ThenBy(i => i)
                : items.OrderBy(i => i)).ToList();
        }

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

        /// <summary>The bay's extra equipment place: 1 while a cloak is mounted on a ship with a cloak bay.</summary>
        public static int BaySlot(Database db, int ship, List<ItemStack> equipment) =>
            HasCloakBay(ship) && equipment != null && equipment.Exists(e => IsCloak(db, e.item)) ? 1 : 0;

        /// <summary>'item' goes into the empty cloak bay of 'ship' (a cloak, the bay free).</summary>
        public static bool BayTakes(Database db, int ship, int item, List<ItemStack> equipment) =>
            HasCloakBay(ship) && IsCloak(db, item) && BaySlot(db, ship, equipment) == 0;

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
            var bySlot = Enumerable.Range(0, Session.Equipment.Count).OrderBy(i => Session.Equipment[i].slot).ToList();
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

        /// <summary>Legacy one-per-ship equipment automatically occupies a matching factory or rental place; factory
        /// equipment is migrated to a dedicated mount identity by SyncBuiltIn.</summary>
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
        static bool RentalBuiltIn(Database db, ItemStack e) =>
            e != null && e.builtIn && Session.DeathLoaner && db != null &&
            !db.BuiltInItems(Session.ShipIndex).Exists(b => b.item == e.item);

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
                if (allowed && !integratedPlace)
                {
                    int limit = capacity[type];
                    if (type == 3 && HasCloakBay(ship) && IsCloak(db, entry.item)) limit++;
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
                if ((Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots || fill) && free[type] <= 0) continue;
                int slot = 0;
                if (type == 1)
                {
                    for (int n = 1; n <= slots.secondary; n++)
                        if (!secondaryUsed.Contains(n) && Modding.ShipClassRules.SecondarySlotFits(item, hull, n))
                        { slot = n; break; }
                    if (slot == 0) continue;
                    secondaryUsed.Add(slot);
                }
                free[type]--;
                result.Add(new ItemStack(id, 1) { builtIn = true, slot = slot });
            }
            return result;
        }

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
                    if (Session.Equipment.Count(e => TakesSlot(db, e) && TypeOfItem(db, e.item) == type) >= limit) continue;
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
                    while (Session.Equipment.Count(e => TakesSlot(db, e) && TypeOfItem(db, e.item) == type) > limit)
                    {
                        int rentalIndex = Session.Equipment.FindLastIndex(e => RentalBuiltIn(db, e) && TypeOfItem(db, e.item) == type);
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

        // ---- trading -------------------------------------------------------------------------------------------

        // A batch (BeginBatch / EndBatch: a shop's Buy all / Sell all): its units reach the multiplayer host as one message.
        bool batching;
        int batchItem = -1, batchDelta, batchPrice;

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
                Stock.items.Insert(at < 0 ? Stock.items.Count : at, new ItemStack(item, 1));   // the stock stays in index order
            }
            if (!Storage) Shared(item, 1, 0);   // multiplayer: the shared stock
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

        static void RestoreIntegratedItem(Database db, ItemStack replacement)
        {
            if (replacement.builtIn) return;
            var original = IntegratedItemDefault(db, Session.ShipIndex, replacement);
            if (original == null || Session.Equipment.Exists(e => e.integratedMount == replacement.integratedMount)) return;
            Session.Equipment.Add(new ItemStack(original.item, Stacked(db, original.item) ?
                Mathf.Max(0, replacement.integratedAmmo) : original.amount) { builtIn = true, integratedMount = replacement.integratedMount });
        }

        /// <summary>Can a cargo item be mounted? Swap: a compatible mounted item must be replaced.</summary>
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
                Modding.ModContent.MultipleSecondaryMountsEnabled);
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
            swapWith = Session.Equipment.FindIndex(e => Modding.ModPvpPiracy.RentalEquipmentOccupiesSlots && RentalBuiltIn(db, e) && TypeOf(e.item) == type && PlaceTakes(Session.Equipment.IndexOf(e), item));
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

        // ---- ships ---------------------------------------------------------------------------------------------

        int HullMarketPrice(int ship, bool buy)
        {
            int basis = Shop.ShipPrice(db, ship, Station);
            return Storage ? basis : GameHooks.NpcMarketPrice?.Invoke(Station, -1, basis, buy) ?? basis;
        }

        public int ShipPrice(int ship) => HullMarketPrice(ship, false);
        public int CurrentShipTradeValue => Session.DeathLoaner ? 0 : ShipPrice(Session.ShipIndex);

        public int BuyShipPrice(int ship)
        {
            if (CronusGift(ship)) return 0;
            int price = HullMarketPrice(ship, true);
            return Storage ? price : GameHooks.FactionShipBuyPrice?.Invoke(Station, price) ?? price;
        }

        /// <summary>#122: Khador's Cronus at Kothar during step 77, once (Session.KhadorCronusGift; ModStation::OnTouchEnd
        /// 0xea4ec's makeShip(37, 0)). Its value (ShipPrice, a later trade-in) stays the table's, as the original rebuilds the
        /// flown ship with makeShip(-1).</summary>
        bool CronusGift(int ship) => ship == 37 && Station == 100 && !Storage && Session.KhadorCronusGift
                                     && !Session.FreePlay && Session.CampaignMission == 77;

        /// <summary>HangarWindow::selectItem (ship row): 'need' = missing credits after trading in the current ship.</summary>
        public Result CanBuyShip(int ship, out int need)
        {
            need = 0;
            if (Session.Passengers > 0 && Crew.Editing == null) return Result.Passengers;   // 336
            if (ship == Session.ShipIndex && !Session.DeathLoaner) return Result.SameShip;
            int cost = Cheats.FreeShopping ? 0 : BuyShipPrice(ship) - CurrentShipTradeValue;
            if (Session.Credits < cost) { need = (int)(cost - Session.Credits); return Result.NoCredits; }
            return Result.Ok;
        }

        /// <summary>Trade-in: credits += current - new; mounted items move to the first free slot of their type in the new
        /// ship (Ship::addEquipment), the rest to cargo; the dealer's row becomes the old ship. Mods belong to the hull
        /// (HangarWindow::OnTouchEnd 0x176d94): the new ship gets the bought row's mods, the row that takes the old ship gets
        /// the old ship's, so a ship sold and bought back keeps its Kaamo upgrades.</summary>
        public bool BuyShip(int ship)
        {
            if (CanBuyShip(ship, out _) != Result.Ok) return false;
            int old = Session.ShipIndex;
            var oldMods = new List<int>(Session.ShipMods ?? new List<int>());
            bool loaner = Session.DeathLoaner;
            if (!Cheats.FreeShopping) ChangeCredits(CurrentShipTradeValue - BuyShipPrice(ship));
            if (CronusGift(ship)) Session.KhadorCronusGift = false;   // the gift is taken: a row of it later is priced
            SwitchTo(ship, Stock.TakeMods(ship), dismount: true);
            int row = Stock.ships.IndexOf(ship);
            if (loaner) { if (row >= 0) Stock.ships.RemoveAt(row); }
            else
            {
                if (row >= 0) Stock.ships[row] = old; else Stock.ships.Add(old);
                Stock.PutMods(old, oldMods);
            }
            GameHooks.StockShipChanged?.Invoke(Station, ship, loaner ? -1 : old);   // multiplayer: the shared dealer list
            return true;
        }

        /// <summary>Remake mods: the ship blueprints' ships finished for this station (Blueprints.TakeBuiltShips), taken like
        /// bought ships: the old hull goes to the Kaamo Club when the club is owned and has none of its type, else it is traded
        /// in at its price into the dealer list; a skin's blueprint ("requiresShip", the hull flown) rebuilds the old hull
        /// instead (its Kaamo upgrades stay). The message for the player, null when none was waiting.</summary>
        public string DeliverBuiltShips()
        {
            var built = Blueprints.TakeBuiltShips(Station);
            if (built.Count == 0) return null;
            var text = new System.Text.StringBuilder();
            foreach (int deed in built)
            {
                int ship = Modding.ModBlueprints.ShipOf(deed);
                if (ship < 0 || db.Ship(ship) == null) continue;
                var bp = Modding.ModBlueprints.Of(deed);
                int old = Session.ShipIndex;
                var oldMods = new List<int>(Session.ShipMods ?? new List<int>());
                string oldName = GameNames.Ship(old);
                bool rebuilt = !Session.DeathLoaner && bp != null && bp.requiresShip >= 0 && bp.requiresShip == old;
                string how;
                if (Session.DeathLoaner) how = "Your emergency loaner was returned.";
                else if (rebuilt) how = string.Format(Localization.Extra("bpShipRebuilt", "Your {0} was rebuilt into it."), oldName);
                else if (KaamoClub.HasStorage && !KaamoClub.HasShip(old))
                {
                    KaamoClub.Store(old, 0, oldMods, EquipmentToStore());
                    how = string.Format(KaamoClub.HomeIsValkyrie ? Localization.Extra("bpShipStoredValkyrie", "Your {0} is parked on the Valkyrie.")
                        : Localization.Extra("bpShipStored", "Your {0} is parked in the Kaamo Club."), oldName);
                }
                else
                {
                    int price = ShipPrice(old);
                    ChangeCredits(price);
                    if (!Stock.ships.Contains(old)) Stock.ships.Add(old);
                    Stock.PutMods(old, oldMods);
                    how = string.Format(Localization.Extra("bpShipTradedIn", "Your {0} was traded in for {1}."), oldName, GameNames.Credits(price));
                }
                SwitchTo(ship, rebuilt ? oldMods : null, dismount: !rebuilt);
                if (text.Length > 0) text.Append("\n\n");
                text.Append(string.Format(Localization.Extra("bpShipReady", "Your new {0} is ready in the hangar."), GameNames.Ship(ship))).Append(' ').Append(how);
            }
            return text.Length > 0 ? text.ToString() : null;
        }

        /// <summary>Remake (Settings.KaamoKeepsEquipment, players' suggestion): a hull going into the Kaamo Club keeps what is
        /// mounted on it; this takes it off the flown ship (the new hull then starts bare, or with what its own storage row
        /// kept). Null with the option off: the items move over as in the original. The story's unsaleable items (the jump
        /// drive, a mission's gear) never stay behind: they stay mounted and move to the new hull.</summary>
        static List<ItemStack> EquipmentToStore(bool moveToNewShip = false)
        {
            if (moveToNewShip || !Settings.KaamoKeepsEquipment) return null;
            var kept = Session.Equipment.Where(e => !e.builtIn && IsSaleable(e.item)).ToList();   // built-ins stay with the hull's type
            Session.Equipment = Session.Equipment.Where(e => !e.builtIn && !IsSaleable(e.item)).ToList();
            return kept;
        }

        /// <summary>Remake (#83): "Keep" asks whether the equipment moves to the new ship (Yes) or stays on the old hull in
        /// the club (No): only while the option keeps it there and something the player may move is mounted.</summary>
        public static bool KeepAsksAboutEquipment => Settings.KaamoKeepsEquipment && Session.Equipment.Any(e => !e.builtIn && IsSaleable(e.item));

        /// <summary>The new hull becomes the flown ship: every mounted item moves to the first free slot of its type (in
        /// slot order, secondaries with their ammo), the rest to the hold; the cargo stays with the player. 'mount' = the
        /// items to put on it instead of the ones mounted now (a stored hull's own, KaamoKeepsEquipment). Remake (players'
        /// report): 'dismount' = a bought hull (dealer, lounge seller, Kaamo "Keep", a blueprint's ship) starts bare: the
        /// saleable items go to the hold (secondaries with their ammo) for the player to mount again or sell; the story's
        /// unsaleable items stay mounted (they can't be demounted, 323). The original moves them onto the new hull, which
        /// single player keeps: the bare hull is a multiplayer session's rule only. 'bought' (every caller but a stored hull
        /// taken out of the Kaamo Club): the ship counts as bought for the mods' bought(ship) (Session.ShipsBought).</summary>
        void SwitchTo(int ship, List<int> mods, List<ItemStack> mount = null, bool dismount = false, bool bought = true)
        {
            dismount &= NetSession.Active;
            if (bought) Session.ShipsBought.Add(Session.ShipRef(ship));
            var mounted = (mount ?? Session.Equipment).Where(e => !e.builtIn).ToList();   // the old hull's built-ins stay with it
            Session.ShipIndex = ship;
            Session.DeathLoaner = false;
            Session.ShipMods = mods != null ? new List<int>(mods) : new List<int>();
            Session.Equipment = new List<ItemStack>();
            Session.SelectedSecondary = -1;
            // The flown ship's keep their slots' order on the new hull (what sits in the last slots goes to the hold), packed
            // below; a stored hull's gear goes in list order (the story's first).
            var at = SlotPositions(db, mounted);
            bool reserved = Modding.ShipClassRules.HasSecondaryReservations(db.Ship(ship));
            for (int i = 0; i < mounted.Count; i++)
            {
                // A stored hull keeps its own dedicated replacements; moving gear to a different hull never transfers the factory mount.
                if (mount == null || IntegratedItemDefault(db, ship, mounted[i]) == null)
                { mounted[i].integratedMount = 0; mounted[i].integratedAmmo = 0; }
                mounted[i].slot = mount == null || (reserved && TypeOf(mounted[i].item) == 1) ? at[i] + 1 : 0;
            }
            var listOrder = new List<ItemStack>(mounted);
            if (mount == null) mounted = Enumerable.Range(0, mounted.Count).OrderBy(i => at[i]).Select(i => listOrder[i]).ToList();
            foreach (var e in mounted)
            {
                int type = TypeOf(e.item);
                if ((!dismount || !IsSaleable(e.item)) && (reserved && type == 1 ||
                    IntegratedItemDefault(db, ship, e) != null || MountedOfType(type).Count < SlotCount(type) || BayTakes(db, ship, e.item, Session.Equipment))) Session.Equipment.Add(e);
                else if (UnitsOf(db, e) > 0) AddToCargo(e.item, UnitsOf(db, e));
            }
            Session.Equipment = Session.Equipment.OrderBy(e => listOrder.IndexOf(e)).ToList();
            for (int type = 0; type <= 3; type++)
            {
                if (reserved && type == 1) continue;
                int n = 0;
                foreach (var e in Session.Equipment.Where(x => HasSlot(db, x) && TypeOf(x.item) == type).OrderBy(x => x.slot).ToList()) e.slot = ++n;
            }
            SyncBuiltIn(db);   // the new hull's own
            FitToMounts(db);   // its hardpoints' item lists (remake mods)
        }

        // ---- remake: a lounge seller's ship (AgentOffer.SellShip) ---------------------------------------------------
        // Like the dealer's trade-in, at the seller's 'price': the seller keeps the old hull (no dealer row takes it, and
        // its mods go with it); with the Kaamo Club owned "Keep" sends it there and the new ship costs the full price.

        public Result CanBuyShipFor(int ship, int price, out int need)
        {
            need = 0;
            if (Session.Passengers > 0) return Result.Passengers;   // 336
            if (ship == Session.ShipIndex) return Result.SameShip;
            int cost = Cheats.FreeShopping ? 0 : price - CurrentShipTradeValue;
            if (Session.Credits < cost) { need = (int)(cost - Session.Credits); return Result.NoCredits; }
            return Result.Ok;
        }

        public bool BuyShipFor(int ship, int price)
        {
            if (CanBuyShipFor(ship, price, out _) != Result.Ok) return false;
            if (!Cheats.FreeShopping) ChangeCredits(CurrentShipTradeValue - price);
            SwitchTo(ship, null, dismount: true);
            return true;
        }

        public Result CanKeepAndBuyShipFor(int ship, int price, out int need)
        {
            need = 0;
            if (Session.DeathLoaner) return Result.NotSaleable;
            if (Session.Passengers > 0) return Result.Passengers;
            if (ship == Session.ShipIndex) return Result.SameShip;
            if (KaamoClub.HasShip(Session.ShipIndex)) return Result.AlreadyStored;   // 328
            int cost = Cheats.FreeShopping ? 0 : price;
            if (Session.Credits < cost) { need = (int)(cost - Session.Credits); return Result.NoCredits; }
            return Result.Ok;
        }

        public bool KeepAndBuyShipFor(int ship, int price, bool moveEquipment = false)
        {
            if (CanKeepAndBuyShipFor(ship, price, out _) != Result.Ok) return false;
            int old = Session.ShipIndex;
            var oldMods = Session.ShipMods;
            if (!Cheats.FreeShopping) ChangeCredits(-price);
            var kept = EquipmentToStore(moveEquipment);
            SwitchTo(ship, null, dismount: !moveEquipment);
            KaamoClub.Store(old, 0, oldMods, kept);
            return true;
        }

        // ---- Kaamo Club ------------------------------------------------------------------------------------------

        /// <summary>CLAUDE.md "Kaamo Club": buy the offered hull into storage at full price, without trading the flown hull.
        /// Passengers and the flown hull's capacity do not constrain a delivery to storage.</summary>
        public Result CanBuyShipToKaamoFor(int ship, int price, out int need)
        {
            need = 0;
            if (!KaamoClub.HasStorage || NetSession.Active || db.Ship(ship) == null || price < 0) return Result.NotSaleable;
            if (KaamoClub.HasShip(ship)) return Result.AlreadyStored;
            int cost = Cheats.FreeShopping ? 0 : price;
            if (Session.Credits < cost) { need = (int)(cost - Session.Credits); return Result.NoCredits; }
            return Result.Ok;
        }

        public bool BuyShipToKaamoFor(int ship, int price, List<int> mods = null)
        {
            if (CanBuyShipToKaamoFor(ship, price, out _) != Result.Ok) return false;
            if (!KaamoClub.Store(ship, 0, mods != null ? new List<int>(mods) : null)) return false;
            if (!Cheats.FreeShopping) ChangeCredits(-price);
            Session.ShipsBought.Add(Session.ShipRef(ship));
            return true;
        }

        public Result CanBuyShipToKaamo(int ship, out int need)
        {
            need = 0;
            if (Storage || Stock.ships == null || !Stock.ships.Contains(ship)) return Result.NoStock;
            return CanBuyShipToKaamoFor(ship, BuyShipPrice(ship), out need);
        }

        public bool BuyShipToKaamo(int ship)
        {
            if (CanBuyShipToKaamo(ship, out _) != Result.Ok) return false;
            if (!BuyShipToKaamoFor(ship, BuyShipPrice(ship), Stock.ModsOf(ship))) return false;
            if (CronusGift(ship)) Session.KhadorCronusGift = false;
            Stock.TakeMods(ship);
            Stock.ships.Remove(ship);
            GameHooks.StockShipChanged?.Invoke(Station, ship, -1);
            return true;
        }

        /// <summary>327 -> 331 "Keep": the old hull goes to the club, the new one costs its full price.</summary>
        public Result CanKeepAndBuyShip(int ship, out int need)
        {
            need = 0;
            if (Session.DeathLoaner) return Result.NotSaleable;
            if (KaamoClub.HasShip(Session.ShipIndex)) return Result.AlreadyStored;   // 328 (the old ship's type)
            int cost = Cheats.FreeShopping ? 0 : BuyShipPrice(ship);
            if (Session.Credits < cost) { need = (int)(cost - Session.Credits); return Result.NoCredits; }
            return Result.Ok;
        }

        public bool KeepAndBuyShip(int ship, bool moveEquipment = false)
        {
            if (CanKeepAndBuyShip(ship, out _) != Result.Ok) return false;
            int old = Session.ShipIndex;
            var oldMods = Session.ShipMods;
            if (!Cheats.FreeShopping) ChangeCredits(-BuyShipPrice(ship));
            if (CronusGift(ship)) Session.KhadorCronusGift = false;
            var kept = EquipmentToStore(moveEquipment);
            SwitchTo(ship, Stock.TakeMods(ship), dismount: !moveEquipment);   // the bought row's mods (OnTouchEnd: getMods of the row, both branches)
            Stock.ships.Remove(ship);   // the bought row is gone
            GameHooks.StockShipChanged?.Invoke(Station, ship, -1);
            // A bare hull (makeShip(old) + its mods; Ship::clone resets the race to 0), or with its items (KaamoKeepsEquipment).
            KaamoClub.Store(old, 0, oldMods, kept);
            return true;
        }

        /// <summary>Row button 1 "Use" (332): 336 with passengers, 329 for the same type, else 333 asks.</summary>
        public Result CanUseStored(int index)
        {
            if (index < 0 || index >= KaamoClub.Ships.Count) return Result.NoStock;
            if (Session.Passengers > 0 && Crew.Editing == null) return Result.Passengers;   // (not for a crew member's ship)
            if (!Session.DeathLoaner && KaamoClub.Ships[index].ship == Session.ShipIndex) return Result.SameShip;
            // remake (Data.Crew): a crew pilot's old hull takes the row: not a type stored already (one hull per type, 328)
            if (Crew.Editing != null && KaamoClub.HasShip(Session.ShipIndex)) return Result.AlreadyStored;
            return Result.Ok;
        }

        /// <summary>333 -> Yes: the stored hull (its own mods) becomes the flown ship; the old hull takes its row. With
        /// KaamoKeepsEquipment each hull keeps its own items (the old one's stay on it in storage, the stored one's are
        /// mounted); without it the mounted items move over (the original) and a stored hull's items go to the storage.</summary>
        public bool UseStored(int index)
        {
            if (CanUseStored(index) != Result.Ok) return false;
            bool loaner = Session.DeathLoaner;
            var stored = KaamoClub.Ships[index];
            var storedGear = stored.equipment ?? new List<ItemStack>();
            var kept = EquipmentToStore();
            var old = new StoredShip(Session.ShipIndex, 0, Session.ShipMods, kept);
            if (kept != null) SwitchTo(stored.ship, stored.mods, Session.Equipment.Concat(storedGear).ToList(), bought: false);   // the story's items first
            else
            {
                SwitchTo(stored.ship, stored.mods, bought: false);
                KaamoClub.AddToStorage(storedGear);
            }
            if (loaner)
            {
                if (kept != null) KaamoClub.AddToStorage(kept);
                KaamoClub.Ships.RemoveAt(index);
            }
            else KaamoClub.Ships[index] = old;
            return true;
        }

        // ---- remake (Data.Crew, the user's wish 2026-11-29 "give them my ship"): the player's ship for a crew pilot's -------

        /// <summary>The player and a crew pilot swap ships, each hull with its mods and its own gear. Refused while a ship
        /// is being equipped or a hold swapped, with a lent ship (Session.ParkedShip), with passengers (336), or when a hold's
        /// cargo wouldn't fit the other ship's hold ('theirs': the pilot's).</summary>
        public Result CanSwapWithCrew(CrewMember m, out bool theirs)
        {
            theirs = false;
            if (Session.DeathLoaner || m == null || m.ship < 0 || Crew.Editing != null || Crew.CargoPartner != null || Session.ParkedShip != null) return Result.NoStock;
            if (Session.Passengers > 0) return Result.Passengers;
            if (m.ship == Session.ShipIndex) return Result.SameShip;
            if (Shop.CargoLoad() > Shop.ShipCargo(db, m.ship, Session.ModLevel(m.mods, 1), m.equipment)) return Result.HoldFull;
            var mine = Session.Equipment.Where(e => !e.builtIn && IsSaleable(e.item)).ToList();
            if (Crew.HoldLoad(m) > Shop.ShipCargo(db, Session.ShipIndex, Session.ModLevel(Session.ShipMods, 1), mine)) { theirs = true; return Result.HoldFull; }
            return Result.Ok;
        }

        /// <summary>The swap: the pilot's hull (its mods and gear, the story's unsaleable items first, SwitchTo's overflow to
        /// the hold) becomes the player's, repaired; the player's hull with its saleable gear becomes theirs. The cargo stays
        /// in each hold.</summary>
        public bool SwapWithCrew(CrewMember m)
        {
            if (CanSwapWithCrew(m, out _) != Result.Ok) return false;
            int mine = Session.ShipIndex;
            var myMods = new List<int>(Session.ShipMods ?? new List<int>());
            var story = Session.Equipment.Where(e => !e.builtIn && !IsSaleable(e.item)).ToList();
            var myGear = Session.Equipment.Where(e => !e.builtIn && IsSaleable(e.item)).ToList();
            var theirGear = (m.equipment ?? new List<ItemStack>()).Where(e => !e.builtIn).ToList();
            SwitchTo(m.ship, m.mods, story.Concat(theirGear).ToList(), bought: false);
            Session.PlayerHull = Session.PlayerArmor = -1;
            Session.PlayerShield = -1f;
            m.ship = mine;
            m.mods = myMods;
            m.equipment = myGear;
            Crew.BeginEdit(db, m);   // their new hull's built-ins (SyncBuiltIn)
            Crew.EndEdit();
            return true;
        }

        /// <summary>The stored hull's sell value (ListItem::getPrice = the adjusted Ship::getPrice; mods add nothing).</summary>
        public int StoredPrice(int index) => index >= 0 && index < KaamoClub.Ships.Count ? ShipPrice(KaamoClub.Ships[index].ship) : 0;

        /// <summary>Row button 10 "Sell" (330) -> 334 -> Yes.</summary>
        public bool SellStored(int index)
        {
            if (index < 0 || index >= KaamoClub.Ships.Count) return false;
            ChangeCredits(StoredPrice(index));
            KaamoClub.AddToStorage(KaamoClub.Ships[index].equipment);   // remake: its items stay in the club
            KaamoClub.Ships.RemoveAt(index);
            return true;
        }
    }
}
