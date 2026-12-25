// HangarWindowKaamoVip.cs
// HangarWindow: free Kaamo storage tools and paid VIP membership (part of the partial HangarWindow; its fields are in HangarWindow.cs).
// Remake (players' suggestion, Discord "Kaamo Club features"; KaamoClub.VipFeatures, see docs/notes/kaamo-club.md):
//   - the card itself is the Store tab's first row while it is for sale (KaamoClub.VipForSale): its perks in the details,
//     BUY asks and pays KaamoClub.VipPrice;
//   - with the cosmetic option, in the club's storage: a search box and a sort button on the header bar (F / R, the controller's
//     right / left stick press: the search opens the controller's keyboard), and the stored hulls in a Ships tab of their
//     own (key 4) between the Store and Blueprints tabs;
//   - everywhere else: a dealer's ship of a type already parked at the club carries an AT KAAMO badge with the map's house.
// Only the club's storage gets the search and the sorting: the stations' shops stay the original's.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Multiplayer;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class HangarWindow
    {
        Button tabShips, sortButton;
        VisualElement vipTools, screenRoot;
        TextField searchField;
        string search = "";
        bool searchFocused, searchRequested, hintsForVip;
        /// <summary>How the storage's lists are sorted, kept while the game runs (Sort).</summary>
        static int sortMode;
        /// <summary>The club's order, by name (A-Z), by value (highest first), by race (ships) / type (items).</summary>
        enum Sort { Default, Name, Price, Race }
        const int SortModes = 4;

        /// <summary>Free UI tools are shown in the owned club when the cosmetic option is enabled.</summary>
        public bool VipTools => IsOpen && hangar != null && hangar.Storage && hangar.TransferTo == null && KaamoClub.VipFeatures;

        /// <summary>The search box and the sort button are shown: the VIP tools on the Store or Ships tab.</summary>
        public bool SearchTab => VipTools && (tab == Tab.Shop || tab == Tab.Ships) && editing < 0;

        /// <summary>The search box has the keyboard (StationMenu leaves the hangar's keys alone meanwhile: NetChat.Keys).</summary>
        public bool Searching => searchFocused;

        void BuildVipTools(VisualElement root)
        {
            screenRoot = root;
            tabShips = new Button { focusable = false };
            tabShips.AddToClassList("hangar-tab");
            tabShips.AddToClassList("gof-semibold");
            tabShips.style.display = DisplayStyle.None;
            tabShips.clicked += () => { menu.PlayRelease(); SetTab(Tab.Ships); };
            tabShop.parent.Insert(tabShop.parent.IndexOf(tabShop) + 1, tabShips);

            vipTools = new VisualElement();
            vipTools.AddToClassList("hangar-tools");
            vipTools.style.display = DisplayStyle.None;
            searchField = new TextField { maxLength = 40 };
            searchField.AddToClassList("gof-field");
            searchField.AddToClassList("hangar-search");
            searchField.tabIndex = -1;
            // Directional navigation must stay in the Store rows. A search is entered only by a tap or the explicit SEARCH
            // action; otherwise iOS treats the controller's focus move as text entry and opens its keyboard.
            searchField.focusable = false;
            SetSearchFocus(false);
            searchField.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.button == 0) { EnableSearchEntry(); FocusSearchField(); }
            }, TrickleDown.TrickleDown);
            searchField.RegisterValueChangedCallback(e =>
            {
                string q = (e.newValue ?? "").Trim();
                if (q == search) return;
                search = q;
                if (IsOpen) Rebuild();
            });
            // The game's own keys rest while it is typed into (NetChat.SetTyping, as the multiplayer window's fields do):
            // W A S D, Q / E, the digits and Enter belong to the box then. Enter or Esc gives the keys back.
            searchField.RegisterCallback<FocusInEvent>(_ =>
            {
                if (searchRequested) SetSearchFocus(true);
                else searchField.Blur();
            });
            searchField.RegisterCallback<FocusOutEvent>(e =>
            {
                if (e.relatedTarget is VisualElement to && Inside(to, searchField)) return;
                SetSearchFocus(false);
                searchField.focusable = false;
            });
            searchField.RegisterCallback<KeyDownEvent>(e =>
            {
                if (e.keyCode != KeyCode.Return && e.keyCode != KeyCode.KeypadEnter && e.keyCode != KeyCode.Escape) return;
                e.StopPropagation();
                EndSearchEntry();
            }, TrickleDown.TrickleDown);
            TextFieldKeys.Guard(searchField);
            PhoneKeyboard.Attach(searchField);
            vipTools.Add(searchField);
            sortButton = new Button { focusable = false };
            sortButton.AddToClassList("hangar-sort");
            sortButton.AddToClassList("gof-semibold");
            sortButton.clicked += CycleSort;
            vipTools.Add(sortButton);
            // A press anywhere else in the window (a row, a tab) ends the typing: the list's rows take no focus of their own.
            root.RegisterCallback<PointerDownEvent>(e =>
            {
                if (searchRequested && !(e.target is VisualElement v && Inside(v, searchField))) EndSearchEntry();
            }, TrickleDown.TrickleDown);
            RefreshVipTexts();
        }

        static bool Inside(VisualElement v, VisualElement of)
        {
            for (var p = v; p != null; p = p.parent) if (p == of) return true;
            return false;
        }

        void EnableSearchEntry()
        {
            searchRequested = true;
            searchField.isReadOnly = false;
        }

        void EndSearchEntry()
        {
            searchField?.Blur();
            SetSearchFocus(false);
            if (searchField != null) searchField.focusable = false;
        }

        void FocusSearchField()
        {
            if (searchField == null) return;
            searchField.focusable = true;
            searchField.Focus();
        }

        void SetSearchFocus(bool on)
        {
            if (!on)
            {
                searchRequested = false;
                if (searchField != null) searchField.isReadOnly = true;
            }
            if (searchFocused == on) return;
            searchFocused = on;
            NetChat.SetTyping(on);
        }

        void RefreshVipTexts()
        {
            if (tabShips == null) return;
            tabShips.text = Localization.Get(173).UiCaps();   // "Ships"
            searchField.textEdition.placeholder = Localization.Extra("shopSearch", "Search");
            string by = (Sort)sortMode switch
            {
                Sort.Name => Localization.Extra("shopSortName", "A-Z"),
                Sort.Price => Localization.Extra("shopSortPrice", "Price"),
                Sort.Race => tab == Tab.Ships ? Localization.Extra("shopSortRace", "Race") : Localization.Extra("shopSortType", "Type"),
                _ => Localization.Extra("shopSortDefault", "Default"),
            };
            sortButton.text = string.Format(Localization.Extra("shopSortBy", "Sort: {0}"), by).OgCase();
        }

        /// <summary>The tools on the header bar: the Remake's after the tabs, the Original's between its title and its tabs
        /// (the original's tabs sit flush right). Checked on every open, like Back's place.</summary>
        void PlaceVipTools()
        {
            if (vipTools == null || closeTop == null) return;
            vipTools.RemoveFromHierarchy();
            if (Settings.OriginalUi) closeTop.Insert(closeTop.IndexOf(ogTitle) + 1, vipTools);
            else
            {
                var spacer = closeTop.Q(className: "hangar-top-spacer");
                closeTop.Insert(spacer != null && spacer.parent == closeTop ? closeTop.IndexOf(spacer) : closeTop.childCount, vipTools);
            }
        }

        /// <summary>Rebuild: the Ships tab and tools follow the free cosmetic option; without them Ships falls back to Store.</summary>
        void UpdateVipTools()
        {
            if (vipTools == null) return;
            bool on = VipTools;
            if (!on && tab == Tab.Ships) tab = Tab.Shop;
            tabShips.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            tabShips.EnableInClassList("hangar-tab--active", tab == Tab.Ships);
            bool shown = SearchTab;
            vipTools.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            if (!shown && searchFocused) searchField.Blur();
            tabShip.tooltip = "1";
            tabShop.tooltip = "2";
            tabShips.tooltip = "3";
            tabBlueprints.tooltip = HasFourthTab ? "4" : "3";
            tabStorage.tooltip = "3";
            RefreshVipTexts();
        }

        /// <summary>Open: the search starts empty; the sort stays.</summary>
        void ResetVipTools()
        {
            EndSearchEntry();
            search = "";
            searchField?.SetValueWithoutNotify("");
            PlaceVipTools();
        }

        /// <summary>F / the controller's right stick press: into the search box (with a controller its keyboard opens over the
        /// screen, PadKeyboard). Focused a frame later, so the F itself isn't typed into it.</summary>
        public void FocusSearch(bool pad)
        {
            if (!SearchTab) return;
            menu.PlayPush();
            EnableSearchEntry();
            if (pad) { searchField.focusable = true; PadKeyboard.Open(screenRoot, searchField); return; }
            searchField.schedule.Execute(() => { if (SearchTab && searchRequested) FocusSearchField(); });
        }

        /// <summary>The sort button / R / the controller's left stick press: the next order.</summary>
        public void CycleSort()
        {
            if (!SearchTab) return;
            menu.PlayPush();
            sortMode = (sortMode + 1) % SortModes;
            RefreshVipTexts();
            Rebuild();
        }

        /// <summary>The tabs in the order Q / E (LB / RB) walk them: the Ships tab after the Store while the free UI tools are on.</summary>
        public static Tab[] VisibleTabOrder(bool extraShips) => extraShips
            ? new[] { Tab.Ship, Tab.Shop, Tab.Ships, Tab.Blueprints }
            : new[] { Tab.Ship, Tab.Shop, Tab.Blueprints };

        Tab[] CurrentTabOrder() => HasPlayerStorage ? new[] { Tab.Ship, Tab.Shop, Tab.Storage, Tab.Blueprints } : VisibleTabOrder(VipTools);

        /// <summary>Numeric shortcuts follow visible order; the ordinary three-tab layout keeps 1/2/3.</summary>
        public void SelectTabNumber(int number)
        {
            var order = CurrentTabOrder();
            if (number >= 1 && number <= order.Length) SetTab(order[number - 1]);
        }

        Tab StepTab(int step)
        {
            var order = CurrentTabOrder();
            int i = Array.IndexOf(order, tab);
            if (i < 0) i = 1;
            return order[(i + step + order.Length) % order.Length];
        }

        // ---- search and sorting (the club's storage only) -------------------------------------------------------

        static StringComparer NameOrder => StringComparer.Create(CultureInfo.CurrentCulture, true);

        bool Matches(params string[] texts)
        {
            if (!VipTools || search.Length == 0) return true;
            var cmp = CultureInfo.CurrentCulture.CompareInfo;
            foreach (var t in texts)
                if (!string.IsNullOrEmpty(t) && cmp.IndexOf(t, search, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0) return true;
            return false;
        }

        bool ItemMatches(int item) => Matches(ItemInfo.ItemName(item), ItemInfo.Category(level.Database.Item(item)), GameNames.ItemTag(item));

        bool ShipMatches(int ship) => Matches(ItemInfo.ShipName(ship), ItemInfo.ShipRaceText(ship), GameNames.ShipTag(ship));

        /// <summary>An item's worth for the Price order: the middle of its price range (the storage shows no prices).</summary>
        long ItemValue(int item)
        {
            var it = level.Database.Item(item);
            return it == null ? 0 : ((long)it.minPrice + it.maxPrice) / 2;
        }

        /// <summary>One type's storage items in the chosen order (the club's own order without the card or by default).</summary>
        List<int> SortItems(IEnumerable<int> items)
        {
            if (!VipTools) return items.ToList();
            var names = NameOrder;
            switch ((Sort)sortMode)
            {
                case Sort.Name: return items.OrderBy(ItemInfo.ItemName, names).ToList();
                case Sort.Price: return items.OrderByDescending(ItemValue).ThenBy(ItemInfo.ItemName, names).ToList();
                case Sort.Race:
                    return items.OrderBy(i => ItemInfo.Category(level.Database.Item(i)), names)
                        .ThenBy(i => Hangar.DisplaySubtype(level.Database.Item(i)))
                        .ThenBy(i => level.Database.Item(i).techLevel).ThenBy(i => i).ToList();
                default: return items.ToList();
            }
        }

        /// <summary>The stored hulls (indices into KaamoClub.Ships) the search finds, in the chosen order.</summary>
        List<int> StoredShips()
        {
            var names = NameOrder;
            var found = Enumerable.Range(0, KaamoClub.Ships.Count).Where(i => ShipMatches(KaamoClub.Ships[i].ship));
            string Name(int i) => ItemInfo.ShipName(KaamoClub.Ships[i].ship);
            switch ((Sort)sortMode)
            {
                case Sort.Name: return found.OrderBy(Name, names).ToList();
                case Sort.Price: return found.OrderByDescending(i => hangar.StoredPrice(i)).ThenBy(Name, names).ToList();
                case Sort.Race:
                    return found.OrderBy(i => { int r = Shop.ShipMakerRace(KaamoClub.Ships[i].ship); return r < 0 ? int.MaxValue : r; })
                                .ThenBy(Name, names).ToList();
                default: return found.ToList();
            }
        }

        /// <summary>The Ships tab: the stored hulls (the Store tab lists only the goods while the free UI tools are on).</summary>
        void AddStoredShipsTab()
        {
            AddHeader(Localization.Get(173).UiCaps());
            var order = StoredShips();
            foreach (int i in order) AddRow(new Row { kind = RowKind.StoredShip, ship = KaamoClub.Ships[i].ship, equipment = i });
            if (order.Count > 0) return;
            AddNote(KaamoClub.Ships.Count == 0
                ? Localization.Extra("kaamoNoShips", "No ships stored yet. Keep your old ship when you buy a new one and it is parked here.")
                : NoMatchText());
        }

        string NoMatchText() => string.Format(Localization.Extra("shopSearchNone", "Nothing matches \"{0}\"."), search);

        // ---- the card -----------------------------------------------------------------------------------------

        static Texture2D vipIcon, homeIcon;
        static Texture2D VipIcon => vipIcon != null ? vipIcon : vipIcon = Resources.Load<Texture2D>("GoF2Races/kaamo_club_icon");
        static Texture2D HomeIcon => homeIcon != null ? homeIcon : homeIcon = GoF2Remake.Data.OriginalTextures.Image("GoF2Hud/map_home");

        static string VipPerks() => Localization.Extra("kaamoVipText",
            "VIP membership gives 20% off ship upgrades by Kaamo mechanics. Ships and equipment are excluded. "
            + "Search, sorting, the Ships tab and stored-ship markers are free for club owners through Kaamo special UI features.");

        /// <summary>Remake: at the Valkyrie the card on sale is its own (Valkyrie.VipForSale: a facility discount there).</summary>
        bool ValkyrieCard => hangar != null && hangar.Station == Valkyrie.Station;

        static string ValkyrieName() => Localization.Extra("valkyrieVip", "Valkyrie VIP Card");
        static string ValkyriePerks() => string.Format(Localization.Extra("valkyrieVipText",
            "VIP membership gives {0}% off building, upgrading and repairing the Valkyrie's own facilities, crews sent from here included."),
            Valkyrie.VipDiscountPercent);

        /// <summary>The card's row: the club's icon, its name (80), the perks in a line, the price at the right edge.</summary>
        void FillVipRow(VisualElement e, Label name, Label subText, Label price, out Texture2D tex)
        {
            if (ValkyrieCard)
            {
                tex = HomeIcon;
                e.AddToClassList("list-row--vip");
                name.text = ValkyrieName();
                subText.text = string.Format(Localization.Extra("valkyrieVipRow", "{0}% off the Valkyrie's facilities"), Valkyrie.VipDiscountPercent);
                price.text = ItemInfo.Credits(Valkyrie.VipPrice);
                price.EnableInClassList("row-price--expensive", Valkyrie.VipPrice > Session.Credits);
                return;
            }
            tex = VipIcon;
            e.AddToClassList("list-row--vip");
            name.text = Localization.Get(80);
            subText.text = Localization.Extra("kaamoVipRow", "20% off ship upgrades at Kaamo");
            price.text = ItemInfo.Credits(KaamoClub.VipPrice);
            price.EnableInClassList("row-price--expensive", KaamoClub.VipPrice > Session.Credits);
        }

        void ShowVipDetails()
        {
            if (ValkyrieCard)
            {
                detailIcon.style.backgroundImage = new StyleBackground(HomeIcon);
                detailName.text = ValkyrieName();
                detailSub.text = Localization.Extra("valkyrieRowName", "Valkyrie");
                detailText.text = ValkyriePerks();
                ShowAction($"{Localization.Extra("shopBuy", "BUY").UiCaps()}   {ItemInfo.Credits(Valkyrie.VipPrice)}", true);
                detailScroll.scrollOffset = Vector2.zero;
                return;
            }
            detailIcon.style.backgroundImage = new StyleBackground(VipIcon);
            detailName.text = Localization.Get(80);
            detailSub.text = Localization.Get(78);   // "Kaamo Club"
            detailText.text = VipPerks();
            ShowAction($"{Localization.Extra("shopBuy", "BUY").UiCaps()}   {ItemInfo.Credits(KaamoClub.VipPrice)}", true);
            detailScroll.scrollOffset = Vector2.zero;
        }

        /// <summary>BUY on the card: 203 when the credits don't reach, else a Yes / No, then the card and a welcome.</summary>
        void AskBuyVip()
        {
            if (ValkyrieCard) { AskBuyValkyrieVip(); return; }
            if (!KaamoClub.VipForSale) return;
            if (Session.Credits < KaamoClub.VipPrice)
            {
                menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(KaamoClub.VipPrice - Session.Credits)));
                return;
            }
            menu.PlayRelease();
            menu.ShowDialog(string.Format(Localization.Extra("kaamoVipConfirm", "Buy the Kaamo Club VIP Card for {0}?"), ItemInfo.Credits(KaamoClub.VipPrice)), () =>
            {
                if (!KaamoClub.BuyVip()) return;
                menu.PlayClip(menu.shopBuy);
                selected = null;
                Rebuild();
                menu.ShowDialog(Localization.Extra("kaamoVipBought",
                    "Welcome to the club, VIP! You now receive 20% off ship upgrades by Kaamo mechanics. Ships and equipment are excluded."), null, true);
            });
        }

        void AskBuyValkyrieVip()
        {
            if (!Valkyrie.VipForSale) return;
            if (Session.Credits < Valkyrie.VipPrice)
            {
                menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(Valkyrie.VipPrice - Session.Credits)));
                return;
            }
            menu.PlayRelease();
            menu.ShowDialog(string.Format(Localization.Extra("valkyrieVipConfirm", "Buy the Valkyrie VIP Card for {0}?"), ItemInfo.Credits(Valkyrie.VipPrice)), () =>
            {
                if (!Valkyrie.BuyVip()) return;
                menu.PlayClip(menu.shopBuy);
                selected = null;
                Rebuild();
                menu.ShowDialog(string.Format(Localization.Extra("valkyrieVipBought",
                    "Welcome aboard, VIP! You now receive {0}% off building, upgrading and repairing the Valkyrie's facilities."), Valkyrie.VipDiscountPercent), null, true);
            });
        }

        /// <summary>A dealer's ship of a type parked at the club: AT KAAMO with the map's orange house.</summary>
        static VisualElement KaamoBadge()
        {
            var b = new VisualElement { pickingMode = PickingMode.Ignore };
            b.AddToClassList("row-badge");
            b.AddToClassList("row-badge--kaamo");
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("row-badge-icon");
            if (HomeIcon != null) icon.style.backgroundImage = new StyleBackground(HomeIcon);
            b.Add(icon);
            var l = new Label(Localization.Extra("shopAtKaamo", "AT KAAMO").OgCase()) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("row-badge-text");
            l.AddToClassList("gof-semibold");
            b.Add(l);
            return b;
        }

        /// <summary>The marker's rule: free UI tools on, a ship of a type the club keeps, not in the club's own storage.</summary>
        bool MarkAtKaamo(int ship) => KaamoClub.VipFeatures && hangar != null && !hangar.Storage && KaamoClub.HasShip(ship);
    }
}
