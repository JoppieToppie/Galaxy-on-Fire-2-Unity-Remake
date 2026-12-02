// HangarWindowDetails.cs
// HangarWindow: the details panel (part of the partial HangarWindow; its fields are in HangarWindow.cs).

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
        void ShowDetails()
        {
            using var modUi = Modding.ModScripts.StationUiScope(window, PlayerMarketplace && (tab == Tab.Shop || tab == Tab.Storage) ? "marketplace" : "hangar", () => tab.ToString().ToLowerInvariant());
            FillDetails();
            PlaceRowActions();
            ShowSecondaryDistribution();
            rowActions.schedule.Execute(FitRowActionMinimum);
        }
        VisualElement secondaryDistributionPanel;
        Label distributionCargo, distributionMounted, distributionTotal, distributionCount, distributionStatus;
        Button distributionApply;
        int distributionItem = -1, distributionCursor;
        bool distributionNavigation;
        readonly HashSet<int> distributionSlots = new HashSet<int>();
        int[] distributionEligible = Array.Empty<int>();
        public bool DistributionNavigation => distributionNavigation && distributionItem >= 0;

        string DistributionText(string key, string fallback) => Localization.Extra(key, fallback);

        void ResetSecondaryDistribution()
        {
            distributionNavigation = false;
            distributionCursor = 0;
            distributionItem = -1;
            distributionSlots.Clear();
            distributionEligible = Array.Empty<int>();
            secondaryDistributionPanel?.RemoveFromHierarchy();
            secondaryDistributionPanel = null;
            rowActions.style.display = StyleKeyword.Null;
            foreach (var row in rows) ClearDistributionRow(row);
        }

        void ClearDistributionRow(Row row)
        {
            if (row.distributionToggle == null) return;
            row.distributionToggle.RemoveFromHierarchy();
            row.distributionToggle = null;
            row.element.RemoveFromClassList("list-row--allocation");
            row.element.RemoveFromClassList("list-row--allocation-selected");
            row.element.RemoveFromClassList("list-row--allocation-cursor");
            if (row.distributionSub == null) return;
            row.distributionSub.text = row.distributionOriginalSub;
            foreach (var child in row.distributionSub.parent.Children())
                child.style.display = StyleKeyword.Null;
        }

        void ShowSecondaryDistribution()
        {
            secondaryDistributionPanel?.RemoveFromHierarchy();
            secondaryDistributionPanel = null;
            foreach (var row in rows) ClearDistributionRow(row);
            if (!ShipTab || selected == null || (selected.kind != RowKind.Slot && selected.kind != RowKind.CargoItem))
            { ResetSecondaryDistribution(); return; }
            int item = selected.kind == RowKind.Slot && selected.equipment >= 0 && selected.equipment < Session.Equipment.Count
                ? Session.Equipment[selected.equipment].item : selected.item;
            var eligible = item >= 0 ? hangar.SecondaryDistributionSlots(item) : Array.Empty<int>();
            if (eligible.Length < 2) { ResetSecondaryDistribution(); return; }

            distributionEligible = eligible;
            if (distributionItem != item)
            {
                distributionItem = item;
                distributionNavigation = false;
                distributionSlots.Clear();
                var places = hangar.SlotsOfType(1);
                foreach (int slot in eligible)
                    if (places[slot - 1] >= 0) distributionSlots.Add(slot);
                // A new weapon in cargo starts with all compatible empty mounts selected.
                if (distributionSlots.Count == 0) distributionSlots.UnionWith(eligible);
            }
            distributionSlots.IntersectWith(eligible);
            if (!eligible.Contains(distributionCursor)) distributionCursor = eligible[0];

            var panel = secondaryDistributionPanel = new VisualElement();
            panel.AddToClassList("secondary-allocation");
            // Leave the existing item icon/name and the normal stats/description in place.
            detailsPanel.Insert(detailsPanel.IndexOf(detailIcon.parent) + 1, panel);
            var heading = new Label(DistributionText("secondaryAllocationTitle", "MOUNT DISTRIBUTION").UiCaps());
            heading.AddToClassList("secondary-allocation-heading");
            heading.AddToClassList("gof-semibold");
            panel.Add(heading);

            Label Metric(string caption)
            {
                var line = new VisualElement();
                line.AddToClassList("secondary-allocation-metric");
                var label = new Label(caption);
                label.AddToClassList("secondary-allocation-label");
                line.Add(label);
                var value = new Label();
                value.AddToClassList("secondary-allocation-value");
                value.AddToClassList("gof-semibold");
                line.Add(value);
                panel.Add(line);
                return value;
            }
            distributionCargo = Metric(DistributionText("secondaryAllocationCargo", "Ammo in cargo"));
            distributionCount = Metric(DistributionText("secondaryAllocationSelected", "Selected mounts"));
            distributionMounted = Metric(DistributionText("secondaryAllocationMounted", "Selected mounted ammo"));
            distributionTotal = Metric(DistributionText("secondaryAllocationTotal", "Total ammunition"));
            distributionTotal.AddToClassList("secondary-allocation-total");

            var actions = new VisualElement();
            actions.AddToClassList("secondary-allocation-actions");
            Button Control(string text, Action action)
            {
                var b = new Button(action) { text = text.UiCaps(), focusable = false };
                b.AddToClassList("detail-action");
                b.AddToClassList("gof-semibold");
                b.AddToClassList("secondary-allocation-button");
                return b;
            }
            actions.Add(Control(DistributionText("secondaryAllocationAll", "Select all"), () =>
            {
                distributionSlots.UnionWith(distributionEligible);
                menu.PlayRelease();
                RefreshSecondaryDistribution();
            }));
            actions.Add(Control(DistributionText("secondaryAllocationClear", "Clear"), () =>
            {
                distributionSlots.Clear();
                menu.PlayRelease();
                RefreshSecondaryDistribution();
            }));
            panel.Add(actions);
            distributionApply = Control(DistributionText("secondaryAllocationApply", "Mount & distribute"), ApplySecondaryDistribution);
            distributionApply.AddToClassList("secondary-allocation-apply");
            panel.Add(distributionApply);
            distributionStatus = new Label();
            distributionStatus.AddToClassList("secondary-allocation-status");
            panel.Add(distributionStatus);

            // The existing numbered secondary rows are the only hardpoint selector.
            // Embedded buttons consume presses so they never invoke row drag or double-click fitting.
            foreach (var row in rows)
            {
                if (row.kind != RowKind.Slot || row.type != 1 || row.place < 0) continue;
                int slot = row.place + 1;
                var toggle = row.distributionToggle = new Button(() => ToggleDistributionSlot(slot)) { focusable = false };
                toggle.AddToClassList("secondary-allocation-toggle");
                toggle.AddToClassList("gof-semibold");
                KeepInButton(toggle);
                row.element.Insert(0, toggle);
                row.element.AddToClassList("list-row--allocation");
            }
            RefreshSecondaryDistribution();
        }

        void ToggleDistributionSlot(int slot)
        {
            if (distributionItem < 0 || !distributionEligible.Contains(slot)) return;
            if (!distributionSlots.Add(slot)) distributionSlots.Remove(slot);
            menu.PlayRelease();
            RefreshSecondaryDistribution();
        }

        void RefreshSecondaryDistribution()
        {
            if (secondaryDistributionPanel == null || distributionItem < 0) return;
            var eligible = hangar.SecondaryDistributionSlots(distributionItem);
            distributionEligible = eligible;
            distributionSlots.IntersectWith(eligible);
            if (!eligible.Contains(distributionCursor)) distributionCursor = eligible.FirstOrDefault();
            bool valid = hangar.TryPreviewSecondaryDistribution(distributionItem, distributionSlots,
                out var allocation, out long cargo, out long mounted);
            distributionCargo.text = cargo.ToString("N0");
            distributionCount.text = $"{distributionSlots.Count} / {eligible.Length}";
            distributionMounted.text = mounted.ToString("N0");
            distributionTotal.text = (cargo + mounted).ToString("N0");
            distributionApply.SetEnabled(valid);
            distributionApply.EnableInClassList("detail-action--disabled", !valid);
            distributionStatus.text = distributionSlots.Count == 0
                ? DistributionText("secondaryAllocationChoose", "Select compatible mounts in the ship list.")
                : !valid ? DistributionText("secondaryAllocationInsufficient", "Not enough ammunition for the selected mounts.")
                : DistributionNavigation
                    ? DistributionText("secondaryAllocationNavigate", "Select a mount, confirm to toggle, X to apply. Back cancels navigation.")
                    : InputMode.Current == InputKind.Gamepad
                        ? DistributionText("secondaryAllocationGamepad", "Only selected mounts change. X: select mounts.")
                        : DistributionText("secondaryAllocationUnchanged", "Only selected mounts are modified.");
            if (DistributionNavigation) rowActions.style.display = DisplayStyle.None;
            else rowActions.style.display = StyleKeyword.Null;

            foreach (var row in rows)
            {
                if (row.distributionToggle == null || row.distributionSub == null) continue;
                int slot = row.place + 1;
                bool allowed = eligible.Contains(slot), chosen = distributionSlots.Contains(slot);
                var button = row.distributionToggle;
                button.text = allowed ? (chosen ? "✓" : "□") : "–";
                button.SetEnabled(allowed);
                button.EnableInClassList("secondary-allocation-toggle--selected", chosen);
                row.element.EnableInClassList("list-row--allocation-selected", chosen);
                row.element.EnableInClassList("list-row--allocation-cursor", DistributionNavigation && distributionCursor == slot);
                int ammo = row.equipment >= 0 && row.equipment < Session.Equipment.Count
                    ? Math.Max(0, Session.Equipment[row.equipment].amount) : 0;
                string status;
                if (!allowed)
                {
                    bool reserved = !Modding.ShipClassRules.SecondarySlotFits(level.Database.Item(distributionItem), hangar.Ship, slot);
                    status = reserved ? DistributionText("secondaryAllocationReserved", "Reserved mount")
                        : DistributionText("secondaryAllocationOccupied", "Different weapon");
                }
                else if (chosen)
                {
                    string change = row.equipment >= 0 ? DistributionText("secondaryAllocationRebalance", "Rebalance")
                        : DistributionText("secondaryAllocationMount", "Mount") + " " + ItemInfo.ItemName(distributionItem);
                    status = valid && allocation.TryGetValue(slot, out int count) ? $"{ammo:N0} → {count:N0}  ·  {change}" : change;
                }
                else status = DistributionText("secondaryAllocationNoChange", "Unchanged");
                row.distributionSub.text = $"S{slot}  ·  {status}";
                foreach (var child in row.distributionSub.parent.Children())
                    child.style.display = child == row.distributionSub ? DisplayStyle.Flex : DisplayStyle.None;
                button.tooltip = row.distributionSub.text;
            }
        }

        void ApplySecondaryDistribution()
        {
            int item = distributionItem;
            int slot = distributionSlots.Count > 0 ? distributionSlots.Min() : 0;
            if (item < 0 || !hangar.DistributeSecondaries(item, distributionSlots))
            {
                menu.ShowToast(DistributionText("secondaryAllocationChanged", "Allocation changed or is unavailable. Check your mounts."));
                Rebuild();
                return;
            }
            distributionNavigation = false;
            var places = hangar.SlotsOfType(1);
            // Preserve the weapon context even when its cargo row disappears.
            selected = new Row { kind = RowKind.Slot, item = item, type = 1, place = slot - 1, equipment = places[slot - 1] };
            menu.PlayClip(menu.shopMount);
            Rebuild();
            menu.RefreshCredits();
        }

        bool BeginOrApplyDistributionNavigation()
        {
            if (secondaryDistributionPanel == null || distributionEligible.Length < 2) return false;
            if (DistributionNavigation) { ApplySecondaryDistribution(); return true; }
            ReleaseArrow();
            distributionNavigation = true;
            distributionCursor = selected.kind == RowKind.Slot && distributionEligible.Contains(selected.place + 1)
                ? selected.place + 1 : distributionEligible[0];
            RefreshSecondaryDistribution();
            ScrollDistributionCursor();
            menu.RefreshCredits();
            return true;
        }

        void ScrollDistributionCursor()
        {
            var row = rows.FirstOrDefault(r => r.kind == RowKind.Slot && r.type == 1 && r.place + 1 == distributionCursor);
            if (row?.element?.panel != null && !float.IsNaN(row.element.layout.height)) list.ScrollTo(row.element);
        }

        bool MoveDistributionCursor(int dir, bool wrap)
        {
            if (!DistributionNavigation || distributionEligible.Length == 0) return false;
            int index = Math.Max(0, Array.IndexOf(distributionEligible, distributionCursor));
            int next = index + dir;
            if (wrap) next = (next + distributionEligible.Length) % distributionEligible.Length;
            else next = Mathf.Clamp(next, 0, distributionEligible.Length - 1);
            distributionCursor = distributionEligible[next];
            RefreshSecondaryDistribution();
            ScrollDistributionCursor();
            return true;
        }

        bool CancelDistributionNavigation()
        {
            if (!DistributionNavigation) return false;
            distributionNavigation = false;
            RefreshSecondaryDistribution();
            menu.RefreshCredits();
            return true;
        }

        // CLAUDE.md "Row actions": keep proportional columns readable on narrow screens and in longer translations.
        void FitRowActionMinimum()
        {
            bool equipment = rowActions.ClassListContains("row-actions--equipment");
            bool blueprint = rowActions.ClassListContains("row-actions--blueprint");
            if (!equipment && !blueprint)
            {
                rowActions.style.minWidth = StyleKeyword.Null;
                actionButton.style.minWidth = StyleKeyword.Null;
                return;
            }
            if (actionButton.panel == null) return;
            float textWidth = 0f;
            foreach (int id in new[] { 281, 282, 283 })
                textWidth = Mathf.Max(textWidth, actionButton.MeasureTextSize(Localization.Get(id).UiCaps(), 0f,
                    VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined).x);
            var style = actionButton.resolvedStyle;
            float minimum = Mathf.Ceil(textWidth + style.borderLeftWidth + style.borderRightWidth + style.fontSize * 0.7f);
            if (!(minimum > 0f) || float.IsNaN(minimum)) return;
            actionButton.style.minWidth = minimum;
            rowMove.style.minWidth = minimum;
            rowActions.style.minWidth = rowActions.ClassListContains("row-actions--reorder") ? minimum * 2f + 6f : minimum;
        }
        /// <summary>Remake (a player's feedback 2026-11-03: the Mount / Demount buttons "way off to the right of the slots"):
        /// the selected row's actions in a row of their own right under it in the list, as the original lists "Actions" (278)
        /// with Sell this item (279) and Demount (282) under a selected slot (HangarList::fillBuyList 0x14348c, drawn as
        /// style-7 buttons at the rows' place by HangarWindow::render). A ship's stay under its view (UpdatePreview).</summary>
        void PlaceRowActions()
        {
            bool Shown(Button b) => b != null && b.parent == rowActions && !b.ClassListContains("detail-action--hidden");
            var e = selected?.element;
            rowActions.RemoveFromHierarchy();
            rowMove.RemoveFromHierarchy();
            rowQty.RemoveFromHierarchy();
            rowActionsHost?.RemoveFromClassList("list-row--actions");
            rowActionsHost = null;
            rowActions.RemoveFromClassList("row-actions--inline");
            rowActions.RemoveFromClassList("row-actions--blueprint");
            rowActions.RemoveFromClassList("row-actions--equipment");
            rowActions.RemoveFromClassList("row-actions--reorder");
            if (!IsOpen || (!Shown(actionButton) && !Shown(actionButton2)) || e?.parent == null || !list.contentContainer.Contains(e)) return;
            // CLAUDE.md "Row actions": full-height actions; stacked slot arrows or a separate amount before the action.
            bool mounted = selected.kind == RowKind.Slot && selected.equipment >= 0, hold = selected.kind == RowKind.CargoItem;
            if (mounted || hold || selected.kind == RowKind.StoredShip)
            {
                rowActions.AddToClassList("row-actions--inline");
                rowActions.AddToClassList("row-actions--equipment");
                rowActions.RemoveFromClassList("row-actions--mounted");
                if (mounted || hold) actionButton2?.AddToClassList("detail-action--hidden");   // MOVE: the arrows (X still moves it to the next slot)
                if (hold)
                {
                    rowQty.text = $"{hangar.CargoOf(selected.item)}t";
                    e.Add(rowQty);
                }
                else if (mounted && hangar.NextSlot(selected.equipment) >= 0)
                {
                    rowActions.AddToClassList("row-actions--reorder");
                    rowActions.Insert(0, rowMove);
                }
                e.Add(rowActions);
                if (mounted || hold) e.AddToClassList("list-row--actions");   // keep the stored ship price visible
                rowActionsHost = e;
                return;
            }
            // Keep Edit in the row's flow: it reserves its width and fills the same action height as Demount.
            if (selected.kind == RowKind.Blueprint)
            {
                rowActions.AddToClassList("row-actions--blueprint");
                rowActions.RemoveFromClassList("row-actions--mounted");
                e.Add(rowActions);
                rowActionsHost = e;
                return;
            }
            e.parent.Insert(e.parent.IndexOf(e) + 1, rowActions);
            rowActions.EnableInClassList("row-actions--mounted", e.ClassListContains("list-row--mounted"));
            // The buttons in view too when the row is at the list's bottom edge.
            list.schedule.Execute(() =>
            {
                if (rowActions.panel != null && list.contentContainer.Contains(rowActions) && !float.IsNaN(rowActions.layout.height))
                    list.ScrollTo(rowActions);
            });
        }
        void FillDetails()
        {
            var db = level.Database;
            detailStats.Clear();
            detailText.text = "";
            ItemInfo.FillModLines(detailMods, null);
            UpdatePreview();
            details.style.visibility = selected == null ? Visibility.Hidden : Visibility.Visible;
            tradeBox.AddToClassList("trade-box--hidden");
            actionButton.AddToClassList("detail-action--hidden");
            actionButton.RemoveFromClassList("detail-action--disabled");
            actionButton2?.AddToClassList("detail-action--hidden");
            actionButton2?.RemoveFromClassList("detail-action--move");
            // Remake: the trade arrows back in place (an ingredient moves ADD under the blueprint's amount, hides the left one).
            sellButton.style.display = DisplayStyle.Flex;
            if (sellButton.parent != sellHome) sellHome.Insert(Mathf.Min(sellHomeIndex, sellHome.childCount), sellButton);
            if (buyButton.parent != buyHome) buyHome.Insert(Mathf.Min(buyHomeIndex, buyHome.childCount), buyButton);
            buyButton.RemoveFromClassList("trade-arrow--under");
            sellLabel.text = Localization.Extra("shopSell", "SELL").UiCaps();
            tradeBox.RemoveFromClassList("trade-box--ingredient");
            if (selected == null) return;
            string T(int id) => Localization.Get(id);
            if (selected.kind == RowKind.MarketAction)
            {
                if (selected.ship >= 0) detailIcon.style.backgroundImage = new StyleBackground(ItemInfo.ShipIcon(selected.ship));
                else detailIcon.style.backgroundImage = StyleKeyword.None;
                detailName.text = selected.marketLabel;
                detailSub.text = "";
                ShowAction(selected.marketLabel, true);
                return;
            }
            if (selected.kind == RowKind.VipCard) { ShowVipDetails(); return; }   // remake: the Kaamo Club VIP Card

            int item = selected.kind == RowKind.Slot && selected.equipment >= 0 ? Session.Equipment[selected.equipment].item : selected.item;
            if (item >= 0 && tab == Tab.Blueprints)
            {
                ShowBlueprintDetails(item);
                return;
            }
            if (item >= 0)
            {
                var it = db.Item(item);
                detailIcon.style.backgroundImage = new StyleBackground(ItemInfo.ItemIcon(item));
                detailName.text = ItemInfo.TaggedItemName(item);
                detailSub.text = $"{ItemInfo.Category(it)}  ·  {T(133)} {it.techLevel}";
                foreach (var (label, value) in ItemInfo.ItemStats(it)) AddStat(label, value);
                detailText.text = ItemInfo.ItemText(db, it, hangar.SystemIndex);
                // Remake (players' request): where it was last for sale, when this shop has none (Session.StockSeen).
                int seen = Session.StockSeenAt(item);
                if (seen >= 0 && seen != hangar.Station && hangar.StockOf(item) <= 0 && db.Stations.Find(st => st.index == seen) is StationData seenAt)
                    detailText.text += "\n\n" + Localization.Extra("itemLastSeen", "Last seen for sale: {0} ({1})")
                        .Replace("{0}", seenAt.name).Replace("{1}", seenAt.systemName);

                if (selected.kind == RowKind.ShopItem)
                {
                    tradeBox.RemoveFromClassList("trade-box--hidden");
                    tradeStockLabel.text = (hangar.TransferTo != null ? hangar.TransferTo.name : T(136)).UiCaps();   // remake: a crew hold's owner
                    tradeCargoLabel.text = (Crew.CargoPartner != null ? Crew.CargoPartner.name : T(183)).UiCaps();   // remake: another crew hold
                    bool store = hangar.Storage;
                    sellLabel.text = "‹ " + (store ? Localization.Extra("shopStore", "STORE").OgCase() : Localization.Extra("shopSell", "SELL").OgCase());
                    buyLabel.text = (store ? Localization.Extra("shopTake", "TAKE").OgCase() : Localization.Extra("shopBuy", "BUY").OgCase()) + " ›";
                    int stock = hangar.StockOf(item), cargo = hangar.CargoOf(item), price = hangar.BuyPriceOf(item);
                    tradeStock.text = $"{stock} t";
                    tradeCargo.text = $"{cargo} t";
                    // Remake: the hold's amount leaves out what is mounted (a launcher's remaining missiles): shown under it.
                    int mounted = hangar.MountedOf(item);
                    if (PlayerMarketplace)
                    {
                        store = PlayerStorageTab;
                        if (store) { tradeStockLabel.text = "STORAGE"; tradeCargoLabel.text = "CARGO"; }
                        stock = selected.stationUnits;
                        tradeStock.text = $"{stock} t";
                        sellLabel.text = store ? "‹ DEPOSIT" : selected.ownListing ? "‹ CANCEL" : "‹ LIST";
                        buyLabel.text = store ? "WITHDRAW ›" : "BUY ›";
                        int storeLimit = store ? PlayerStorageTransferLimit(-1) : 0;
                        int takeLimit = store ? PlayerStorageTransferLimit(1) : 0;
                        sellButton.EnableInClassList("trade-arrow--disabled", store ? storeLimit <= 0 :
                            !selected.ownListing && (cargo <= 0 || !Hangar.IsSaleable(item) || playerMarket?.canListGoods != true));
                        buyButton.EnableInClassList("trade-arrow--disabled", store ? takeLimit <= 0 : selected.ownListing || stock <= 0);
                        if (store && (takeLimit > 0 || storeLimit > 0))
                        {
                            ShowAction(takeLimit > 0 ? $"WITHDRAW {takeLimit:N0}" : $"DEPOSIT {storeLimit:N0}", true);
                            if (takeLimit > 0 && storeLimit > 0 && actionButton2 != null)
                            {
                                SetActionText(actionButton2, $"DEPOSIT {storeLimit:N0}");
                                actionButton2.RemoveFromClassList("detail-action--hidden");
                            }
                        }
                        tradePrice.text = !store && selected.listingPrice > 0 ? ItemInfo.Credits(selected.listingPrice) : "";
                        tradePrice.EnableInClassList("trade-price--expensive", !selected.ownListing && selected.listingPrice > Session.Credits);
                        if (tradeMounted != null) tradeMounted.style.display = DisplayStyle.None;
                        return;
                    }
                    if (tradeMounted != null)
                    {
                        tradeMounted.text = mounted > 0 ? MountedNote(mounted) : "";
                        tradeMounted.style.display = mounted > 0 ? DisplayStyle.Flex : DisplayStyle.None;   // Modified: under the price, only when there is one
                    }
                    string economyInfo = GoF2Remake.Multiplayer.NetStock.EconomyInfo(hangar.Station, item);
                    bool dynamicMarket = !store && GameHooks.NpcMarketPrice?.Invoke(hangar.Station, item, 1, true) != null;
                    tradePrice.text = store ? "" : economyInfo.Length > 0 ? economyInfo : dynamicMarket
                        ? $"Buy {ItemInfo.Credits(price)} / Sell {ItemInfo.Credits(hangar.SellPriceOf(item))}"
                        : ItemInfo.Credits(price);
                    tradePrice.EnableInClassList("trade-price--expensive", !store && price > Session.Credits);
                    sellButton.EnableInClassList("trade-arrow--disabled", cargo <= 0);
                    buyButton.EnableInClassList("trade-arrow--disabled", stock <= 0);
                    // Remake (players' request, the "Sell All" thread): under a commodity, every commodity in the hold at once.
                    if (actionButton2 != null && it.TypeId > 3 && hangar.HasCommoditiesToSell())
                    {
                        SetActionText(actionButton2, store ? Localization.Extra("shopStoreAllCargo", "STORE ALL CARGO").OgCase()
                                                           : Localization.Extra("shopSellAllCargo", "SELL ALL CARGO").OgCase());
                        actionButton2.RemoveFromClassList("detail-action--hidden");
                    }
                }
                else if (selected.kind == RowKind.Slot)
                {
                    bool builtInItem = selected.equipment >= 0 && Session.Equipment[selected.equipment].builtIn &&
                        Hangar.IntegratedItemDefault(db, Session.ShipIndex, Session.Equipment[selected.equipment]) != null;
                    if (builtInItem) ShowAction(Localization.Extra("shopReplaceIntegratedItem", "Replace").UiCaps(), hangar.IntegratedItemReplacements(selected.equipment).Length > 0);
                    else ShowAction(T(282).UiCaps(), !(selected.equipment >= 0 && Session.Equipment[selected.equipment].builtIn));
                    // Remake (players' feedback): MOVE to the next slot of its type, for a type with more than one slot.
                    if (actionButton2 != null && selected.equipment >= 0 && hangar.NextSlot(selected.equipment) >= 0)
                    {
                        SetActionText(actionButton2, Localization.Extra("shopMoveSlot", "MOVE").OgCase());
                        actionButton2.RemoveFromClassList("detail-action--hidden");
                        actionButton2.AddToClassList("detail-action--move");
                    }
                }
                else if (selected.kind == RowKind.CargoItem)
                {
                    var r = hangar.CanMount(item, out _);
                    // Modified: a jump drive on a ship with one built in stays pressable: it says why (HangarWindowActions).
                    bool driveBuiltIn = r == Hangar.Result.NotMountable && GalaxyMap.IsKhadorDrive(item) && GalaxyMap.HasIntegratedDrive(Session.ShipIndex);
                    bool noHardpoint = r == Hangar.Result.NotMountable && hangar.NoMountTakes(item);   // says why too
                    ShowAction(T(281).UiCaps(), r == Hangar.Result.Ok || r == Hangar.Result.Swap || driveBuiltIn || noHardpoint);
                }
            }
            else if (selected.ship >= 0)
            {
                var s = db.Ship(selected.ship);
                detailIcon.style.backgroundImage = new StyleBackground(ItemInfo.ShipIcon(selected.ship));
                detailName.text = ItemInfo.TaggedShipName(selected.ship);
                detailSub.text = ItemInfo.ShipRaceText(selected.ship);
                var hullMods = selected.kind == RowKind.OwnShip ? Session.ShipMods
                    : selected.kind == RowKind.ShopShip ? hangar.Stock.ModsOf(selected.ship)
                    : selected.kind == RowKind.StoredShip ? KaamoClub.Ships[selected.equipment].mods : null;
                // Remake (#62): a dealer or stored hull compared with the ship flown (the original's arrows, its item window only).
                var current = selected.kind == RowKind.OwnShip ? null : db.Ship(Session.ShipIndex);
                if (s != null)
                    foreach (var (label, value, compare) in ItemInfo.ShipStatsCompared(s, hangar.ShipPrice(selected.ship), hullMods, current, Session.ShipMods))
                        AddStat(label, value, compare);
                detailText.text = GameNames.ShipDescription(selected.ship);
                // Remake (players' request): where a dealer last had this hull, when this one has none (Session.StockSeen).
                int shipSeen = Session.ShipSeenAt(selected.ship);
                if (shipSeen >= 0 && shipSeen != hangar.Station && !hangar.Stock.ships.Contains(selected.ship) && db.Stations.Find(st => st.index == shipSeen) is StationData shipAt)
                    detailText.text += "\n\n" + Localization.Extra("itemLastSeen", "Last seen for sale: {0} ({1})").Replace("{0}", shipAt.name).Replace("{1}", shipAt.systemName);
                if (selected.kind == RowKind.OwnShip) ItemInfo.FillModLines(detailMods, Session.ShipMods);
                if (selected.kind == RowKind.ShopShip)
                {
                    if (PlayerMarketplace)
                    {
                        ShowAction(selected.ownListing ? "CANCEL LISTING" : $"BUY   {ItemInfo.Credits(selected.listingPrice)}", true);
                        return;
                    }
                    int delta = hangar.BuyShipPrice(selected.ship) - hangar.CurrentShipTradeValue;
                    ShowAction($"{Localization.Extra("shopBuy", "BUY").UiCaps()}   {ItemInfo.Credits(delta)}", true);
                    ItemInfo.FillModLines(detailMods, hangar.Stock.ModsOf(selected.ship));   // a traded-in hull's mods
                }
                else if (selected.kind == RowKind.StoredShip)
                {
                    // Row buttons 1 "Use" (332) and 10 "Sell" (330).
                    ShowAction(T(332).UiCaps(), Session.DeathLoaner || selected.ship != Session.ShipIndex);
                    if (actionButton2 != null)
                    {
                        SetActionText(actionButton2, $"{T(330).UiCaps()}   {ItemInfo.Credits(hangar.StoredPrice(selected.equipment))}");
                        actionButton2.RemoveFromClassList("detail-action--hidden");
                    }
                    ItemInfo.FillModLines(detailMods, KaamoClub.Ships[selected.equipment].mods);
                    ItemInfo.AddEquipmentLines(detailMods, KaamoClub.Ships[selected.equipment].equipment);
                }
            }
            else
            {
                // Empty slot. Modified: nothing in the details panel (it repeated the row's "Empty slot" and type over an
                // empty Description heading): the panel is hidden, as with nothing selected.
                detailIcon.style.backgroundImage = StyleKeyword.None;
                detailName.text = "";
                detailSub.text = "";
                details.style.visibility = Visibility.Hidden;
            }
            detailScroll.scrollOffset = Vector2.zero;
            if (selected.item >= 0) Session.SeenItems.Add(selected.item);   // the original marks inspected items
        }
        void ShowBlueprintDetails(int item)
        {
            var db = level.Database;
            string T(int id) => Localization.Get(id);
            var it = db.Item(item);
            detailIcon.style.backgroundImage = new StyleBackground(ItemInfo.ItemIcon(item));
            detailName.text = ItemInfo.TaggedItemName(item);
            int bpShip = Modding.ModBlueprints.ShipOf(item);
            if (bpShip >= 0 && db.Ship(bpShip) is ShipData ship)
            {
                // Remake mods: a ship blueprint shows the ship it builds.
                detailSub.text = $"{Localization.Extra("bpShipBlueprint", "Ship blueprint")}  ·  {ItemInfo.ShipRaceText(bpShip)}";
                foreach (var (label, value) in ItemInfo.ShipStats(ship, ship.price)) AddStat(label, value);
                detailText.text = GameNames.ShipDescription(bpShip);
                var bp = Modding.ModBlueprints.Of(item);
                if (bp != null && bp.requiresShip >= 0)
                    detailText.text += "\n\n" + string.Format(Localization.Extra("bpRebuilds", "Rebuilds your {0}: build it while flying one."), GameNames.Ship(bp.requiresShip));
            }
            else
            {
                detailSub.text = $"{ItemInfo.Category(it)}  ·  {T(133)} {it.techLevel}";
                foreach (var (label, value) in ItemInfo.ItemStats(it)) AddStat(label, value);
                detailText.text = ItemInfo.ItemText(db, it, hangar.SystemIndex);
            }
            switch (selected.kind)
            {
                case RowKind.Blueprint:
                    ShowAction(T(283).UiCaps(), true);   // Edit
                    break;
                case RowKind.Autocomplete:
                case RowKind.ShopLink:
                case RowKind.Complete:
                    // Remake: the product's details, no second button: the list's button is the action (Enter / A do it).
                    break;
                case RowKind.Ingredient:
                {
                    // Trade mode: the hold (183 "Ship") on the left, the blueprint (271) on the right; right arrow = add.
                    var st = Blueprints.State(db, editing);
                    int total = Blueprints.Total(db, editing, selected.type);
                    int invested = Blueprints.Invested(db, st, selected.type) + Pending(item);
                    int cargo = hangar.BlueprintSupply(item);   // remake: at the owned club the storage's too
                    tradeBox.RemoveFromClassList("trade-box--hidden");
                    tradeStockLabel.text = (hangar.Storage ? T(183) + " + " + T(186) : T(183)).UiCaps();
                    tradeCargoLabel.text = T(271).UiCaps();
                    // Remake (PR #166): laid out like the shop: the hold, TAKE, ADD, the blueprint. TAKE gives back units
                    // waiting to be shipped, or at the production station the player's own (Blueprints.Withdrawable: never
                    // the story's pre-invested goods).
                    tradeBox.AddToClassList("trade-box--ingredient");
                    sellLabel.text = "‹ " + Localization.Extra("shopTake", "TAKE").UiCaps();
                    buyLabel.text = Localization.Extra("bpAdd", "ADD").UiCaps() + " ›";
                    tradeStock.text = $"{cargo} t";
                    tradeCargo.text = $"{invested} / {total} t";
                    tradePrice.text = "";
                    if (tradeMounted != null) tradeMounted.style.display = DisplayStyle.None;   // Modified: no mounted count here
                    sellButton.EnableInClassList("trade-arrow--disabled", TakeableUnits() <= 0 || hangar.Load >= hangar.MaxLoad);
                    buyButton.EnableInClassList("trade-arrow--disabled", cargo <= 0 || invested >= total);
                    break;
                }
            }
            detailScroll.scrollOffset = Vector2.zero;
        }
        /// <summary>Remake: the selected ingredient's units TAKE can give back: those waiting to be shipped, and at the
        /// production station the player's own invested ones (Blueprints.Withdrawable).</summary>
        int TakeableUnits()
        {
            if (selected == null || selected.kind != RowKind.Ingredient || editing < 0) return 0;
            var db = level.Database;
            var st = Blueprints.State(db, editing);
            return Pending(selected.item) + (st.station == StationIndex ? Blueprints.Withdrawable(db, st, selected.type) : 0);
        }
        /// <summary>Remake (PR #166, the original has no way back): units of the selected ingredient back into the hold, the
        /// staged ones first, then the player's own invested ones (Blueprints.Withdraw).</summary>
        bool TakeIngredient(int units)
        {
            if (selected == null || selected.kind != RowKind.Ingredient || units <= 0) { ReleaseArrow(); return false; }
            var db = level.Database;
            int free = Mathf.Max(0, hangar.MaxLoad - hangar.Load);
            int staged = Pending(selected.item);
            int n = Mathf.Min(units, Mathf.Min(free, TakeableUnits()));
            if (n <= 0) { ReleaseArrow(); return false; }
            int local = Mathf.Min(n, staged);
            if (local > 0)
            {
                if (staged == local) pendingUnits.Remove(selected.item);
                else pendingUnits[selected.item] = staged - local;
                Shop.AddToCargo(selected.item, local);
            }
            int invested = n - local;
            if (invested > 0)
            {
                if (!Blueprints.Withdraw(db, editing, selected.type, invested, StationIndex))
                {
                    ReleaseArrow();
                    Rebuild();
                    return local > 0;
                }
                Shop.AddToCargo(selected.item, invested);
            }
            Rebuild();
            return true;
        }
        int Pending(int ingredient) => pendingUnits.TryGetValue(ingredient, out int n) ? n : 0;
        bool HasPending { get { foreach (var kv in pendingUnits) if (kv.Value > 0) return true; return false; } }
        int StationIndex => level.Station != null ? level.Station.index : Session.StationIndex;
        /// <summary>Item::transactionBlueprint: units from the hold into the blueprint. The first unit of an unstarted
        /// blueprint asks 212 "Start production at this station?" (528 for 210 / 223 without gate routes). Remake (PR #166):
        /// at the production station (or starting it here) they go in at once, as the player's own (Blueprints.Withdraw may
        /// give them back); at another station they wait to be shipped (Commit, 288).</summary>
        bool AddIngredient(int units)
        {
            var db = level.Database;
            int item = selected.item;
            if (Blueprints.IsRestricted(editing)) { ReleaseArrow(); menu.ShowToast(Localization.Extra("bpRestricted", "This blueprint is unavailable in this multiplayer session.")); return false; }
            // Remake mods: a skin's blueprint ("requiresShip") is only built while flying that ship.
            string refusal = Modding.ModBlueprints.RequiresShipRefusal(editing);
            if (refusal != null) { ReleaseArrow(); menu.ShowToast(refusal); return false; }
            var st = Blueprints.State(db, editing);
            if (Blueprints.IsEmpty(st) && !startConfirmed && !HasPending)
            {
                ReleaseArrow();
                if (!Blueprints.CanStartIn(db, editing, StationIndex)) { menu.ShowToast(Localization.Get(528)); return false; }
                menu.ShowDialog(Localization.Get(212), () =>   // Start production here?
                {
                    startConfirmed = true;
                    if (IsOpen && selected != null && selected.kind == RowKind.Ingredient) Trade(1);
                });
                return false;
            }
            int moved = 0;
            for (int n = 0; n < units; n++)
            {
                int left = st.remaining[selected.type] - Pending(item);
                if (left <= 0 || !hangar.TakeForBlueprint(item)) break;
                if (st.station < 0 || st.station == StationIndex)
                    Blueprints.Invest(db, editing, item, 1, StationIndex, true);
                else
                    pendingUnits[item] = Pending(item) + 1;
                moved++;
            }
            if (moved == 0) { ReleaseArrow(); return false; }
            Rebuild();
            return true;
        }
        /// <summary>setSellMode(false): the pending units go into the blueprint; at another station than the production
        /// station for 200 $ per unit (288), volatile goods never (289). A refusal (289, too little money) or No takes them
        /// back to the hold, so the next tab switch or Back doesn't ask again. Remake (PR #166): a full blueprint waits for
        /// Complete.</summary>
        void Commit(System.Action after)
        {
            var db = level.Database;
            if (editing >= 0 && Blueprints.IsRestricted(editing)) { Revert(); after?.Invoke(); return; }
            if (!HasPending || editing < 0) { after?.Invoke(); return; }
            var st = Blueprints.State(db, editing);
            int units = 0;
            bool volatileGoods = false;
            foreach (var kv in pendingUnits)
            {
                units += kv.Value;
                if (kv.Value > 0 && Blueprints.IsVolatile(kv.Key)) volatileGoods = true;
            }
            bool elsewhere = !Blueprints.IsEmpty(st) && st.station >= 0 && st.station != StationIndex;
            if (elsewhere && volatileGoods)
            {
                Revert();
                menu.ShowDialog(Localization.Get(289), null, true);
                return;
            }
            if (elsewhere)
            {
                int cost = Blueprints.ShippingPerUnit * units;
                string where = db.Stations.Find(s => s.index == st.station)?.name ?? "";
                menu.ShowChoice(Localization.Get(288).Replace("#S", where).Replace("#C", ItemInfo.Credits(cost)),
                    Localization.Get(134), Localization.Get(135),
                    () =>
                    {
                        if (cost > Session.Credits)
                        {
                            Revert();
                            menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(cost - Session.Credits)));
                            return;
                        }
                        Session.Credits -= cost;
                        Apply();
                        after?.Invoke();
                    },
                    () =>
                    {
                        Revert();   // No: the staged units back to the hold, and on (the tab, Back, closing)
                        after?.Invoke();
                    });
                return;
            }
            Apply();
            after?.Invoke();
        }
        void Apply()
        {
            if (editing >= 0 && Blueprints.IsRestricted(editing)) { Revert(); return; }
            var db = level.Database;
            foreach (var kv in pendingUnits)
                if (kv.Value > 0) Blueprints.Invest(db, editing, kv.Key, kv.Value, StationIndex, true);
            pendingUnits.Clear();
            startConfirmed = false;
            Rebuild();
        }
        void Revert()
        {
            foreach (var kv in pendingUnits) hangar.ReturnFromBlueprint(kv.Key, kv.Value);
            pendingUnits.Clear();
            startConfirmed = false;
            Rebuild();
        }
        /// <summary>A completed run: 211 to the hold or 210 waiting at the production station. Remake (PR #166): the view stays
        /// on the blueprint for another run (it went to the Shop tab / the blueprint list). Remake (a player's suggestion): a
        /// run made at its production station whose product has a free slot (Hangar.OffersMountAfterBuild) asks 211 +
        /// "Mount it now?"; Yes mounts it (208) and shows the Ship tab, No leaves it in the hold.</summary>
        void Finish()
        {
            var db = level.Database;
            int product = editing;
            if (Blueprints.IsRestricted(product)) { menu.ShowToast(Localization.Extra("bpRestricted", "This blueprint is unavailable in this multiplayer session.")); return; }
            int station = Blueprints.State(db, product).station;
            bool here = Blueprints.Produce(db, product, StationIndex);
            hangar = new Hangar(db, level.Stock);   // the new product needs its price
            string name = ItemInfo.ItemName(product);
            if (here && Modding.ModBlueprints.ShipOf(product) >= 0)
            {
                // Remake mods: a ship blueprint's ship, taken here like a bought ship.
                string text = hangar.DeliverBuiltShips();
                level.ReplacePlayerShip(Session.ShipIndex);
                hangar = new Hangar(db, level.Stock);
                menu.ShowDialog(text ?? Localization.Get(211).Replace("#N", name), null, true);
                editing = -1;
                SetTab(Tab.Ship);
                return;
            }
            Rebuild();
            if (!here)
            {
                string where = db.Stations.Find(s => s.index == station)?.name ?? "";
                menu.ShowDialog(Localization.Get(210).Replace("#N", name).Replace("#S", where), null, true);
                return;
            }
            string done = Localization.Get(211).Replace("#N", name);
            if (hangar.OffersMountAfterBuild(product))
                menu.ShowChoice(done + "\n\n" + Localization.Extra("blueprintMountAsk", "Mount it now?"),
                                Localization.Get(134), Localization.Get(135), () =>
                {
                    if (!hangar.Mount(product)) return;
                    menu.PlayClip(menu.shopMount);
                    menu.ShowToast(Localization.Get(208).Replace("#N", name));
                    SetTab(Tab.Ship);
                }, null);
            else menu.ShowDialog(done, null, true);
        }
        /// <summary>Autocomplete (button 23): 195 "Autocomplete blueprint for #C?"; an empty blueprint takes this station.</summary>
        void AskAutocomplete()
        {
            var db = level.Database;
            if (editing < 0 || db.Item(editing) == null || Blueprints.IsRestricted(editing) || !Blueprints.CanAutocomplete(editing)) return;   // only in the ingredients view
            string refusal = Modding.ModBlueprints.RequiresShipRefusal(editing);
            if (refusal != null) { menu.ShowToast(refusal); return; }
            int price = Blueprints.AutoCompletePrice(db, editing);
            if (price > Session.Credits) { menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(price - Session.Credits))); return; }
            if (!Blueprints.CanStartIn(db, editing, StationIndex) && Blueprints.IsEmpty(Blueprints.State(db, editing)))
            { menu.ShowToast(Localization.Get(528)); return; }
            menu.ShowDialog(Localization.Get(195).Replace("#C", ItemInfo.Credits(price)), () =>
            {
                Revert();
                var st = Blueprints.State(db, editing);
                if (Blueprints.IsEmpty(st) || st.station < 0) st.station = StationIndex;
                for (int k = 0; k < st.remaining.Count; k++) st.remaining[k] = 0;   // BluePrint::complete
                Session.Credits -= price;
                Finish();
            });
        }
        /// <summary>Remake: a button's text, kept whole for FitActions.</summary>
        void SetActionText(Button b, string text)
        {
            b.userData = text;
            b.text = text;
            FitActions();
        }
        /// <summary>Remake: the buttons under a ship's view fit their text, centred; one wider than the view's column breaks
        /// before its last word (the price), so only the amount goes to a second line.</summary>
        void FitActions()
        {
            foreach (var b in new[] { actionButton, actionButton2 })
            {
                if (b == null || !(b.userData is string full)) continue;
                string shown = full;
                float avail = previewSide.resolvedStyle.width;
                if (b.parent == actionArea && !float.IsNaN(avail) && avail > 0f)
                {
                    var size = b.MeasureTextSize(full, 0f, VisualElement.MeasureMode.Undefined, 0f, VisualElement.MeasureMode.Undefined);
                    var st = b.resolvedStyle;
                    float frame = st.paddingLeft + st.paddingRight + st.borderLeftWidth + st.borderRightWidth;
                    int cut = full.TrimEnd().LastIndexOf(' ');
                    if (size.x + frame > avail && cut > 0) shown = full.Substring(0, cut).TrimEnd() + "\n" + full.Substring(cut + 1).Trim();
                }
                if (b.text != shown) b.text = shown;
            }
        }
        void ShowAction(string text, bool enabled)
        {
            SetActionText(actionButton, text);
            actionButton.RemoveFromClassList("detail-action--hidden");
            actionButton.EnableInClassList("detail-action--disabled", !enabled);
        }
        /// <summary>A stat row; 'compare' -1 / 1 / 0 adds the worse / better / equal arrow (ItemInfo.ShipStatsCompared), 2 none.</summary>
        void AddStat(string label, string value, int compare = 2)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("stat-row");
            var l = new Label(label) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("stat-label");
            var v = new Label(value) { pickingMode = PickingMode.Ignore };
            v.AddToClassList("stat-value");
            v.AddToClassList("gof-semibold");
            row.Add(l);
            if (compare != 2)
            {
                var right = new VisualElement { pickingMode = PickingMode.Ignore };
                right.AddToClassList("stat-compare");
                var a = new VisualElement { pickingMode = PickingMode.Ignore };
                a.AddToClassList("stat-arrow");
                var tex = GoF2Remake.Data.OriginalTextures.Image("GoF2Hud/" + (compare < 0 ? "compare_worse" : compare > 0 ? "compare_better" : "compare_equal"));
                if (tex != null) a.style.backgroundImage = new StyleBackground(tex);
                right.Add(v);
                right.Add(a);
                row.Add(right);
            }
            else row.Add(v);
            detailStats.Add(row);
        }
        /// <summary>The Shop tab in a session: when the next shipment is expected (the shared stock's re-roll) and, while one
        /// of them is short, the rare goods' next one (NetStock.RestockLeft). An estimate, like a delivery's: the shipments
        /// really come a little early or late (NetStock.Shipment), so it shows "~N min", "soon" in the last 90 s and "any
        /// moment" once the scheduled time has passed; written only when the text changes.</summary>
        void UpdateRestock()
        {
            float reset = -1f, rare = -1f;
            bool show = IsOpen && tab == Tab.Shop && !hangar.Storage
                        && GoF2Remake.Multiplayer.NetStock.RestockLeft(hangar.Station, out reset, out rare);
            if (show != restockVisible)
            {
                restockVisible = show;
                restockLabel.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            }
            if (!show) return;
            string text = $"{Localization.Extra("hangarShipment", "Next shipment").UiCaps()}  {Eta(reset)}";
            if (rare >= 0f) text += $"   {Localization.Extra("hangarRareRestock", "Rare goods").UiCaps()}  {Eta(rare)}";
            if (restockLabel.text != text) restockLabel.text = text;
        }
        /// <summary>A shipment's estimate from its scheduled seconds.</summary>
        static string Eta(float seconds)
        {
            if (seconds <= 0f) return Localization.Extra("hangarEtaDue", "any moment").UiCaps();
            if (seconds <= 90f) return Localization.Extra("hangarEtaSoon", "soon").UiCaps();
            return string.Format(Localization.Extra("hangarEtaMinutes", "~{0} min"), Mathf.CeilToInt(seconds / 60f)).UiCaps();
        }
        void UpdateFooter()
        {
            UpdateRestock();
            cargoLabel.text = $"{(Crew.CargoPartner != null ? Crew.CargoPartner.name : Localization.Get(184)).UiCaps()}  {hangar.Load} / {hangar.MaxLoad} t";
            cargoLabel.EnableInClassList("footer-cargo--over", hangar.Overloaded);
            creditsLabel.text = ItemInfo.Credits(Session.Credits);
        }
    }
}
