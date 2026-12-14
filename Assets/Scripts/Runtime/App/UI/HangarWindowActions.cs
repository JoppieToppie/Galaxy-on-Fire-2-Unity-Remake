// HangarWindowActions.cs
// HangarWindow: the actions and the held trade arrows (part of the partial HangarWindow; its fields are in HangarWindow.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class HangarWindow
    {
        // ---- actions -----------------------------------------------------------------------------------------
        /// <summary>Left / right: sell / buy one unit of the selected shop item (Item::transaction). 'all' (a held arrow's repeat,
        /// HeldTrade): running out of credits after some units just stops, without the "not enough credits" message.</summary>
        public bool Trade(int direction, bool sound = true, int units = 1, bool all = false)
        {
            if (selected != null && selected.kind == RowKind.Ingredient)
            {
                // ADD sounds like selling (to the station, 0x64), TAKE like buying (to the ship, 0x65).
                bool moved = direction > 0 ? AddIngredient(units) : TakeIngredient(units);
                if (moved && sound) menu.PlayClip(direction > 0 ? menu.shopSell : menu.shopBuy);
                return moved;
            }
            if (selected == null || selected.kind != RowKind.ShopItem) return false;
            if (PlayerMarketplace && (selected.item != Freelance.Documents || PlayerStorageTab))
                return TradePlayerMarket(direction, units);
            if (PlayerMarketplace && direction < 0) return false;
            if (GoF2Remake.Multiplayer.NetStock.PriceTradePending) return false;
            if (!PlayerMarketplace && !hangar.Storage && GoF2Remake.Multiplayer.NetStock.ManagedPricing(hangar.Station, selected.item))
                return GoF2Remake.Multiplayer.NetStock.RequestPricedTrade(hangar.Station, selected.item, units, direction > 0);
            bool changed = false;
            for (int n = 0; n < units; n++)
            {
                if (direction > 0)
                {
                    var r = hangar.Buy(selected.item, out int need);
                    if (r == Hangar.Result.NoCredits)
                    {
                        if (!(all && changed)) menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(need)));
                        ReleaseArrow();
                        break;
                    }
                    if (r == Hangar.Result.HoldFull && !(all && changed))
                        menu.ShowToast(Crew.CargoPartner != null
                            ? string.Format(Localization.Extra("crewHoldFull", "{0}'s hold is full."), Crew.CargoPartner.name)
                            : Localization.Extra("shopHoldFull", "No room in the hold."));
                    if (r != Hangar.Result.Ok) { ReleaseArrow(); break; }
                }
                else
                {
                    var r = hangar.Sell(selected.item);
                    if (r == Hangar.Result.NotSaleable) menu.ShowToast(Localization.Get(323));
                    if (r == Hangar.Result.HoldFull && !(all && changed))   // remake (Data.Crew): a crew hold's room
                        menu.ShowToast(string.Format(Localization.Extra("crewHoldFull", "{0}'s hold is full."), hangar.TransferTo?.name));
                    if (r != Hangar.Result.Ok) { ReleaseArrow(); break; }
                }
                changed = true;
            }
            if (!changed) return false;
            if (sound) menu.PlayClip(direction > 0 ? menu.shopBuy : menu.shopSell);
            Rebuild();
            return true;
        }
        int PlayerStorageTransferLimit(int direction)
        {
            var storage = playerMarket?.storage;
            if (storage == null || selected?.kind != RowKind.ShopItem ||
                (direction < 0 ? !storage.canDeposit : !storage.canWithdraw)) return 0;
            int units = direction < 0 ? hangar.CargoOf(selected.item) : selected.stationUnits;
            int room = direction < 0 ? storage.capacity - storage.used :
                Math.Min(storage.cargoRoom, hangar.MaxLoad - hangar.Load);
            return Math.Max(0, Math.Min(500, Math.Min(units, room)));
        }

        bool TradePlayerMarket(int direction, int units)
        {
            if (playerMarket == null) return false;
            int id = playerMarket.stationId;
            int item = selected.item;
            if (PlayerStorageTab)
            {
                int amount = Math.Min(PlayerStorageTransferLimit(direction), units);
                return amount > 0 && SendPlayerMarketCommand($"{(direction < 0 ? "deposit" : "withdraw")} {id} {item} {amount}");
            }
            if (direction < 0)
            {
                if (selected.ownListing) return SendPlayerMarketCommand($"cancel-listing {id} {selected.listingId}");
                if (!playerMarket.canListGoods || hangar.CargoOf(item) <= 0 || !Hangar.IsSaleable(item)) return false;
                menu.OpenMarketplaceListing(item);
                return true;
            }
            int count = Math.Min(500, Math.Min(selected.stationUnits, units));
            return selected.listingId > 0 && !selected.ownListing && count > 0 &&
                SendPlayerMarketCommand($"buy-listing {id} {selected.listingId} {count}");
        }

        /// <summary>Enter / A / the action button: mount, demount or buy the selected ship; on a shop row buy one unit.</summary>
        public void Action()
        {
            if (DistributionNavigation) { ToggleDistributionSlot(distributionCursor); return; }
            Action(false);
        }

        void Action(bool shipDestinationChosen)
        {
            if (selected == null) return;
            var db = level.Database;
            switch (selected.kind)
            {
                // Remake (#24): A / Enter buys (takes, adds) one unit like the right arrow, X sells (stores) one like the left;
                // the original only has the arrows, and a confirm that did nothing on a shop row read as a dead button.
                case RowKind.MarketAction:
                    selected.marketAction?.Invoke();
                    break;
                case RowKind.ShopItem when PlayerStorageTab:
                    int direction = PlayerStorageTransferLimit(1) > 0 ? 1 : -1;
                    Trade(direction, units: PlayerStorageTransferLimit(direction));
                    break;
                case RowKind.ShopItem:
                case RowKind.Ingredient:
                    Trade(1);
                    break;
                case RowKind.Blueprint:
                    if (Blueprints.IsRestricted(selected.item)) { menu.ShowToast(Localization.Extra("bpRestricted", "This blueprint is unavailable in this multiplayer session.")); break; }
                    // Edit (283) -> tab 4, the ingredients.
                    menu.PlayRelease();
                    editing = selected.item;
                    pendingUnits.Clear();
                    startConfirmed = false;
                    selected = null;
                    Rebuild();
                    break;
                case RowKind.Autocomplete:
                    AskAutocomplete();
                    break;
                case RowKind.ShopLink:
                    // Remake: the Shop tab with the recipe's goods marked (GoToShopItem).
                    menu.PlayRelease();
                    GoToShopItem(-1);
                    break;
                case RowKind.Complete:
                    Complete();
                    break;
                case RowKind.VipCard:
                    AskBuyVip();   // remake: the Kaamo Club VIP Card
                    break;
                case RowKind.Slot when selected.equipment >= 0:
                {
                    int item = Session.Equipment[selected.equipment].item;
                    if (Session.Equipment[selected.equipment].builtIn)
                    {
                        if (hangar.IntegratedItemReplacements(selected.equipment).Length > 0)
                        {
                            OfferIntegratedItemReplacement(selected.equipment);
                            break;
                        }
                        menu.ShowToast(string.Format(Localization.Extra("shopBuiltInStays", "Built into the {0}: it stays with the ship."), ItemInfo.ShipName(Session.ShipIndex)));
                        break;
                    }
                    if (!Hangar.IsSaleable(item)) { menu.ShowToast(Localization.Get(323)); break; }
                    // HangarWindow::selectItem 0x178e20: a passenger cabin stays while the others couldn't seat the passengers aboard.
                    var cabin = level.Database.Item(item);
                    if (cabin != null && cabin.categoryId == 20 && Session.Passengers > 0
                        && Freelance.MaxPassengers(level.Database) - cabin.Stat("cabinSize") < Session.Passengers) { menu.ShowToast(Localization.Get(323)); break; }
                    hangar.Demount(selected.equipment);
                    menu.PlayClip(menu.shopDemount);
                    menu.ShowToast(Localization.Get(209).Replace("#N", ItemInfo.ItemName(item)));
                    Rebuild();   // #45: the selection stays where it was (Rebuild's nearest row), not back at the top
                    break;
                }
                case RowKind.CargoItem:
                {
                    int item = selected.item;
                    var r = hangar.CanMount(item, out int swapWith);
                    // Modified: a jump drive on a ship with one built in (Hangar.CanMount).
                    if (r == Hangar.Result.NotMountable && GalaxyMap.IsKhadorDrive(item) && GalaxyMap.HasIntegratedDrive(Session.ShipIndex))
                    { menu.ShowToast(Localization.Extra("driveBuiltIn", "This ship has a jump drive built in.")); break; }
                    // Remake mods: the ship's hardpoints take other weapons only (WeaponMount.accepts).
                    if (r == Hangar.Result.NotMountable && hangar.NoMountTakes(item))
                    { menu.ShowToast(Localization.Extra("noHardpointTakes", "No hardpoint on this ship takes this weapon.")); break; }
                    if (r == Hangar.Result.Swap)
                    {
                        var old = Session.Equipment[swapWith];
                        string text = old.builtIn && Hangar.IntegratedItemDefault(db, Session.ShipIndex, old) != null
                            ? string.Format(Localization.Extra("shopIntegratedItemSwap", "Replace the built-in {0} with {1}? The factory item stays with the ship."), ItemInfo.ItemName(old.item), ItemInfo.ItemName(item))
                            : Localization.Get(287).Replace("#ITEM1", ItemInfo.ItemName(old.item)).Replace("#ITEM2", ItemInfo.ItemName(item));
                        menu.ShowDialog(text, () =>
                        {
                            if (swapWith >= Session.Equipment.Count || Session.Equipment[swapWith] != old || !hangar.Swap(swapWith, item)) return;
                            menu.PlayClip(menu.shopMount);
                            Rebuild();
                        });
                    }
                    else if (r == Hangar.Result.Ok && hangar.Mount(item))
                    {
                        menu.PlayClip(menu.shopMount);
                        menu.ShowToast(Localization.Get(208).Replace("#N", ItemInfo.ItemName(item)));
                        Rebuild();
                    }
                    break;
                }
                case RowKind.ShopShip:
                {
                    int ship = selected.ship;
                    if (PlayerMarketplace)
                    {
                        if (playerMarket == null) break;
                        int marketStation = playerMarket.stationId, listing = selected.listingId;
                        if (selected.ownListing) SendPlayerMarketCommand($"delist-ship {marketStation} {listing}");
                        else menu.ShowDialog($"Buy {ItemInfo.ShipName(ship)} for {ItemInfo.Credits(selected.listingPrice)}? The ship will go to your personal fleet.",
                            () => SendPlayerMarketCommand($"buy-ship {marketStation} {listing}"));
                        break;
                    }
                    if (KaamoClub.HasStorage && !NetSession.Active && !shipDestinationChosen && Crew.Editing == null)
                    {
                        menu.ShowDialog(Localization.Get(304), () => menu.ShowChoice(
                            string.Format(KaamoClub.HomeIsValkyrie ? Localization.Extra("shipDeliveryChoiceValkyrie", "Fly the new ship, or deliver it to the Valkyrie for {0} without trading your current ship?")
                                : Localization.Extra("shipDeliveryChoice", "Fly the new ship, or deliver it to Kaamo for {0} without trading your current ship?"), ItemInfo.Credits(hangar.BuyShipPrice(ship))),
                            Localization.Extra("shipDeliveryFly", "Fly new ship"), KaamoClub.HomeIsValkyrie ? Localization.Extra("shipDeliveryValkyrie", "Buy to Valkyrie") : Localization.Extra("shipDeliveryKaamo", "Buy to Kaamo"),
                            () => Action(true), () => BuyToKaamo(ship), true));
                        break;
                    }
                    var r = hangar.CanBuyShip(ship, out int need);
                    if (r == Hangar.Result.Passengers) { menu.ShowToast(Localization.Get(336)); break; }
                    if (r == Hangar.Result.SameShip) { menu.ShowToast(Localization.Get(329)); break; }
                    if (r == Hangar.Result.NoCredits) { menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(need))); break; }
                    void Bought()
                    {
                        level.ReplacePlayerShip(ship);
                        menu.ShowToast(Localization.Get(303).Replace("#N", db.Ship(ship)?.name ?? ItemInfo.ShipName(ship)));
                        selected = null;
                        Rebuild();
                    }
                    // Multiplayer: the dealer's ship is reserved with the host first (another pilot may be buying it).
                    void SoldOut()
                    {
                        menu.ShowToast(Localization.Extra("mpShipSoldOut", "Sold: another pilot bought this ship."));
                        selected = null;
                        Rebuild();
                    }
                    void Reserved(System.Func<bool> trade) => GoF2Remake.Multiplayer.NetStock.ReserveShip(hangar.Station, ship, () =>
                    {
                        if (trade()) Bought();
                        else GoF2Remake.Multiplayer.NetStock.ShipChanged(hangar.Station, -1, ship);   // not bought after all: back
                    }, SoldOut);
                    void TradeIn() => Reserved(() => hangar.BuyShip(ship));
                    // Remake (#60): the question says what happens to the old ship (the original's 304 doesn't): it is traded in.
                    int oldPrice = hangar.CurrentShipTradeValue, difference = hangar.BuyShipPrice(ship) - oldPrice;
                    string tradeIn = Localization.Get(304) + "\n\n" + string.Format(difference >= 0
                            ? Localization.Extra("shopTradeInNote", "Your {0} is traded in for {1}, so you pay {2}.")
                            : Localization.Extra("shopTradeInRefund", "Your {0} is traded in for {1}, so you get {2} back."),
                        ItemInfo.ShipName(Session.ShipIndex), ItemInfo.Credits(oldPrice), ItemInfo.Credits(Mathf.Abs(difference)))
                        + "\n\n" + Localization.Extra("shopGearToHold", "Your equipment goes into the cargo hold.");
                    if (!KaamoClub.HasStorage || Session.DeathLoaner) { menu.ShowDialog(tradeIn, TradeIn); break; }
                    // 304, then 327 "sell your old ship or keep it and have it brought to your station?" (330 / 331).
                    void ChooseOldShip() => menu.ShowChoice(Localization.Get(327), Localization.Get(330), Localization.Get(331), TradeIn, () =>
                    {
                        var k = hangar.CanKeepAndBuyShip(ship, out int missing);
                        if (k == Hangar.Result.AlreadyStored) { menu.ShowDialog(Localization.Get(328), null, true); return; }
                        if (k == Hangar.Result.NoCredits) { menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(missing))); return; }
                        menu.AskMoveEquipment(move => Reserved(() => hangar.KeepAndBuyShip(ship, move)));   // #83
                    }, true);
                    if (shipDestinationChosen) ChooseOldShip();
                    else menu.ShowDialog(Localization.Get(304), ChooseOldShip);
                    break;
                }
                case RowKind.StoredShip:
                {
                    // remake (Data.Crew): a crew pilot's ship takes a stored hull the same way (their old one takes its row)
                    int index = selected.equipment;
                    var r = hangar.CanUseStored(index);
                    if (r == Hangar.Result.Passengers) { menu.ShowToast(Localization.Get(336)); break; }
                    if (r == Hangar.Result.AlreadyStored) { menu.ShowDialog(Localization.Get(328), null, true); break; }
                    if (r == Hangar.Result.SameShip) { menu.ShowToast(Localization.Get(329)); break; }
                    if (r != Hangar.Result.Ok) break;
                    menu.ShowDialog(Localization.Get(333), () =>
                    {
                        if (!hangar.UseStored(index)) return;
                        level.ReplacePlayerShip(Session.ShipIndex);
                        level.RefreshParkedShips();
                        selected = null;
                        Rebuild();
                    });
                    break;
                }
            }
        }
        void BuyToKaamo(int ship)
        {
            var result = hangar.CanBuyShipToKaamo(ship, out int need);
            if (result == Hangar.Result.AlreadyStored) { menu.ShowDialog(Localization.Get(328), null, true); return; }
            if (result == Hangar.Result.NoCredits) { menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(need))); return; }
            if (result != Hangar.Result.Ok) return;
            if (!hangar.BuyShipToKaamo(ship)) return;
            level.RefreshParkedShips();
            menu.ShowToast(string.Format(KaamoClub.HomeIsValkyrie ? Localization.Extra("shipDeliveredValkyrie", "Your {0} was delivered to the Valkyrie.")
                : Localization.Extra("shipDeliveredKaamo", "Your {0} was delivered to Kaamo."), ItemInfo.ShipName(ship)));
            selected = null;
            Rebuild();
        }

        void OfferIntegratedItemReplacement(int equipmentIndex)
        {
            var original = Session.Equipment[equipmentIndex];
            var choices = hangar.IntegratedItemReplacements(equipmentIndex);
            void Offer(int n)
            {
                if (n >= choices.Length) return;
                int item = choices[n];
                string text = string.Format(Localization.Extra("shopIntegratedItemSwap", "Replace the built-in {0} with {1}? The factory item stays with the ship."), ItemInfo.ItemName(original.item), ItemInfo.ItemName(item));
                menu.ShowChoice(text, Localization.Extra("shopReplaceIntegratedItem", "Replace"), n + 1 < choices.Length ? Localization.Extra("shopNextIntegratedItem", "Next item") : Localization.Extra("shopCancelIntegratedItem", "Cancel"), () =>
                {
                    if (equipmentIndex >= Session.Equipment.Count || Session.Equipment[equipmentIndex] != original || !hangar.ReplaceIntegratedItem(equipmentIndex, item)) return;
                    menu.PlayClip(menu.shopMount);
                    Rebuild();
                }, () => Offer(n + 1), true);
            }
            Offer(0);
        }

        /// <summary>The second row button (X / controller X): Sell a stored hull (330 -> 334).</summary>
        // Remake (players' request, the "Hangar UI" thread 2026-10-13: "a slider for buying / selling"): a click on the hold's
        // amount in the trade box types the tonnes to have; the shop buys or sells up or down to it in one trade.
        void HookAmountEntry()
        {
            var side = tradeCargo?.parent;
            if (side == null) return;
            side.pickingMode = PickingMode.Position;   // (Ignore in the UXML)
            amountField = new TextField { maxLength = 7 };
            amountField.AddToClassList("gof-field");
            amountField.AddToClassList("trade-amount-field");
            amountField.style.display = DisplayStyle.None;
            side.Add(amountField);
            side.RegisterCallback<ClickEvent>(_ => BeginAmountEntry());
            amountField.RegisterCallback<FocusInEvent>(_ => GoF2Remake.Multiplayer.NetChat.SetTyping(true));   // the game's keys rest
            amountField.RegisterCallback<FocusOutEvent>(_ => EndAmountEntry(true));
            amountField.RegisterCallback<KeyDownEvent>(e =>
            {
                bool enter = e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter;
                if (!enter && e.keyCode != KeyCode.Escape) return;
                e.StopPropagation();
                EndAmountEntry(enter);
            }, TrickleDown.TrickleDown);
            TextFieldKeys.Guard(amountField);
            PhoneKeyboard.Attach(amountField);
            // The controller's keyboard (PadAmountEntry) writes the field on Done: that is the trade.
            amountField.RegisterValueChangedCallback(e =>
            {
                if (!padAmount) return;
                padAmount = false;
                if (selected != null && selected.kind == RowKind.ShopItem && selected.item == amountItem && int.TryParse(e.newValue?.Trim(), out int target))
                    TradeTo(amountItem, target);
            });
        }

        /// <summary>Remake (the typed amount on a controller): the right stick press on a shop row opens the controller's
        /// keyboard on the hold's amount (PadKeyboard, as the Kaamo search); Done trades to it.</summary>
        public void PadAmountEntry()
        {
            if (PlayerMarketplace) return;
            if (!IsOpen || amountField == null || selected == null || selected.kind != RowKind.ShopItem) return;
            menu.PlayPush();
            amountItem = selected.item;
            padAmount = true;
            amountField.SetValueWithoutNotify(hangar.CargoOf(amountItem).ToString());
            PadKeyboard.Open(screenRoot, amountField);
        }

        void BeginAmountEntry()
        {
            if (PlayerMarketplace) return;
            if (selected == null || selected.kind != RowKind.ShopItem || amountField.style.display == DisplayStyle.Flex) return;
            padAmount = false;
            amountItem = selected.item;
            amountField.SetValueWithoutNotify(hangar.CargoOf(amountItem).ToString());
            tradeCargo.style.display = DisplayStyle.None;
            amountField.style.display = DisplayStyle.Flex;
            amountField.schedule.Execute(() => { amountField.Focus(); amountField.SelectAll(); });
        }

        void EndAmountEntry(bool apply)
        {
            if (amountField == null || amountField.style.display != DisplayStyle.Flex) return;
            amountField.style.display = DisplayStyle.None;
            tradeCargo.style.display = DisplayStyle.Flex;
            GoF2Remake.Multiplayer.NetChat.SetTyping(false);
            if (apply && selected != null && selected.kind == RowKind.ShopItem && selected.item == amountItem
                && int.TryParse(amountField.value?.Trim(), out int target))
                TradeTo(amountItem, target);
        }

        /// <summary>The hold's 'item' bought or sold up or down to 'target' t, as far as the stock and the credits reach; one
        /// batch, so a session's shared stock hears one message.</summary>
        void TradeTo(int item, int target)
        {
            if (PlayerMarketplace) return;
            int have = hangar.CargoOf(item), start = have, need = 0;
            target = Mathf.Max(0, target);
            bool broke = false;
            hangar.BeginBatch();
            while (have < target)
            {
                var r = hangar.Buy(item, out need);
                if (r != Hangar.Result.Ok) { broke = r == Hangar.Result.NoCredits; break; }
                have++;
            }
            while (have > target && hangar.Sell(item) == Hangar.Result.Ok) have--;
            hangar.EndBatch();
            if (broke) menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(need)));
            if (have == start) return;
            menu.PlayClip(have > start ? menu.shopBuy : menu.shopSell);
            Rebuild();
        }

        /// <summary>Remake (players' request): every commodity in the hold sold (stored) at once, Energy Cells kept
        /// (Hangar.SellAllCommodities); the shop row's SELL ALL CARGO, G, LT.</summary>
        public void SellAllCargo()
        {
            if (!IsOpen || tab != Tab.Shop || !hangar.HasCommoditiesToSell() || hangar.SellAllCommodities() <= 0) return;
            menu.PlayClip(menu.shopSell);
            Rebuild();
        }

        public void SecondaryAction()
        {
            if (BeginOrApplyDistributionNavigation()) return;
            if (PlayerStorageTab && selected?.kind == RowKind.ShopItem)
            {
                Trade(-1, units: PlayerStorageTransferLimit(-1));
                return;
            }
            // Remake: X / the left arrow (an ingredient's TAKE).
            if (selected != null && (selected.kind == RowKind.ShopItem || selected.kind == RowKind.Ingredient)) { Trade(-1); return; }
            // Remake (players' feedback): a mounted item's MOVE, to the next slot of its type (the last one to the first).
            if (selected != null && selected.kind == RowKind.Slot && selected.equipment >= 0)
            {
                int next = hangar.NextSlot(selected.equipment);
                if (next >= 0) MoveSlot(selected.equipment, next);
                return;
            }
            if (selected == null || selected.kind != RowKind.StoredShip) return;
            int index = selected.equipment;
            menu.PlayRelease();
            menu.ShowDialog(Localization.Get(334), () =>
            {
                if (!hangar.SellStored(index)) return;
                level.RefreshParkedShips();
                selected = null;
                Rebuild();
            });
        }
        /// <summary>Remake: the mounted item at 'equipment' to slot 'place' of its type (Hangar.MoveToSlot); it stays
        /// selected in its new row.</summary>
        void MoveSlot(int equipment, int place)
        {
            if (!hangar.MoveToSlot(equipment, place)) return;
            menu.PlayClip(menu.shopMount);   // the hangar ship's weapon models follow (StationLevel.RefreshTurret)
            Rebuild();
        }

        /// <summary>Remake: a mounted Ship tab row dragged onto another slot row of its type (mounted or empty) with the
        /// mouse or a pen moves the item there (touch keeps the list's scrolling: MOVE does it there).</summary>
        void HookSlotDrag(Row row, VisualElement e)
        {
            e.RegisterCallback<PointerDownEvent>(ev =>
            {
                if (row.equipment < 0 || ev.button != 0 || ev.pointerType == UnityEngine.UIElements.PointerType.touch || dragPointer >= 0) return;
                dragRow = row;
                dragPointer = ev.pointerId;
                dragStart = ev.position;
                dragging = false;
                dragMoved = false;
                e.CapturePointer(ev.pointerId);
            });
            e.RegisterCallback<PointerMoveEvent>(ev =>
            {
                if (ev.pointerId != dragPointer || dragRow != row) return;
                if (!dragging && ((Vector2)ev.position - dragStart).magnitude < 12f) return;
                if (!dragging) { dragging = true; e.AddToClassList("list-row--dragging"); }
                var over = RowAt(ev.position);
                var target = over != null && over != row && over.kind == RowKind.Slot && over.type == row.type && over.place >= 0 ? over : null;
                if (target == dragTarget) return;
                dragTarget?.element.RemoveFromClassList("list-row--drop-target");
                dragTarget = target;
                dragTarget?.element.AddToClassList("list-row--drop-target");
            });
            e.RegisterCallback<PointerUpEvent>(ev =>
            {
                if (ev.pointerId != dragPointer) return;
                var target = dragging ? dragTarget : null;
                dragMoved = dragging;
                EndSlotDrag(e);
                if (dragMoved) list.schedule.Execute(() => dragMoved = false);
                if (target != null) MoveSlot(row.equipment, target.place);
            });
            e.RegisterCallback<PointerCaptureOutEvent>(_ => { if (dragRow == row) EndSlotDrag(e); });
        }

        void EndSlotDrag(VisualElement e)
        {
            if (dragPointer >= 0 && e.HasPointerCapture(dragPointer)) e.ReleasePointer(dragPointer);
            e.RemoveFromClassList("list-row--dragging");
            dragTarget?.element.RemoveFromClassList("list-row--drop-target");
            dragRow = dragTarget = null;
            dragPointer = -1;
            dragging = false;
        }

        /// <summary>The list row under a panel position (null = none).</summary>
        Row RowAt(Vector2 position)
        {
            for (var v = list.panel?.Pick(position); v != null; v = v.parent)
            {
                var r = rows.Find(x => x.element == v);
                if (r != null) return r;
            }
            return null;
        }

        public bool StorageMode => hangar != null && hangar.Storage;
        void HookArrow(VisualElement arrow, int direction)
        {
            arrow.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button != 0 || heldPointer >= 0 || arrow.ClassListContains("trade-arrow--disabled")) return;
                heldPointer = e.pointerId;
                heldDirection = direction;
                arrow.CapturePointer(e.pointerId);
                arrow.AddToClassList("trade-arrow--pressed");
                BeginHold(direction);
                e.StopPropagation();
            });
            arrow.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == heldPointer) ReleaseArrow(); });
            arrow.RegisterCallback<PointerCancelEvent>(e => { if (e.pointerId == heldPointer) ReleaseArrow(); });
            // A lost capture (the window closed or rebuilt mid-press) never sends the release: the arrow kept trading.
            arrow.RegisterCallback<PointerCaptureOutEvent>(e => { if (e.pointerId == heldPointer) ReleaseArrow(); });
        }
        void ReleaseArrow()
        {
            int id = heldPointer;
            heldPointer = -1;   // first: releasing the capture sends PointerCaptureOut back here
            if (id >= 0)
            {
                if (sellButton.HasPointerCapture(id)) sellButton.ReleasePointer(id);
                if (buyButton.HasPointerCapture(id)) buyButton.ReleasePointer(id);
            }
            heldDirection = 0;
            sellButton.RemoveFromClassList("trade-arrow--pressed");
            buyButton.RemoveFromClassList("trade-arrow--pressed");
            HeldTrade.SetFill(sellFill, 0f);
            HeldTrade.SetFill(buyFill, 0f);
            // The hold's trades to the multiplayer host as one message (the user's request: not one per unit).
            if (holdBatch) { holdBatch = false; hangar.EndBatch(); }
        }
        /// <summary>A press on an arrow: one unit now, the stack the hold will work through counted (HeldTrade: selling what
        /// the hold has of it, buying the station's stock as far as the hold has room, adding to a blueprint what the hold has),
        /// and on a shop row its units until the release are one batch (Hangar.BeginBatch), so a multiplayer session's host
        /// hears of the whole hold once, when the arrow is let go (ReleaseArrow).</summary>
        void BeginHold(int direction)
        {
            heldMs = 0f;
            holdDone = 1;
            holdTotal = 1;
            if (PlayerMarketplace && selected?.kind == RowKind.ShopItem)
            {
                Trade(direction);
                ReleaseArrow();
                return;
            }
            if (selected != null && selected.kind == RowKind.ShopItem)
            {
                holdTotal = direction < 0 ? hangar.CargoOf(selected.item)
                          : hangar.MaxLoad > hangar.Load ? Mathf.Min(hangar.StockOf(selected.item), hangar.MaxLoad - hangar.Load)
                          : hangar.StockOf(selected.item);   // players' request: a full hold, the original's overfilling at a station, held too
                if (!holdBatch) { hangar.BeginBatch(); holdBatch = true; }
            }
            else if (selected != null && selected.kind == RowKind.Ingredient)
                holdTotal = direction > 0 ? hangar.BlueprintSupply(selected.item) : TakeableUnits();
            // A shop row's unit sounds through HeldTrade's pitched voice (the repeats rise from here); the fill waits for the hold.
            if (selected != null && (selected.kind == RowKind.ShopItem || selected.kind == RowKind.Ingredient))
            {
                if (Trade(direction, false)) TradeTick(direction);
            }
            else Trade(direction);
        }
        void TradeTick(int direction) => HeldTrade.Tick(direction > 0 ? menu.shopBuy : menu.shopSell, holdDone, holdTotal);
        /// <summary>Keyboard / controller: the held vertical (select) and horizontal (sell / buy) direction, every frame.</summary>
        public void HoldDirections(int vertical, int horizontal, float dtMs)
        {
            if (!IsOpen) return;
            if (vertical != moveDirection)
            {
                moveDirection = vertical;
                moveMs = -350f;
                if (vertical != 0) MoveSelection(vertical, true);
            }
            else if (vertical != 0 && (moveMs += dtMs) >= 80f)
            {
                moveMs = 0f;
                MoveSelection(vertical);
            }

            // While selecting hardpoints, horizontal input must never start a trade hold.
            if (DistributionNavigation) { if (heldPointer == KeyHold) ReleaseArrow(); keyDirection = horizontal; return; }
            // A new press starts a hold (repeated in Update); a failed trade ends it until the key is pressed again.
            if (horizontal == keyDirection) return;
            keyDirection = horizontal;
            if (heldPointer == KeyHold) ReleaseArrow();
            if (horizontal == 0 || heldPointer >= 0) return;   // released, or a finger / the mouse holds an arrow
            heldPointer = KeyHold;
            heldDirection = horizontal;
            (horizontal < 0 ? sellButton : buyButton).AddToClassList("trade-arrow--pressed");
            BeginHold(horizontal);
        }
    }
}
