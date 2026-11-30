// FacilityScreen.cs
// Remake (Data.Facilities; the user's wish 2026-11-30: "more of a feature" than a popup): the station's Facility screen,
// from its own station button. One panel at the right, clear of the ship: the product (its hold icon, its kind, the
// station, the three tier markers), the storage filling while it is open, the construction under way, what building or
// the next tier gives and costs (each construction good as have / need), and COLLECT (only when asked: into the hold as
// far as it has room), BUILD / UPGRADE (greyed with what is missing) and BACK. Built in code, styled by Facility.uss;
// a plain class driven by StationMenu like CrewScreen.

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

        readonly StationMenu menu;
        readonly StationLevel level;
        readonly VisualElement root, icon, tiers, body;
        readonly Label title, sub, note;
        readonly Button collect, buy, back;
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
            var panel = new VisualElement();
            panel.AddToClassList("facility-panel");
            screen.Add(panel);

            var head = Box(panel, "facility-head");
            var names = Box(head, "facility-names");
            title = Text(names, "facility-title");
            title.AddToClassList("gof-semibold");
            sub = Text(names, "facility-sub");
            icon = Box(head, "facility-icon");
            tiers = Box(panel, "facility-tiers");

            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("facility-body-scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            panel.Add(scroll);
            body = Box(scroll, "facility-body");

            note = Text(panel, "facility-note");
            var actions = Box(panel, "facility-actions");
            collect = Action(actions, "facility-action--collect", Collect);
            buy = Action(actions, "facility-action--buy", Buy);
            back = Action(panel, "facility-back", Close);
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

        public void Open()
        {
            root.AddToClassList("facility-open");
            Build();
        }

        public void Close()
        {
            if (!IsOpen) return;
            root.RemoveFromClassList("facility-open");
            menu.OnFacilityClosed();
        }

        /// <summary>Keyboard / controller: Collect, Build / Upgrade (when they can be pressed), Back.</summary>
        public VisualElement[] NavItems()
        {
            var items = new List<VisualElement>();
            foreach (var b in new[] { collect, buy })
                if (b.resolvedStyle.display != DisplayStyle.None && b.enabledSelf) items.Add(b);
            items.Add(back);
            return items.ToArray();
        }

        public void RefreshTexts() { if (IsOpen) Build(); }

        /// <summary>StationMenu.Update: the storage and construction move on while it is open.</summary>
        public void Tick(float dt)
        {
            if (!IsOpen) return;
            refreshIn -= dt;
            if (refreshIn > 0f) return;
            Build();
        }

        void Build()
        {
            refreshIn = RefreshSeconds;
            var db = level.Database;
            var st = level.Station;
            if (st == null) return;
            int station = st.index;
            var f = Facilities.At(station);
            int item = Facilities.Product(db, station), tier = f?.tier ?? 0, next = tier + 1;
            bool building = Facilities.Building(f);

            title.text = Facilities.Title(item).UiCaps();
            sub.text = $"{Facilities.KindName(Facilities.KindOf(db, item))}  ·  {st.name}  ·  "
                       + (tier > 0 ? string.Format(X("facilityTier", "Tier {0} of {1}"), tier, Facilities.MaxTier) : X("facilityNone", "Not built yet"));
            var tex = item >= 0 ? ItemInfo.ItemIcon(item) : null;
            icon.style.display = tex != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);

            tiers.Clear();
            for (int t = 1; t <= Facilities.MaxTier; t++)
            {
                var mark = Box(tiers, "facility-tier");
                mark.EnableInClassList("facility-tier--on", t < tier || t == tier && !building);
                mark.EnableInClassList("facility-tier--building", t == tier && building);
                Text(mark, "facility-tier-label", string.Format(X("facilityTierShort", "Tier {0}"), t).UiCaps());
            }

            body.Clear();
            if (f == null)
                Text(body, "facility-text", string.Format(X("facilityPitch", "This station has room for a facility that makes {0}. Once built, it keeps working while you are away; collect what it has made whenever you dock here."), Facilities.Name(item)));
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
                if (building)
                {
                    Section(X("facilityConstruction", "Construction"));
                    float total = Facilities.BuildMinutes(tier) * 60f, left = Facilities.MinutesLeft(f) * 60f;
                    Bar(1f - Mathf.Clamp01(left / Mathf.Max(1f, total)), "facility-bar-fill--build");
                    Text(body, "facility-text", string.Format(X("facilityLeft", "{0} left"), Crew.Duration(left * 1000f)));
                }
            }

            string refusal = null;
            bool offer = next <= Facilities.MaxTier && !building;   // under construction: the next tier waits until it is done
            if (offer)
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
                refusal = Facilities.Refusal(db, station);
            }
            else if (!building) Text(body, "facility-text", X("facilityMaxTier", "This facility is at its highest tier."));

            // The buttons.
            int room = System.Math.Max(0, Shop.FreeCargo(db));
            int canTake = f == null ? 0 : item == Facilities.CreditsItem ? (int)Facilities.Stored(db, f) : System.Math.Min((int)Facilities.Stored(db, f), room);
            collect.style.display = f != null ? DisplayStyle.Flex : DisplayStyle.None;
            collect.text = (canTake > 0 ? $"{Facilities.CollectText}  {Facilities.Amount(db, item, canTake)}" : Facilities.CollectText).OgCase();
            collect.SetEnabled(canTake > 0);
            buy.style.display = offer ? DisplayStyle.Flex : DisplayStyle.None;
            buy.text = (tier == 0 ? Facilities.BuildText : Facilities.UpgradeText).OgCase();
            buy.SetEnabled(refusal == null);
            back.text = Localization.Extra("hudBack", "BACK").OgCase();
            note.text = refusal ?? (f != null && item != Facilities.CreditsItem ? string.Format(X("facilityFree", "Free in your hold: {0} t"), room) : "");
            note.EnableInClassList("facility-note--warn", refusal != null);
            note.style.display = note.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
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
            var r = Box(body, "facility-row");
            Text(r, "facility-row-label", label);
            var v = Text(r, "facility-row-value", value);
            v.EnableInClassList("facility-row-value--missing", missing);
        }

        /// <summary>A row from this tier to the next ("68 t an hour  →  122 t an hour"); building: the first tier alone.</summary>
        void Change(string label, int tier, int next, System.Func<int, string> at) =>
            Row(label, tier == 0 ? at(next) : $"{at(tier)}  →  {at(next)}");

        void Collect()
        {
            int station = level.Station.index, n = Facilities.Collect(level.Database, station);
            menu.ShowToast(n > 0 ? Facilities.Collected(level.Database, n, Facilities.At(station).item) : Facilities.NothingCollected);
            menu.RefreshCredits();
            Build();
        }

        void Buy()
        {
            if (!Facilities.Buy(level.Database, level.Station.index)) return;
            menu.ShowToast(Facilities.BuiltToast);
            menu.RefreshCredits();
            Build();
        }
    }
}
