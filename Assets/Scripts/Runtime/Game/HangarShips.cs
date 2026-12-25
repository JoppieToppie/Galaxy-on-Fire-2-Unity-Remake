// HangarShips.cs
// Hangar: ships, lounge sellers' ships, the Kaamo Club and crew pilots' ships (part of the partial Hangar; its fields are in Hangar.cs).

using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GoF2Remake.Data
{
    public partial class Hangar
    {


        // ---- ships ---------------------------------------------------------------------------------------------

        int HullMarketPrice(int ship, bool buy)
        {
            int basis = Shop.ShipPrice(db, ship, Station);
            return Storage ? basis : GameHooks.NpcMarketPrice?.Invoke(Station, -1, basis, buy) ?? basis;
        }
        // ---- ships ---------------------------------------------------------------------------------------------
        public int ShipPrice(int ship) => HullMarketPrice(ship, false);

        public int CurrentShipTradeValue => Session.DeathLoaner ? 0 : ShipPrice(Session.ShipIndex);
        /// <summary>What a dealer ship costs here (multiplayer: a faction station's VAT markup for non-members); ShipPrice is
        /// its value (a trade-in, the club's storage).</summary>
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
