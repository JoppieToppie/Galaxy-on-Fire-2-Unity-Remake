// FacilityScreen.cs
// Remake (Data.Facilities; the user's design 2026-11-30): the station's Facility screen, from its own station button.
// Two panels in the middle: the slots on the left like the Crew screen's list (each facility with its station, icon,
// tier and how full it is; the free slots; the locked ones and UNLOCK SLOT, a building licence), the selected one on the right: a facility's
// storage filling while it is open, its construction, the next tier's output / storage / cost with each construction
// good as have / need, and COLLECT / UPGRADE / DEMOLISH while docked at its station (elsewhere it says where to dock);
// a free slot shows what the station here offers (up to three products to pick from) and BUILD. Built in code, styled
// by Facility.uss; a plain class driven by StationMenu like CrewScreen.

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public class FacilityScreen
    {
        const float RefreshSeconds = 0.25f;   // the storage and construction bars move while it is open
        const int BuildHere = -1;            // 'selected': a free slot, the station docked at
        const int ValkyrieRow = -3;          // 'selected': the Valkyrie rebuild (Data.Valkyrie)

        readonly StationMenu menu;
        readonly StationLevel level;
        readonly VisualElement root, rows, choices, icon, tiers, body;
        readonly Label listTitle, listCount, title, sub, note;
        readonly Button buySlot, back, collect, repair, buy, demolish, course;
        readonly List<(Button row, Facility f, VisualElement fill, Label status)> rowParts = new List<(Button, Facility, VisualElement, Label)>();
        readonly List<Button> choiceButtons = new List<Button>();
        int selected = BuildHere;   // a facility's Key, BuildHere or ValkyrieRow
        VisualElement valkyrieFill;
        Label valkyrieStatus;
        int picked = Facilities.NoProduct;
        float refreshIn;

        static string X(string key, string fallback) => Localization.Extra(key, fallback);

        public FacilityScreen(StationMenu menu, StationLevel level, VisualElement root)
        {
            this.menu = menu;
            this.level = level;
            this.root = root;
            var screen = new VisualElement { name = "facilityScreen", pickingMode = PickingMode.Ignore };
            screen.AddToClassList("facility-screen");
            (root.Q("safeArea") ?? root).Add(screen);

            // The slots.
            var list = Panel(screen, "facility-panel--list");
            var listHead = Box(list, "facility-list-head");
            listTitle = Text(listHead, "facility-list-title");
            listTitle.AddToClassList("gof-semibold");
            listCount = Text(listHead, "facility-list-count");
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("facility-list");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            list.Add(scroll);
            rows = scroll.contentContainer;
            buySlot = Action(list, "facility-buy-slot", BuySlot);
            back = Action(list, "facility-back", Close);

            // The selected one.
            var detail = Panel(screen, "facility-panel--detail");
            var head = Box(detail, "facility-head");
            var names = Box(head, "facility-names");
            title = Text(names, "facility-title");
            title.AddToClassList("gof-semibold");
            sub = Text(names, "facility-sub");
            icon = Box(head, "facility-icon");
            tiers = Box(detail, "facility-tiers");
            choices = Box(detail, "facility-choices");
            var bodyScroll = new ScrollView(ScrollViewMode.Vertical);
            bodyScroll.AddToClassList("facility-body-scroll");
            bodyScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            detail.Add(bodyScroll);
            body = Box(bodyScroll, "facility-body");
            note = Text(detail, "facility-note");
            var actions = Box(detail, "facility-actions");
            collect = Action(actions, "facility-action--collect", Collect);
            repair = Action(actions, "facility-action--repair", Repair);
            course = Action(actions, "facility-action--course", SetCourse);
            var actions2 = Box(detail, "facility-actions");
            buy = Action(actions2, "facility-action--buy", Buy);
            demolish = Action(actions2, "facility-action--demolish", AskDemolish);
        }

        static VisualElement Panel(VisualElement parent, string cls)
        {
            var p = new VisualElement();
            p.AddToClassList("facility-panel");
            p.AddToClassList(cls);
            parent.Add(p);
            return p;
        }

        static VisualElement Box(VisualElement parent, string cls)
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList(cls);
            parent.Add(e);
            return e;
        }

        static Label Text(VisualElement parent, string cls, string text = "")
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            parent.Add(l);
            return l;
        }

        Button Action(VisualElement parent, string cls, System.Action action)
        {
            var b = new Button();
            b.AddToClassList("facility-action");
            b.AddToClassList(cls);
            b.AddToClassList("gof-semibold");
            b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            b.clicked += () => { menu.PlayRelease(); action(); };
            parent.Add(b);
            return b;
        }

        public bool IsOpen => root.ClassListContains("facility-open");

        /// <summary>The screen, on the facility here (else a free slot to build here, else the first facility).</summary>
        public void Open()
        {
            root.AddToClassList("facility-open");
            int here = Here;
            selected = Facilities.At(here) is Facility built ? Key(built)
                     : here == Valkyrie.Yard && ProjectShown ? ValkyrieRow   // Kothar's yard: the rebuild
                     : Facilities.Offered(level.Database, here) || Session.Facilities.Count == 0 ? BuildHere
                     : Key(Session.Facilities[0]);
            picked = Facilities.NoProduct;
            Build();
        }

        public void Close()
        {
            if (!IsOpen) return;
            root.RemoveFromClassList("facility-open");
            menu.OnFacilityClosed();
        }

        int Here => level.Station != null ? level.Station.index : -1;

        /// <summary>'selected' for a facility: its station and spot (the Valkyrie has two, Facilities.Bays).</summary>
        static int Key(Facility f) => f.station * 8 + f.bay;
        static Facility ByKey(int key) => key >= 0 ? Session.Facilities.Find(f => Key(f) == key) : null;
        /// <summary>The spot a new facility here goes into (-1: none free).</summary>
        int BuildBay => Facilities.FreeBay(Here);

        /// <summary>The Valkyrie rebuild has a row: open to the player and not done yet.</summary>
        static bool ProjectShown => Valkyrie.Available && !Valkyrie.Rebuilt;

        /// <summary>Keyboard / controller: the slots, Buy slot, the product choices, the actions, Back.</summary>
        public VisualElement[] NavItems()
        {
            var items = new List<VisualElement>();
            foreach (var r in rowParts) items.Add(r.row);
            if (Shown(buySlot)) items.Add(buySlot);
            foreach (var c in choiceButtons) items.Add(c);
            foreach (var b in new[] { collect, repair, course, buy, demolish })
                if (Shown(b)) items.Add(b);
            items.Add(back);
            return items.ToArray();
        }

        static bool Shown(Button b) => b.resolvedStyle.display != DisplayStyle.None && b.enabledSelf;

        public void RefreshTexts() { if (IsOpen) Build(); }

        /// <summary>StationMenu.Update: the fill bars and the selected facility's numbers move on while it is open (only
        /// those: rebuilding the rows and buttons would take the keyboard / controller focus away).</summary>
        public void Tick(float dt)
        {
            if (!IsOpen) return;
            refreshIn -= dt;
            if (refreshIn > 0f) return;
            refreshIn = RefreshSeconds;
            foreach (var r in rowParts) if (r.f != null) RowState(r.f, r.fill, r.status);   // (a free row has nothing live)
            if (valkyrieFill != null) ValkyrieRowState();
            if (selected == ValkyrieRow ? Valkyrie.Building : ByKey(selected) != null) Detail();
        }

        // ---- the slots --------------------------------------------------------------------------------------------------

        void Build()
        {
            refreshIn = RefreshSeconds;
            if (selected == ValkyrieRow ? !ProjectShown : selected >= 0 && ByKey(selected) == null) selected = BuildHere;
            var db = level.Database;
            listTitle.text = X("facilityYours", "Your facilities").UiCaps();
            listCount.text = string.Format(X("facilitySlotsCount", "{0} / {1} slots"), Facilities.SlotsUsed, Facilities.Slots);
            rows.Clear();
            rowParts.Clear();
            valkyrieFill = null;
            valkyrieStatus = null;
            if (ProjectShown) AddValkyrieRow();
            foreach (var f in Session.Facilities) AddRow(db, f);
            if (Valkyrie.Rebuilt)
                for (int bay = 0, first = 1; bay < Valkyrie.HomeBays; bay++)
                    if (Facilities.At(Valkyrie.Station, bay) == null) { AddHomeRow(first == 1); first = 0; }
            for (int n = Facilities.FreeSlots; n > 0; n--) AddFreeRow(n == Facilities.FreeSlots);
            for (int n = Facilities.Slots; n < Facilities.SlotLimit; n++)
            {
                var locked = Box(rows, "facility-row");
                locked.AddToClassList("facility-row--locked");
                Text(locked, "facility-row-name", X("facilityLockedSlot", "Locked slot"));
            }
            long price = Facilities.NextSlotPrice;
            buySlot.style.display = price >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            buySlot.text = price >= 0 ? $"{X("facilityBuySlot", "Unlock slot").OgCase()}  {GameNames.Credits(price)}" : "";
            buySlot.SetEnabled(price >= 0 && Session.Credits >= price);
            back.text = Localization.Extra("hudBack", "BACK").OgCase();
            Detail();
        }

        void AddRow(Database db, Facility f)
        {
            var b = new Button { focusable = true };
            b.AddToClassList("facility-row");
            b.EnableInClassList("facility-row--picked", selected == Key(f));
            var line = Box(b, "facility-row-line");
            var small = Box(line, "facility-row-icon");
            if (f.item >= 0 && ItemInfo.ItemIcon(f.item) is Texture2D tex) small.style.backgroundImage = new StyleBackground(tex);
            else small.style.display = DisplayStyle.None;
            var texts = Box(line, "facility-row-texts");
            Text(texts, "facility-row-name", Facilities.Title(f.item)).AddToClassList("gof-semibold");
            string station = db.Stations.Find(s => s.index == f.station)?.name ?? "?";
            string tier = string.Format(X("facilityTierShort", "Tier {0}"), f.tier);
            if (Valkyrie.IsHome(f.station)) tier += $"  ·  {X("valkyrieHome", "Home")}";
            Text(texts, "facility-row-sub", f.station == Here ? $"{station}  ·  {tier}  ·  {X("facilityHere", "here").UiCaps()}" : $"{station}  ·  {tier}");
            var status = Text(line, "facility-row-status");
            status.AddToClassList("gof-semibold");
            var bar = Box(b, "facility-row-bar");
            var fill = Box(bar, "facility-bar-fill");
            RowState(f, fill, status);
            int key = Key(f);
            b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            b.clicked += () => { menu.PlayRelease(); Select(key); };
            rows.Add(b);
            rowParts.Add((b, f, fill, status));
        }

        /// <summary>A row's fill and status: building, full, or how full.</summary>
        void RowState(Facility f, VisualElement fill, Label status)
        {
            var db = level.Database;
            float share = Facilities.Stored(db, f) / Mathf.Max(1, Facilities.Capacity(db, f.station, f.item, f.tier));
            bool building = Facilities.Building(f), broken = Facilities.Broken(f);
            fill.style.width = Length.Percent(Mathf.Clamp01(building ? 1f - Facilities.MinutesLeft(f) * 60f / (Facilities.BuildMinutes(f.tier) * 60f) : share) * 100f);
            fill.EnableInClassList("facility-bar-fill--build", building);
            fill.EnableInClassList("facility-bar-fill--full", !building && (share >= 1f || broken));
            status.text = building ? X("facilityRowBuilding", "Building")
                        : broken ? X("facilityRowBroken", "Broken")
                        : share >= 1f ? X("facilityRowFull", "Full")
                        : string.Format(X("facilityRowFill", "{0} %"), Mathf.FloorToInt(share * 100f));
            status.EnableInClassList("facility-row-status--full", !building && (share >= 1f || broken));
        }

        void AddFreeRow(bool first)
        {
            var db = level.Database;
            bool here = first && Facilities.Offered(db, Here) && Facilities.At(Here) == null && !Valkyrie.IsHome(Here);
            var b = new Button { focusable = here };
            b.AddToClassList("facility-row");
            b.AddToClassList("facility-row--free");
            b.EnableInClassList("facility-row--picked", here && selected == BuildHere);
            Text(b, "facility-row-name", X("facilityFreeSlot", "Free slot")).AddToClassList("gof-semibold");
            Text(b, "facility-row-sub", here ? string.Format(X("facilityFreeSlotHere", "Build here: {0}"), level.Station.name)
                                             : X("facilityFreeSlotNone", "Dock at a station with room to build"));
            if (here)
            {
                b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
                b.clicked += () => { menu.PlayRelease(); Select(BuildHere); };
                rowParts.Add((b, null, null, null));
                // (a free row has nothing live: RowState skips it below)
            }
            else b.pickingMode = PickingMode.Ignore;
            rows.Add(b);
        }

        /// <summary>The Valkyrie's own slot, free (no licence): build there.</summary>
        void AddHomeRow(bool first)
        {
            bool here = first && Here == Valkyrie.Station;
            var b = new Button { focusable = here };
            b.AddToClassList("facility-row");
            b.AddToClassList("facility-row--free");
            b.EnableInClassList("facility-row--picked", here && selected == BuildHere);
            Text(b, "facility-row-name", X("valkyrieHomeSlot", "Home slot")).AddToClassList("gof-semibold");
            Text(b, "facility-row-sub", here ? string.Format(X("facilityFreeSlotHere", "Build here: {0}"), level.Station.name)
                                             : X("valkyrieHomeSlotAway", "On the Valkyrie: no licence needed"));
            if (here)
            {
                b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
                b.clicked += () => { menu.PlayRelease(); Select(BuildHere); };
                rowParts.Add((b, null, null, null));
            }
            else b.pickingMode = PickingMode.Ignore;
            rows.Add(b);
        }

        /// <summary>The Valkyrie rebuild: its stages so far and a bar.</summary>
        void AddValkyrieRow()
        {
            var b = new Button { focusable = true };
            b.AddToClassList("facility-row");
            b.EnableInClassList("facility-row--picked", selected == ValkyrieRow);
            var line = Box(b, "facility-row-line");
            var texts = Box(line, "facility-row-texts");
            Text(texts, "facility-row-name", X("valkyrieRowName", "Valkyrie")).AddToClassList("gof-semibold");
            Text(texts, "facility-row-sub", X("valkyrieRowSub", "Your own station at Herjaza"));
            valkyrieStatus = Text(line, "facility-row-status");
            valkyrieStatus.AddToClassList("gof-semibold");
            var bar = Box(b, "facility-row-bar");
            valkyrieFill = Box(bar, "facility-bar-fill");
            ValkyrieRowState();
            b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            b.clicked += () => { menu.PlayRelease(); Select(ValkyrieRow); };
            rows.Add(b);
            rowParts.Add((b, null, null, null));
        }

        void ValkyrieRowState()
        {
            int stage = Valkyrie.Stage;
            bool building = Valkyrie.Building;
            float part = building ? 1f - Valkyrie.MinutesLeft / (float)Mathf.Max(1, Valkyrie.Minutes(stage - 1)) : 0f;
            valkyrieFill.style.width = Length.Percent((building ? stage - 1 + part : stage) / (float)Valkyrie.Stages * 100f);
            valkyrieFill.EnableInClassList("facility-bar-fill--build", building);
            valkyrieStatus.text = building ? X("facilityRowBuilding", "Building")
                                : string.Format(X("valkyrieRowStage", "Stage {0} / {1}"), Mathf.Min(stage + 1, Valkyrie.Stages), Valkyrie.Stages);
        }

        void Select(int key)
        {
            selected = key;
            picked = Facilities.NoProduct;
            Build();
        }

        void BuySlot()
        {
            if (!Facilities.BuySlot()) return;
            menu.ShowToast(string.Format(X("facilitySlotBought", "Slot {0} unlocked: the station owners will let you build."), Facilities.Slots));
            menu.RefreshCredits();
            Build();
        }

        // ---- the selected one -------------------------------------------------------------------------------------------

        void Detail()
        {
            if (selected == ValkyrieRow) { ValkyrieDetail(); return; }
            var db = level.Database;
            var f = ByKey(selected);
            int bay = f != null ? f.bay : BuildBay;
            bool atStation = f != null ? f.station == Here : Facilities.Offered(db, Here) && bay >= 0;
            int station = f != null ? f.station : Here;
            var st = db.Stations.Find(s => s.index == station);
            var offers = f == null && atStation ? Facilities.Choices(db, station, bay) : new List<int>();
            if (f == null && !offers.Contains(picked)) picked = offers.Count > 0 ? offers[0] : Facilities.NoProduct;
            int item = f != null ? f.item : picked;
            int tier = f?.tier ?? 0, next = tier + 1;
            bool building = Facilities.Building(f);

            // The head.
            if (f != null) title.text = Facilities.Title(item).UiCaps();
            else title.text = X("facilityNewTitle", "Build a facility").UiCaps();
            string kind = item != Facilities.NoProduct ? Facilities.KindName(Facilities.KindOf(db, item)) : "";
            sub.text = f != null ? $"{kind}  ·  {st?.name}  ·  {string.Format(X("facilityTier", "Tier {0} of {1}"), tier, Facilities.MaxTier)}"
                     : atStation ? $"{kind}  ·  {st?.name}" : st?.name ?? "";
            var tex = item >= 0 ? ItemInfo.ItemIcon(item) : null;
            icon.style.display = tex != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);
            tiers.Clear();
            tiers.style.display = f != null ? DisplayStyle.Flex : DisplayStyle.None;
            for (int t = 1; f != null && t <= Facilities.MaxTier; t++)
            {
                var mark = Box(tiers, "facility-tier");
                mark.EnableInClassList("facility-tier--on", t < tier || t == tier && !building);
                mark.EnableInClassList("facility-tier--building", t == tier && building);
                Text(mark, "facility-tier-label", string.Format(X("facilityTierShort", "Tier {0}"), t).UiCaps());
            }

            // The product choices (a free slot here): rebuilt only when picked again, not on the live refresh.
            Choices(db, station, offers);

            body.Clear();
            string refusal = null;
            bool offer = false;
            if (f == null && !atStation)
                Text(body, "facility-text", X("facilityNoRoom", "This station has no room for a facility."));
            else if (f == null)
            {
                Text(body, "facility-text", X("facilityPitch", "Once built, it keeps working while you are away; collect what it has made whenever you dock here."));
                offer = true;
            }
            else
            {
                Section(X("facilityStorage", "Storage"));
                float stored = Facilities.Stored(db, f);
                int cap = Facilities.Capacity(db, station, item, tier);
                Bar(stored / Mathf.Max(1, cap), stored >= cap ? "facility-bar-fill--full" : null);
                Row(X("facilityStored", "Stored"), $"{Facilities.Amount(db, item, (int)stored)} / {Facilities.Amount(db, item, cap)}");
                Row(X("facilityOutput", "Output"), Facilities.PerHour(db, item, Facilities.UnitsPerHour(db, station, item, tier)));
                float hours = Facilities.HoursToFull(db, f);
                if (hours == 0f) Text(body, "facility-warn", X("facilityFull", "Full: it has stopped until you collect."));
                else if (hours > 0f) Text(body, "facility-text", string.Format(X("facilityFullIn", "Full in {0}"), Crew.Duration(hours * 3600000f)));
                if (!building)
                {
                    Section(X("facilityCondition", "Condition"));
                    float wear = Facilities.Wear(f);
                    bool broken = Facilities.Broken(f);
                    Bar(broken ? 1f : wear, broken || wear >= 0.5f ? "facility-bar-fill--full" : "facility-bar-fill--wear");
                    Row(X("facilityWear", "Wear"), $"{Mathf.RoundToInt(wear * 100f)} %");
                    if (broken) Text(body, "facility-warn", X("facilityBroken", "Broken down: it makes nothing until it is fixed."));
                    else Row(X("facilityRisk", "Chance it breaks in the next 4 h"), $"{Mathf.RoundToInt(Facilities.BreakChance(f, 4f) * 100f)} %",
                             Facilities.BreakChance(f, 4f) >= 0.25f);
                }
                if (building)
                {
                    Section(X("facilityConstruction", "Construction"));
                    float total = Facilities.BuildMinutes(tier) * 60f, left = Facilities.MinutesLeft(f) * 60f;
                    Bar(1f - Mathf.Clamp01(left / Mathf.Max(1f, total)), "facility-bar-fill--build");
                    Text(body, "facility-text", string.Format(X("facilityLeft", "{0} left"), Crew.Duration(left * 1000f)));
                }
                offer = atStation && next <= Facilities.MaxTier && !building;   // under construction: the next tier waits
                if (atStation && next > Facilities.MaxTier && !building) Text(body, "facility-text", X("facilityMaxTier", "This facility is at its highest tier."));
            }
            if (offer && item != Facilities.NoProduct)
            {
                Section(tier == 0 ? X("facilityBuildSection", "Building it") : string.Format(X("facilityUpgradeSection", "Upgrade to tier {0}"), next));
                Change(X("facilityOutput", "Output"), tier, next, t => Facilities.PerHour(db, item, Facilities.UnitsPerHour(db, station, item, t)));
                Change(X("facilityStorage", "Storage"), tier, next, t => Facilities.Amount(db, item, Facilities.Capacity(db, station, item, t)));
                long price = Facilities.Price(db, station, next);
                Row(X("facilityCost", "Cost"), GameNames.Credits(price), Session.Credits < price);
                foreach (var (good, tons) in Facilities.Materials(db, station, next))
                {
                    int have = Shop.CargoOf(good);
                    Row(GameNames.Item(good), $"{have} / {tons} t", have < tons);
                }
                Row(X("facilityBuildTime", "Construction time"), Crew.Duration(Facilities.BuildMinutes(next) * 60000f));
                refusal = Facilities.Refusal(db, station, bay);
            }

            // The buttons: only at the facility's own station.
            int room = System.Math.Max(0, Shop.FreeCargo(db));
            int canTake = f == null ? 0 : item == Facilities.CreditsItem ? (int)Facilities.Stored(db, f) : System.Math.Min((int)Facilities.Stored(db, f), room);
            collect.style.display = f != null && atStation ? DisplayStyle.Flex : DisplayStyle.None;
            collect.text = (canTake > 0 ? $"{Facilities.CollectText}  {Facilities.Amount(db, item, canTake)}" : Facilities.CollectText).OgCase();
            collect.SetEnabled(canTake > 0);
            buy.style.display = offer ? DisplayStyle.Flex : DisplayStyle.None;
            buy.text = (tier == 0 ? Facilities.BuildText : Facilities.UpgradeText).OgCase();
            buy.SetEnabled(refusal == null);
            bool remote = f != null && !atStation && Facilities.CrewsAvailable;   // a crew from the Valkyrie
            long repairCost = Facilities.RepairCost(db, f, remote);
            bool brokenNow = Facilities.Broken(f);
            repair.style.display = f != null && (atStation || remote) && !building ? DisplayStyle.Flex : DisplayStyle.None;
            repair.text = $"{(remote ? X("valkyrieSendCrew", "Send a crew") : brokenNow ? X("facilityFix", "Fix") : X("facilityRepair", "Repair")).OgCase()}  {GameNames.Credits(repairCost)}";
            repair.SetEnabled(repairCost > 0 && Session.Credits >= repairCost);
            repair.EnableInClassList("facility-action--urgent", brokenNow);
            demolish.style.display = f != null && atStation ? DisplayStyle.Flex : DisplayStyle.None;
            demolish.text = X("facilityDemolish", "Demolish").OgCase();
            CourseButton(f != null && !atStation ? f.station : -1);
            note.text = refusal
                ?? (f != null && !atStation ? string.Format(remote ? X("valkyrieDockThere", "Dock at {0} to collect, upgrade or demolish; a crew from the Valkyrie can repair it from here.")
                                                                  : X("facilityDockThere", "Dock at {0} to collect, repair, upgrade or demolish."), st?.name)
                : f != null && item != Facilities.CreditsItem ? string.Format(X("facilityFree", "Free in your hold: {0} t"), room) : "");
            note.EnableInClassList("facility-note--warn", refusal != null);
            note.style.display = note.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        /// <summary>The station's products as cards (icon, name, output an hour); the picked one marked.</summary>
        void Choices(Database db, int station, List<int> offers)
        {
            choices.Clear();
            choiceButtons.Clear();
            choices.style.display = offers.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            if (offers.Count == 0) return;
            Text(choices, "facility-section", X("facilityChoose", "Choose what it makes").UiCaps());
            var row = Box(choices, "facility-choice-row");
            foreach (int item in offers)
            {
                var b = new Button { focusable = true };
                b.AddToClassList("facility-choice");
                b.EnableInClassList("facility-choice--picked", item == picked);
                var pic = Box(b, "facility-choice-icon");
                if (item >= 0 && ItemInfo.ItemIcon(item) is Texture2D tex) pic.style.backgroundImage = new StyleBackground(tex);
                else pic.AddToClassList("facility-choice-icon--credits");
                Text(b, "facility-choice-name", Facilities.Name(item)).AddToClassList("gof-semibold");
                Text(b, "facility-choice-rate", Facilities.PerHour(db, item, Facilities.UnitsPerHour(db, station, item, 1)));
                int it = item;
                b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
                b.clicked += () =>
                {
                    menu.PlayRelease();
                    picked = it;
                    Detail();
                    if (InputMode.Current != InputKind.Touch && choiceButtons.Count > 0)
                        choiceButtons.Find(c => (int)c.userData == it)?.Focus();   // the keys / controller stay on it
                };
                b.userData = item;
                row.Add(b);
                choiceButtons.Add(b);
            }
        }

        void Section(string text) => Text(body, "facility-section", text.UiCaps());

        void Bar(float fill, string fillClass)
        {
            var bar = Box(body, "facility-bar");
            var f = Box(bar, "facility-bar-fill");
            if (fillClass != null) f.AddToClassList(fillClass);
            f.style.width = Length.Percent(Mathf.Clamp01(fill) * 100f);
        }

        void Row(string label, string value, bool missing = false)
        {
            var r = Box(body, "facility-row-stat");
            Text(r, "facility-row-label", label);
            var v = Text(r, "facility-row-value", value);
            v.EnableInClassList("facility-row-value--missing", missing);
        }

        /// <summary>A row from this tier to the next ("68 t an hour  →  122 t an hour"); building: the first tier alone.</summary>
        void Change(string label, int tier, int next, System.Func<int, string> at) =>
            Row(label, tier == 0 ? at(next) : $"{at(tier)}  →  {at(next)}");

        void Collect()
        {
            if (selected == ValkyrieRow) { Deliver(); return; }
            var f = ByKey(selected);
            if (f == null) return;
            int n = Facilities.Collect(level.Database, f.station, f.bay);
            menu.ShowToast(n > 0 ? Facilities.Collected(level.Database, n, f.item) : Facilities.NothingCollected);
            menu.RefreshCredits();
            Build();
        }

        void Repair()
        {
            var f = ByKey(selected);
            if (f == null) return;
            bool remote = f.station != Here;   // a crew from the Valkyrie
            long cost = Facilities.RepairCost(level.Database, f, remote);
            if (!Facilities.Repair(level.Database, f.station, remote, f.bay)) return;
            menu.ShowToast(string.Format(X("facilityRepaired", "Repaired for {0}."), GameNames.Credits(cost)));
            menu.RefreshCredits();
            Build();
        }

        void Buy()
        {
            if (selected == ValkyrieRow) { StartStage(); return; }
            int bay = ByKey(selected) is Facility f ? f.bay : BuildBay;   // an upgrade, else a new one
            if (!Facilities.Buy(level.Database, Here, picked, bay)) return;
            selected = Key(Facilities.At(Here, bay));
            menu.ShowToast(Facilities.BuiltToast);
            menu.RefreshCredits();
            Build();
        }

        // ---- the Valkyrie rebuild ---------------------------------------------------------------------------------------

        void ValkyrieDetail()
        {
            var db = level.Database;
            bool atYard = Here == Valkyrie.Yard;
            int stage = Valkyrie.Stage, open = Valkyrie.Open;
            bool building = Valkyrie.Building;
            string yard = db.Stations.Find(s => s.index == Valkyrie.Yard)?.name ?? "";
            title.text = X("valkyrieTitle", "Rebuild the Valkyrie").UiCaps();
            sub.text = string.Format(X("valkyrieSub", "Herjaza  ·  built at {0}"), yard);
            icon.style.display = DisplayStyle.None;
            tiers.Clear();
            tiers.style.display = DisplayStyle.Flex;
            for (int t = 0; t < Valkyrie.Stages; t++)
            {
                var mark = Box(tiers, "facility-tier");
                mark.EnableInClassList("facility-tier--on", t < stage && !(building && t == stage - 1));
                mark.EnableInClassList("facility-tier--building", building && t == stage - 1);
                Text(mark, "facility-tier-label", Valkyrie.StageName(t).UiCaps());
            }
            Choices(db, Here, new List<int>());

            body.Clear();
            Text(body, "facility-text", string.Format(X("valkyriePitch", "The battlestation is gone, but its berth at Herjaza is still there. The yard at {0} can build it again for you: a station of your own, with a storage of its own for your goods and ships and a hangar to park them in, the VIP Card on sale, two facilities that need no licence, make the best of everything and wear slower, and crews who repair your facilities anywhere."), yard));
            if (building)
            {
                Section(Valkyrie.StageName(stage - 1));
                float total = Valkyrie.Minutes(stage - 1) * 60f, left = Valkyrie.MinutesLeft * 60f;
                Bar(1f - Mathf.Clamp01(left / Mathf.Max(1f, total)), "facility-bar-fill--build");
                Text(body, "facility-text", string.Format(X("facilityLeft", "{0} left"), Crew.Duration(left * 1000f)));
            }
            string refusal = null;
            if (open >= 0)
            {
                Section(string.Format(X("valkyrieStage", "Stage {0} of {1}: {2}"), open + 1, Valkyrie.Stages, Valkyrie.StageName(open)));
                foreach (var (good, need, got) in Valkyrie.Goods(open))
                {
                    int have = Shop.CargoOf(good);
                    string value = $"{got} / {need} t";
                    if (got < need && have > 0) value += $"  ·  {string.Format(X("valkyrieInHold", "{0} t in your hold"), have)}";
                    Row(GameNames.Item(good), value, got < need);
                }
                long cost = Valkyrie.Cost(open);
                Row(X("facilityCost", "Cost"), GameNames.Credits(cost), Session.Credits < cost);
                Row(X("facilityBuildTime", "Construction time"), Crew.Duration(Valkyrie.Minutes(open) * 60000f));
                if (atYard) refusal = Valkyrie.Refusal();
            }

            int deliverable = Valkyrie.Deliverable();
            collect.style.display = atYard && open >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            collect.text = (deliverable > 0 ? $"{X("valkyrieDeliver", "Deliver")}  {deliverable} t" : X("valkyrieDeliver", "Deliver")).OgCase();
            collect.SetEnabled(deliverable > 0);
            buy.style.display = atYard && open >= 0 ? DisplayStyle.Flex : DisplayStyle.None;
            buy.text = X("valkyrieStart", "Start the work").OgCase();
            buy.SetEnabled(refusal == null);
            repair.style.display = DisplayStyle.None;
            demolish.style.display = DisplayStyle.None;
            CourseButton(!atYard && open >= 0 ? Valkyrie.Yard : -1);
            note.text = !atYard ? string.Format(X("valkyrieDockYard", "Dock at {0} to deliver the goods and pay for the work."), yard)
                      : refusal ?? (open >= 0 ? X("valkyrieDeliverHint", "Deliver the goods over as many trips as you like; the work starts once all are in and paid for.") : "");
            note.EnableInClassList("facility-note--warn", atYard && refusal != null && deliverable == 0);
            note.style.display = note.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        int courseTo = -1;

        /// <summary>The user ("a button to start navigating to the station with the facility"): SET COURSE for a station
        /// elsewhere (-1: hidden), where the station's Map would take the player.</summary>
        void CourseButton(int station)
        {
            courseTo = station;
            bool shown = station >= 0 && station != Here && menu.CanTravelFromMap;
            course.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            course.text = X("facilityCourse", "Set course").OgCase();
        }

        /// <summary>The travel map on that station, as the Missions window's (a confirmed station launches with it programmed).</summary>
        void SetCourse()
        {
            if (courseTo < 0) return;
            root.AddToClassList("station-map-open");
            var map = StarMap.Open(level.Database, StarMapMode.Mission, GalaxyMap.HasJumpDrive(level.Database), r =>
            {
                root.RemoveFromClassList("station-map-open");
                if (r.station >= 0) { Close(); menu.TravelFromMap(r); return; }
                course.Focus();
            }, -1, courseTo, false, -1, -1, menu.CanTravelFromMap);
            if (map == null) root.RemoveFromClassList("station-map-open");
            else map.SetHelp(menu.MapHelpText);
        }

        void Deliver()
        {
            int n = Valkyrie.Deliver();
            menu.ShowToast(n > 0 ? string.Format(X("valkyrieDelivered", "{0} t delivered to the yard."), n) : X("valkyrieNothing", "Nothing in your hold the yard still needs."));
            Build();
        }

        void StartStage()
        {
            if (!Valkyrie.StartStage()) return;
            menu.ShowToast(Valkyrie.Stage >= Valkyrie.Stages
                ? X("valkyrieLastStarted", "The last stage is under way: once it is done the Valkyrie waits for you at Herjaza.")
                : X("valkyrieStageStarted", "The yard has started work on the next stage."));
            menu.RefreshCredits();
            Build();
        }

        void AskDemolish()
        {
            var f = ByKey(selected);
            if (f == null) return;
            var db = level.Database;
            string text = string.Format(X("facilityDemolishAsk", "Demolish the {0} at {1}? What it has stored is lost; you get back {2}."),
                Facilities.Title(f.item), level.Station.name, GameNames.Credits(Facilities.RefundOf(f)));
            menu.ShowChoice(text, X("facilityDemolish", "Demolish"), Localization.Get(135), () =>
            {
                long back = Facilities.Demolish(f.station, f.bay);
                menu.ShowToast(string.Format(X("facilityDemolished", "Facility demolished: {0} back."), GameNames.Credits(back)));
                menu.RefreshCredits();
                selected = BuildHere;
                Build();
            }, null, true);
        }
    }
}
