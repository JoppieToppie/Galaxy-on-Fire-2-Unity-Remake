// CrewScreen.cs
// Remake (the user's design 2026-11-29, SavedGameRules.Crew, Data.Crew): the station's Crew screen, from its own station
// button. The crew and hired guns in a list on the left; a picked pilot's ship takes the pad (Crew.BeginEdit puts it in
// the flown ship's place; a hired gun's: a stand-in with nothing mounted) and their card stands on the right, clear of
// the ship: face, level and its progress, skills, kills, time together, pay, hull and gear, with EQUIP SHIP (the hangar's
// Ship tab on their ship, StationMenu.EquipCrewShip), EXTEND (their contract, 60 minutes at once) and DISMISS (asks once); the ship framed in
// the middle by Inspect ship's camera (StationLevel.BeginInspect, without its overlay or controls). Closing puts
// the player's ship back. Built in code, styled by Crew.uss; a plain class driven by StationMenu like StatusWindow.

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public class CrewScreen
    {
        public static int ExtendMinutes => Crew.Rules.extendMinutes;

        readonly StationMenu menu;
        readonly StationLevel level;
        readonly VisualElement root, screen, card, cardHead, cardFace, stats, gear, actions;
        readonly ScrollView list;
        readonly Label title, note, cardName, cardSub, cardHelp, levelLabel;
        readonly VisualElement levelFill;
        readonly Button back, equip, hold, extend, dismiss, swap;
        readonly List<Button> rows = new List<Button>();
        /// <summary>The row picked: a crew member (0..), a hired gun (-1 - i), none = int.MinValue.</summary>
        int picked = int.MinValue;
        int dragId = -1;
        Vector2 dragLast;

        static string X(string key, string fallback) => Localization.Extra(key, fallback);

        public CrewScreen(StationMenu menu, StationLevel level, VisualElement root)
        {
            this.menu = menu;
            this.level = level;
            this.root = root;
            screen = new VisualElement { name = "crewScreen", pickingMode = PickingMode.Ignore };
            screen.AddToClassList("crew-screen");
            (root.Q("safeArea") ?? root).Add(screen);
            // The open middle turns the ship (a drag, as Inspect ship's: 0.005 rad a pixel, the orbit views' inversion) and the
            // wheel zooms; behind the panels, under the top bar (its Menu button stays reachable).
            var drag = new VisualElement { name = "crewDrag" };
            drag.AddToClassList("crew-drag");
            screen.Add(drag);
            drag.RegisterCallback<PointerDownEvent>(e => { dragId = e.pointerId; dragLast = e.position; drag.CapturePointer(e.pointerId); });
            drag.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerId != dragId || !drag.HasPointerCapture(e.pointerId)) return;
                Vector2 d = (Vector2)e.position - dragLast;
                dragLast = e.position;
                if (!level.Inspect.Active) return;
                d = Settings.OrbitTurn(d);
                level.Inspect.Turn(d.x * 0.005f, d.y * 0.005f);
            });
            drag.RegisterCallback<PointerUpEvent>(e => { if (e.pointerId == dragId) { drag.ReleasePointer(e.pointerId); dragId = -1; } });
            drag.RegisterCallback<WheelEvent>(e =>
            {
                if (!level.Inspect.Active || Mathf.Abs(e.delta.y) < 0.01f) return;
                level.Inspect.Zoom(Mathf.Pow(0.85f, -Mathf.Sign(e.delta.y)));
                e.StopPropagation();
            });

            var left = Panel("crew-panel--list");
            title = new Label { pickingMode = PickingMode.Ignore };
            title.AddToClassList("crew-title");
            title.AddToClassList("gof-semibold");
            left.Add(title);
            list = new ScrollView(ScrollViewMode.Vertical);
            list.AddToClassList("crew-list");
            list.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            left.Add(list);
            note = new Label { pickingMode = PickingMode.Ignore };
            note.AddToClassList("crew-note");
            left.Add(note);
            back = Action(left, "crew-back", () => Close());

            card = Panel("crew-panel--card");
            cardHead = new VisualElement { pickingMode = PickingMode.Ignore };
            cardHead.AddToClassList("crew-card-head");
            cardFace = new VisualElement { pickingMode = PickingMode.Ignore };
            cardFace.AddToClassList("crew-face");
            cardHead.Add(cardFace);
            var names = new VisualElement { pickingMode = PickingMode.Ignore };
            names.AddToClassList("crew-card-names");
            cardName = new Label { pickingMode = PickingMode.Ignore };
            cardName.AddToClassList("crew-card-name");
            cardName.AddToClassList("gof-semibold");
            cardSub = new Label { pickingMode = PickingMode.Ignore };
            cardSub.AddToClassList("crew-card-sub");
            names.Add(cardName);
            names.Add(cardSub);
            cardHead.Add(names);
            card.Add(cardHead);
            levelLabel = new Label { pickingMode = PickingMode.Ignore };
            levelLabel.AddToClassList("crew-level-label");
            card.Add(levelLabel);
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("crew-level-bar");
            levelFill = new VisualElement { pickingMode = PickingMode.Ignore };
            levelFill.AddToClassList("crew-level-fill");
            bar.Add(levelFill);
            card.Add(bar);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("crew-card-scroll");
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            stats = new VisualElement { pickingMode = PickingMode.Ignore };
            stats.AddToClassList("crew-stats");
            scroll.Add(stats);
            gear = new VisualElement { pickingMode = PickingMode.Ignore };
            gear.AddToClassList("crew-gear");
            scroll.Add(gear);
            cardHelp = new Label { pickingMode = PickingMode.Ignore };
            cardHelp.AddToClassList("crew-help");
            scroll.Add(cardHelp);
            card.Add(scroll);
            actions = new VisualElement { pickingMode = PickingMode.Ignore };
            actions.AddToClassList("crew-actions");
            card.Add(actions);
            var top = new VisualElement { pickingMode = PickingMode.Ignore };
            top.AddToClassList("crew-actions-row");
            actions.Add(top);
            equip = Action(top, "crew-action--equip", Equip);
            hold = Action(top, "crew-action--hold", Hold);
            var pair = new VisualElement { pickingMode = PickingMode.Ignore };
            pair.AddToClassList("crew-actions-row");
            actions.Add(pair);
            extend = Action(pair, "crew-action--extend", Extend);
            dismiss = Action(pair, "crew-action--dismiss", Dismiss);
            var third = new VisualElement { pickingMode = PickingMode.Ignore };
            third.AddToClassList("crew-actions-row");
            actions.Add(third);
            swap = Action(third, "crew-action--swap", Swap);   // the user's wish: give them your ship (theirs is yours)
        }

        VisualElement Panel(string cls)
        {
            var p = new VisualElement();
            p.AddToClassList("crew-panel");
            p.AddToClassList(cls);
            screen.Add(p);
            return p;
        }

        Button Action(VisualElement parent, string cls, System.Action action)
        {
            var b = new Button();
            b.AddToClassList("crew-action");
            b.AddToClassList(cls);
            b.AddToClassList("gof-semibold");
            b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            b.clicked += () => { menu.PlayRelease(); action(); };
            parent.Add(b);
            return b;
        }

        public bool IsOpen => root.ClassListContains("crew-open");

        /// <summary>The screen, with 'select' picked (else the first row).</summary>
        public void Open(CrewMember select = null)
        {
            root.AddToClassList("crew-open");
            picked = select != null ? Session.CrewMembers.IndexOf(select) : int.MinValue;
            Build();
        }

        public void Close()
        {
            if (!IsOpen) return;
            root.RemoveFromClassList("crew-open");
            EndPreview();
            menu.OnCrewClosed();
        }

        /// <summary>Leaves for the hangar with the picked pilot's ship kept in place (EQUIP SHIP).</summary>
        void CloseKeepingShip()
        {
            root.RemoveFromClassList("crew-open");
            if (level.Inspect.Active) level.EndInspect();
        }

        /// <summary>Keyboard / controller: the rows, then the card's buttons, then Back.</summary>
        public VisualElement[] NavItems()
        {
            var items = new List<VisualElement>(rows);
            foreach (var b in new[] { equip, hold, extend, dismiss, swap })
                if (b.resolvedStyle.display != DisplayStyle.None && b.enabledSelf && actions.resolvedStyle.display != DisplayStyle.None && card.resolvedStyle.display != DisplayStyle.None) items.Add(b);
            items.Add(back);
            return items.ToArray();
        }

        public void RefreshTexts() { if (IsOpen) Build(); }

        void Build()
        {
            var db = level.Database;
            title.text = X("crewTab", "Crew").UiCaps();
            back.text = Localization.Extra("hudBack", "BACK").OgCase();
            rows.Clear();
            list.Clear();
            for (int i = 0; i < Session.Wingmen.Count; i++) AddRow(-1 - i);
            for (int k = 0; k < Session.CrewMembers.Count; k++) AddRow(k);
            // the user's wish: the free places as rows of their own (no count, no "n free" line)
            for (int n = Crew.FreeSlots; n > 0; n--) AddEmptyRow();
            note.style.display = DisplayStyle.None;
            if (!Valid(picked)) picked = Session.CrewMembers.Count > 0 ? 0 : Session.Wingmen.Count > 0 ? -1 : int.MinValue;
            Pick(picked, false);
        }

        static bool Valid(int row) => row >= 0 ? row < Session.CrewMembers.Count : row != int.MinValue && -1 - row < Session.Wingmen.Count;

        void AddRow(int row)
        {
            var m = row >= 0 ? Session.CrewMembers[row] : null;
            int ship = m != null ? m.ship : Traffic.HiredGunShip(level.Database, -1 - row);
            var b = new Button { focusable = true };
            b.AddToClassList("crew-row");
            var face = new VisualElement { pickingMode = PickingMode.Ignore };
            face.AddToClassList("crew-row-face");
            b.Add(face);
            if (m != null) Portrait.Show(face, m.portrait, false);
            else if (Session.WingmanPortrait != null && Session.WingmanPortrait.Length == 5) Portrait.Show(face, Session.WingmanPortrait, false);
            var texts = new VisualElement { pickingMode = PickingMode.Ignore };
            texts.AddToClassList("crew-row-texts");
            var name = new Label(m != null ? m.name : Session.Wingmen[-1 - row]) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("crew-row-name");
            name.AddToClassList("gof-semibold");
            var sub = new Label(m != null ? $"{Crew.Title(m)}  ·  {Localization.Get(321)} {m.Level}  ·  {ShipName(ship)}" : $"{X("crewHiredGun", "Hired gun")}  ·  {ShipName(ship)}") { pickingMode = PickingMode.Ignore };
            sub.AddToClassList("crew-row-sub");
            texts.Add(name);
            texts.Add(sub);
            b.Add(texts);
            var time = new Label(m == null ? Crew.Duration(Session.WingmanContractMs) : m.Paid ? Crew.Duration(m.paidMs) : X("crewUnpaidShort", "UNPAID").OgCase()) { pickingMode = PickingMode.Ignore };
            time.AddToClassList("crew-row-time");
            time.AddToClassList("gof-semibold");
            time.EnableInClassList("crew-row-time--low", m != null && (!m.Paid || m.paidMs < Crew.LowPayMs));
            b.Add(time);
            b.userData = row;
            b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            b.clicked += () => Pick(row, true);
            b.RegisterCallback<FocusInEvent>(_ =>
            {
                if (picked != row) Pick(row, false);
                if (b.panel != null) list.ScrollTo(b);
            });
            rows.Add(b);
            list.Add(b);
        }

        /// <summary>A free place: an empty frame saying where pilots are found (not selectable).</summary>
        void AddEmptyRow()
        {
            var e = new VisualElement { pickingMode = PickingMode.Ignore };
            e.AddToClassList("crew-row");
            e.AddToClassList("crew-row--empty");
            var face = new VisualElement { pickingMode = PickingMode.Ignore };
            face.AddToClassList("crew-row-face");
            face.AddToClassList("crew-row-face--empty");
            e.Add(face);
            var texts = new VisualElement { pickingMode = PickingMode.Ignore };
            texts.AddToClassList("crew-row-texts");
            var name = new Label(X("crewEmptySlot", "Free place")) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("crew-row-name");
            name.AddToClassList("gof-semibold");
            var sub = new Label(X("crewEmptySlotHelp", "Pilots for hire wait in the Space Lounges.")) { pickingMode = PickingMode.Ignore };
            sub.AddToClassList("crew-row-sub");
            texts.Add(name);
            texts.Add(sub);
            e.Add(texts);
            list.Add(e);
        }

        static string ShipName(int ship) => ship >= 0 ? ItemInfo.ShipName(ship) : "-";

        void Pick(int row, bool sound)
        {
            picked = row;
            foreach (var r in rows) r.EnableInClassList("crew-row--selected", r.userData is int i && i == row);
            if (!Valid(row)) { card.style.display = DisplayStyle.None; EndPreview(); return; }
            card.style.display = DisplayStyle.Flex;
            var m = row >= 0 ? Session.CrewMembers[row] : null;
            int ship = m != null ? m.ship : Traffic.HiredGunShip(level.Database, -1 - row);
            bool changed = Preview(m, ship);
            // the user's wish: the ship in the middle of the screen, as Inspect ship frames it (its camera only: no overlay or
            // controls, StationMenu leaves its input alone while this screen is open); begun again on each new hull
            level.InspectFrameX = 0.5f;
            if (changed || !level.Inspect.Active)
            {
                level.EndInspect();
                level.BeginInspect();
            }
            FillCard(m, row, ship);
        }

        /// <summary>Their ship on the pad in the flown ship's place (EndPreview puts the player's back).</summary>
        bool Preview(CrewMember m, int ship)
        {
            var db = level.Database;
            if (m != null)
            {
                if (Crew.EditingMember == m) return false;
                Crew.BeginEdit(db, m);
                level.ReplacePlayerShip(Session.ShipIndex);
                return true;
            }
            if (ship < 0 || Crew.EditingMember != null && Crew.EditingMember.id < 0 && Crew.EditingMember.ship == ship) return false;
            Crew.BeginEdit(db, new CrewMember { id = -1, ship = ship });
            level.ReplacePlayerShip(ship);
            return true;
        }

        void EndPreview()
        {
            if (level.Inspect.Active) level.EndInspect();   // the hangar camera back
            if (Crew.Editing == null) return;
            Crew.EndEdit();
            level.ReplacePlayerShip(Session.ShipIndex);
        }

        void FillCard(CrewMember m, int row, int ship)
        {
            var db = level.Database;
            stats.Clear();
            gear.Clear();
            if (m == null)
            {
                int i = -1 - row;
                cardFace.Clear();
                if (Session.WingmanPortrait != null && Session.WingmanPortrait.Length == 5) Portrait.Show(cardFace, Session.WingmanPortrait, false);
                cardName.text = Session.Wingmen[i];
                cardSub.text = X("crewHiredGun", "Hired gun");
                levelLabel.style.display = DisplayStyle.None;
                levelFill.parent.style.display = DisplayStyle.None;
                Stat(X("crewContract", "Paid time"), Crew.Duration(Session.WingmanContractMs));
                Section(ShipName(ship));
                Stat(X("crewGun", "Gun"), ItemInfo.ItemName(GoF2Remake.Flight.NpcTables.GunItem(Session.WingmanRace)));
                cardHelp.text = X("crewHiredGunHelp", "A bar contract: they fly with you until their time is up and say goodbye at the next docking. Their ship and gear are their own.");
                actions.style.display = DisplayStyle.None;
                return;
            }
            cardFace.Clear();
            Portrait.Show(cardFace, m.portrait, false);
            cardName.text = m.name;
            cardSub.text = Crew.Title(m);   // (the ship has its own section below the pilot's)
            int lvl = m.Level;
            levelLabel.style.display = DisplayStyle.Flex;
            levelFill.parent.style.display = DisplayStyle.Flex;
            levelLabel.text = lvl >= Crew.MaximumLevel ? $"{Localization.Get(321)} {lvl}"
                : $"{Localization.Get(321)} {lvl}   ·   {Mathf.FloorToInt(Crew.Progress(m) * 100f)} %";
            levelFill.style.width = Length.Percent(Crew.Progress(m) * 100f);
            Stat(X("crewGunnery", "Gunnery"), $"{m.gunnery} / {Crew.MaximumSkill}");
            Stat(X("crewPiloting", "Piloting"), $"{m.piloting} / {Crew.MaximumSkill}");
            Stat(X("crewNerve", "Nerve"), $"{m.nerve} / {Crew.MaximumSkill}");
            Stat(Localization.Get(176), m.kills.ToString());
            Stat(X("crewTogether", "Flown together"), Crew.Duration(m.flownMs));
            Stat(X("crewContract", "Paid time"), m.Paid ? Crew.Duration(m.paidMs) : string.Format(X("crewLeavesIn", "Unpaid, leaves in {0}"), Crew.Duration(m.graceMs)));
            float loyalty = Crew.Loyalty(m);
            Stat(X("crewWage", "Wage"), string.Format(X("crewPerMinute", "{0} / min"), ItemInfo.Credits(Crew.WagePerMinute(lvl, m)))
                                    + (loyalty >= 0.01f ? $"  (-{Mathf.RoundToInt(loyalty * 100f)} %)" : ""));
            // the user's wish: what belongs to the ship apart from the pilot
            Section(ShipName(ship));
            ShipStats(db, m);
            ItemInfo.AddEquipmentLines(gear, m.equipment);
            cardHelp.text = X("crewSkillsHelpShort", "Skills grow with use at each level. Pay drops the longer you fly together.")
                            + " " + X("crewHoldHelp", "Their hold is their own: what they mine and collect goes in, their missiles reload from it, and it is lost if they die.");
            actions.style.display = DisplayStyle.Flex;
            equip.text = X("crewEquip", "EQUIP SHIP").OgCase();
            hold.text = string.Format(X("crewHoldButton", "HOLD  ·  {0} / {1} t"), Crew.HoldLoad(m), Crew.HoldOf(db, m)).OgCase();
            int price = Crew.BlockPrice(lvl, ExtendMinutes, m);
            int fits = Crew.ExtendableMinutes(m, ExtendMinutes);   // capped at Crew.MaxPaidMinutes
            if (fits > 0) price = Crew.BlockPrice(lvl, fits, m);
            extend.text = fits > 0 ? string.Format(X("crewExtendButton", "EXTEND +{0} MIN  ·  {1}"), fits, ItemInfo.Credits(price)).OgCase()
                                   : X("crewFullyPaid", "FULLY PAID").OgCase();
            extend.EnableInClassList("crew-action--expensive", fits > 0 && price > Session.Credits);
            dismiss.text = X("crewDismiss", "Dismiss").UiCaps();
            swap.text = X("crewSwapShips", "SWAP SHIPS WITH YOU").OgCase();
        }

        /// <summary>The ship's rows (the user's wish: more than its armour): the hangar's (armour with the plating, cargo, the
        /// slots, handling, value), then its shield and fire power as the Status window counts the player's (569).</summary>
        void ShipStats(Database db, CrewMember m)
        {
            var s = db.Ship(m.ship);
            if (s == null) return;
            string armorLabel = Localization.Get(165), priceLabel = Localization.Get(132);
            string cargoLabel = Localization.Get(166);
            foreach (var (label, value) in ItemInfo.ShipStats(s, 0, m.mods))
                if (label != priceLabel && value != "0")   // (its value means little here; no empty slot kinds)
                    Stat(label, label == armorLabel ? Crew.ShipArmor(db, m).ToString()
                              : label == cargoLabel ? $"{Crew.HoldLoad(m)} / {Crew.HoldOf(db, m)} t" : value);   // (their own hold's load)
            var shield = m.equipment.Select(e => db.Item(e.item)).FirstOrDefault(i => i != null && i.categoryId == 9);
            Stat(Localization.Get(221 + 9), shield != null ? shield.Attr(18).ToString() : "-");
            float dps = 0f;
            foreach (var e in m.equipment)
                if (db.Item(e.item) is ItemData it && it.TypeId == 0 && it.Attr(11) > 0) dps += it.Attr(9) * 1000f / it.Attr(11);
            Stat(Localization.Get(569), Mathf.RoundToInt(dps).ToString());
        }

        /// <summary>A heading in the card: "SHIP  ·  name".</summary>
        void Section(string name)
        {
            var h = new Label($"{X("crewShip", "Ship")}  ·  {name}".UiCaps()) { pickingMode = PickingMode.Ignore };
            h.AddToClassList("crew-section");
            h.AddToClassList("gof-semibold");
            stats.Add(h);
        }

        void Stat(string label, string value)
        {
            var r = new VisualElement { pickingMode = PickingMode.Ignore };
            r.AddToClassList("crew-stat");
            var l = new Label(label) { pickingMode = PickingMode.Ignore };
            l.AddToClassList("crew-stat-label");
            var v = new Label(value) { pickingMode = PickingMode.Ignore };
            v.AddToClassList("crew-stat-value");
            v.AddToClassList("gof-semibold");
            r.Add(l);
            r.Add(v);
            stats.Add(r);
        }

        CrewMember Picked => picked >= 0 && picked < Session.CrewMembers.Count ? Session.CrewMembers[picked] : null;

        void Equip()
        {
            var m = Picked;
            if (m == null) return;
            CloseKeepingShip();
            menu.EquipCrewShip(m);
        }

        void Hold()
        {
            var m = Picked;
            if (m == null) return;
            root.RemoveFromClassList("crew-open");
            EndPreview();   // the player's own ship on the pad: the hold mode moves goods, it doesn't equip
            menu.OpenCrewHold(m);
        }

        void Extend()
        {
            var m = Picked;
            if (m == null) return;
            int fits = Crew.ExtendableMinutes(m, ExtendMinutes);
            if (fits <= 0) { menu.ShowToast(string.Format(X("crewPaidCap", "{0} is paid for the most there is: {1}."), m.name, Crew.Duration(Crew.MaxPaidMinutes * 60000f))); return; }
            int price = Crew.BlockPrice(m.Level, fits, m);
            if (!Crew.Extend(m, ExtendMinutes)) { menu.ShowToast(Localization.Get(203).Replace("#C", ItemInfo.Credits(price - Session.Credits))); return; }
            menu.PlayClip(menu.shopBuy);
            menu.RefreshCredits();
            menu.ShowToast(string.Format(X("crewToppedUp", "{0}: {1} of paid flight time."), m.name, Crew.Duration(m.paidMs)));
            Build();
        }

        /// <summary>The player's ship (its mods and gear) for theirs (Hangar.SwapWithCrew), asked first.</summary>
        void Swap()
        {
            var m = Picked;
            if (m == null) return;
            EndPreview();   // the player's own ship in Session again
            var h = new Hangar(level.Database, level.Stock);
            var r = h.CanSwapWithCrew(m, out bool theirs);
            if (r != Hangar.Result.Ok)
            {
                menu.ShowToast(r == Hangar.Result.Passengers ? Localization.Get(336)
                    : r == Hangar.Result.SameShip ? X("crewSwapSame", "You already fly the same type of ship.")
                    : r == Hangar.Result.HoldFull ? string.Format(theirs ? X("crewSwapTheirCargo", "{0}'s cargo doesn't fit in your ship's hold.")
                                                                         : X("crewSwapYourCargo", "Your cargo doesn't fit in {0}'s ship's hold."), m.name)
                    : X("crewSwapNot", "You can't swap ships now."));
                Pick(picked, false);
                return;
            }
            menu.ShowDialog(string.Format(X("crewSwapText", "Swap ships with {0}? You take their {1} with its gear, they take your {2} with yours. Your cargo stays in your hold."),
                                          m.name, ShipName(m.ship), ShipName(Session.ShipIndex)), () =>
            {
                EndPreview();   // (the card previews their ship again while the question is open)
                if (!h.SwapWithCrew(m)) { Pick(picked, false); return; }
                level.ReplacePlayerShip(Session.ShipIndex);
                menu.ShowToast(string.Format(X("crewSwapped", "You now fly the {0}; {1} flies your {2}."), ShipName(Session.ShipIndex), m.name, ShipName(m.ship)));
                Build();
            });
            Pick(picked, false);
        }

        void Dismiss()
        {
            var m = Picked;
            if (m == null) return;
            string where = KaamoClub.HasStorage && !KaamoClub.HasShip(m.ship)
                ? KaamoClub.HomeIsValkyrie ? X("crewDismissValkyrie", "Their ship and its gear go to the Valkyrie.") : X("crewDismissKaamo", "Their ship and its gear go to the Kaamo Club.")
                : X("crewDismissSold", "Their ship and its gear are sold for you at half price.");
            long refund = Crew.Refund(m);
            if (refund > 0) where += " " + string.Format(X("crewDismissRefund", "Their unused paid time is refunded: {0}."), ItemInfo.Credits(refund));
            menu.ShowDialog(string.Format(X("crewDismissText", "Dismiss {0} for good? {1}"), m.name, where), () =>
            {
                EndPreview();
                string text = Crew.Leave(level.Database, m);
                picked = int.MinValue;
                menu.RefreshCredits();
                Build();
                menu.ShowToast(text);
            });
        }
    }
}
