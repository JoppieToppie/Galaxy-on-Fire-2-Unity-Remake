// PauseMenuPages.cs
// PauseMenu: the pause menu's pages (part of the partial PauseMenu; its fields are in PauseMenu.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace GoF2Remake.UI
{
    public partial class PauseMenu
    {
        void Show(Page p)
        {
            if (p == Page.Debug && !Cheats.PageShown)
            {
                Show(Page.Main);
                return;
            }
            if (p != Page.Report && p != Page.ReportBusy && p != Page.ReportDone) LeaveReport();
            else StopReportTyping();   // the form's field goes with the page
            page = p;
            panel.RemoveFromClassList("pause-panel--wide");   // the Debug page's
            accent.style.display = DisplayStyle.None;
            if (options != null) { options.Root.RemoveFromHierarchy(); options = null; }
            panel.style.display = StyleKeyword.Null;
            var oldBody = body;   // a new body per page: FitToContent only grows a scroll view
            body = NewBody();
            oldBody.parent?.Insert(oldBody.parent.IndexOf(oldBody), body);
            oldBody.RemoveFromHierarchy();
            pagePrompts?.RemoveFromHierarchy();
            pagePrompts = null;
            items.Clear();
            actions.Clear();
            scroll = null;
            index = 0;
            switch (p)
            {
                case Page.Main:
                    title.text = T(40);
                    Item(T(41), Close);
                    // MenuTouchWindow mode 1: Missions from campaign 16, the cargo hold from 2. The original leaves Missions
                    // out in the alien orbit; the remake keeps it (the objective is needed there too).
                    // MenuTouchWindow::MenuTouchWindow 0x14816c: neither in the Supernova Challenge (mission type 0xb7).
                    int cm = SupernovaChallenge.Active ? 0 : Session.WorldIndex;
                    if (cm >= 16) Item(T(129), () => Show(Page.Missions));
                    if (cm >= 2) Item(T(166), () => Show(Page.Cargo));
                    Item(T(31), () => Show(Page.Options));
                    if (Modding.ModScripts.HandbookArticles().Length > 0) Item(Modding.ModScripts.HandbookTitle(), () => Show(Page.Handbook));
                    // Remake: the Debug page once the main menu's Debug panel has been opened (Cheats); in multiplayer only
                    // when the session allows it.
                    if (Cheats.PageShown) Item(Localization.Extra("debugTitle", "Debug").UiCaps(), () => Show(Page.Debug));
                    var campaign = level != null ? level.Campaign : null;
                    if (campaign != null && campaign.CanSkipCutscene) Item(T(395), () => { Close(); campaign.SkipCutscene(); });
                    // MGame::setCinematicMode: not while a cutscene holds the camera.
                    if (Photo != null && level != null && !level.Cutscene) Item(T(59), () => Show(Page.Photo));
                    // Remake: Movie mode, the screen recorder and its clips under one entry (the user's request).
                    if (MovieAvailable || ScreenRecorder.Supported)
                        Item(Localization.Extra("sectionGraphicsRecording", "Recording").UiCaps(), () => Show(Page.Recording));
                    // Remake: a Mod Builder test flight goes back to the builder's hangar instead (Modding.ModBuilder).
                    if (Modding.ModBuilder.TestFlying)
                        Item(Localization.Extra("mbBackToBuilder", "Back to Mod Builder").UiCaps(), () => { Close(); Modding.ModBuilder.EndTestFlight(false); });
                    else if (Modding.ModBuilder.PlayTesting)   // a play test: back to the builder's hangar
                        Item(Localization.Extra("mbBackToBuilder", "Back to Mod Builder").UiCaps(), () => { Close(); ModBuilderPlay.End(); });
                    else Item(T(522), () => Show(Page.Quit));
                    // Remake: an issue report with a screenshot, the log, the mods and the game (PauseMenuReport); last, under
                    // the original's entries.
                    Item(Localization.Extra("issueTitle", "Report an issue").UiCaps(), BeginReport);
                    // Interface style Original: the entries numbered "1.", "2.", ... like the original's menu windows.
                    if (Settings.OriginalUi)
                        for (int i = 0; i < items.Count; i++)
                            if (items[i] is Button nb) nb.text = $"{i + 1}. {nb.text}";
                    break;
                case Page.Handbook:
                    title.text = Modding.ModScripts.HandbookTitle();
                    BuildHandbook();
                    break;
                case Page.Photo:
                    backdrop.RemoveFromClassList("pause-backdrop--shown");
                    Photo.Enter(level);
                    if (!Photo.Active && inspectOnly) { Close(); return; }   // Remake: Inspect ship (OpenInspect)
                    if (!Photo.Active) { backdrop.AddToClassList("pause-backdrop--shown"); Show(Page.Main); }
                    return;
                case Page.Choice:
                    title.text = choiceTitle ?? "";
                    finishReveal = null;
                    if (choiceEntries != null)
                    {
                        // Remake: a menu of every option at once (the Mining Plant's); Back takes the last entry.
                        if (choiceSections != null) foreach (var section in choiceSections) BuildSection(section);
                        InfoSound?.Invoke();
                        var gap = new VisualElement { pickingMode = PickingMode.Ignore };   // the actions apart from the lists
                        gap.AddToClassList("menu-section-gap");
                        body.Add(gap);
                        foreach (var (label, action) in choiceEntries)
                        {
                            var act = action;
                            Item(label, () => { Close(); act?.Invoke(); });
                            // centred like the first and last, whose A / B prompts centre them (InputGlyph.PadPrompt)
                            items[items.Count - 1].style.unityTextAlign = TextAnchor.MiddleCenter;
                        }
                        if (items.Count > 1) InputGlyph.PadPrompt(items[0] as Button, PadButton.A, true);
                        InputGlyph.PadPrompt(items[items.Count - 1] as Button, PadButton.B);
                        break;
                    }
                    if (sorting != null) BuildSorting(); else Text(choiceText);
                    if (sorting == null) InfoSound?.Invoke();   // a sorting has its own sounds (SortingSound)
                    Item((choiceYes ?? Localization.Extra("ok", "OK").OgCase()).UiCaps(), () =>
                    {
                        if (finishReveal != null) { finishReveal(); return; }   // a sorting's lots still showing: the rest at once
                        Close(); var a = choiceOnYes; choiceOnYes = choiceOnNo = null; a?.Invoke();
                    });
                    InputGlyph.PadPrompt(items[items.Count - 1] as Button, PadButton.A, true);
                    if (choiceNo != null)
                    {
                        Item(choiceNo.UiCaps(), () => { Close(); var a = choiceOnNo; choiceOnYes = choiceOnNo = null; a?.Invoke(); });
                        InputGlyph.PadPrompt(items[items.Count - 1] as Button, PadButton.B);
                        // Modified: a titled question (the Supernova Challenge's end) has Yes and No side by side, as the
                        // original's ChoiceWindow; left / right move between them (TickKeys).
                        if (choiceTitle != null)
                        {
                            var row = new VisualElement { pickingMode = PickingMode.Ignore };
                            row.style.flexDirection = FlexDirection.Row;
                            row.style.justifyContent = Justify.Center;
                            row.style.marginTop = 12f;
                            body.Add(row);
                            foreach (var b in new[] { items[items.Count - 2], items[items.Count - 1] })
                            {
                                row.Add(b);
                                b.style.flexGrow = 1f;
                                b.style.flexBasis = 0f;
                                b.style.marginLeft = b.style.marginRight = 8f;
                                b.style.unityTextAlign = TextAnchor.MiddleCenter;
                            }
                        }
                    }
                    break;
                case Page.Quit:
                    title.text = T(522);
                    Text(Localization.Get(523));
                    InfoSound?.Invoke();
                    Item(T(134), () => { Close(); backToMenu?.Invoke(); });
                    InputGlyph.PadPrompt(items[items.Count - 1] as Button, PadButton.A, true);
                    Item(T(135), () => Show(Page.Main));
                    InputGlyph.PadPrompt(items[items.Count - 1] as Button, PadButton.B);
                    index = 1;
                    break;
                case Page.Recording:
                    // Remake: Movie mode (MovieMode, single player: the menu closes, the scene stays still for setting up),
                    // the built-in screen recorder (ScreenRecorder: the menu closes and the game is recorded) and its clips.
                    title.text = Localization.Extra("sectionGraphicsRecording", "Recording").UiCaps();
                    // Start / Stop recording first (the user's request), then Movie mode, then the clips.
                    if (ScreenRecorder.Supported)
                    {
                        if (ScreenRecorder.Recording)
                            Item(Localization.Extra("pauseRecordStop", "Stop recording").UiCaps() + "  " + ClipLibrary.Duration(ScreenRecorder.Seconds),
                                 () => { ScreenRecorder.Stop(); Show(Page.Recording); });
                        else Item(Localization.Extra("pauseRecordStart", "Start recording").UiCaps(), () => { Close(); ScreenRecorder.Begin(); });
                    }
                    if (MovieAvailable)
                        Item(Localization.Extra("movieMenu", "Movie mode").UiCaps(), () => { var l = level; Close(); OpenMovie(l); });
                    if (ScreenRecorder.Supported)
                        Item(Localization.Extra("recordedClips", "Recorded clips").UiCaps(), ScreenRecorder.ShowClips);
                    BackItem(() => Show(Page.Main));
                    break;
                case Page.Missions:
                    title.text = T(129);
                    BuildMissions();
                    BackItem(() => Show(Page.Main));
                    break;
                case Page.Cargo:
                    title.text = T(166);
                    BuildCargo();
                    BackItem(() => Show(Page.Main));
                    break;
                case Page.Jettison:
                    title.text = Localization.Extra("cargoJettison", "Jettison").UiCaps();
                    BuildJettison();
                    BackItem(() => Show(Page.Cargo));
                    break;
                case Page.Options:
                    BuildOptions();
                    return;
                case Page.Report:
                    title.text = Localization.Extra("issueTitle", "Report an issue").UiCaps();
                    BuildReport();
                    BackItem(() => Show(Page.Main));
                    break;
                case Page.ReportBusy:
                    title.text = Localization.Extra("issueTitle", "Report an issue").UiCaps();
                    BuildReportBusy();
                    break;
                case Page.ReportDone:
                    title.text = Localization.Extra("issueTitle", "Report an issue").UiCaps();
                    BuildReportDone();
                    BackItem(() => Show(Page.Main));
                    break;
                case Page.Debug:
                    title.text = Localization.Extra("debugTitle", "Debug").UiCaps();
                    accent.style.display = DisplayStyle.Flex;
                    BuildDebug();
                    BackItem(() => Show(Page.Main));
                    items[items.Count - 1].AddToClassList("debug-back");   // at the bottom left, as the Options page's
                    break;
            }
            // Rework (docs/UI-DESIGN.md "Button prompts"): the page's keys under it, outside its scrolling body, in the divided
            // row the Options page has (the Debug page's with its tabs and left / right; a question's answers carry their own
            // A / B).
            if (p != Page.Choice && p != Page.Quit && p != Page.ReportBusy)
            {
                pagePrompts = p == Page.Debug ? MenuKeys.DebugPrompts() : MenuKeys.Bar(MenuKeys.Rows.Select | MenuKeys.Rows.Confirm | MenuKeys.Rows.Back);
                pagePrompts.AddToClassList("prompt-bar--row");
                pagePrompts.AddToClassList("prompt-bar--stacked");   // Modified: label under the keys, centred (GoF2InputGlyphs.uss)
                panel.Add(pagePrompts);
            }
            Highlight();
        }


        /// <summary>The "‹ Back" entry, with B on it for a controller (InputGlyph.PadPrompt).</summary>
        string handbookSearch = "";

        void BuildHandbook()
        {
            var search = new TextField { value = handbookSearch };
            search.label = "Search";
            body.Add(search);
            var results = new VisualElement();
            body.Add(results);
            void Refresh()
            {
                results.Clear();
                items.Clear();
                actions.Clear();
                foreach (var article in Modding.ModScripts.HandbookArticles(handbookSearch))
                {
                    var a = article;
                    var label = new Label(a.title + (string.IsNullOrEmpty(a.category) ? "" : " | " + a.category));
                    label.style.whiteSpace = WhiteSpace.Normal;
                    results.Add(label);
                    var content = new Label(World.FlightHints.KeyTokens(a.text));
                    content.style.whiteSpace = WhiteSpace.Normal;
                    results.Add(content);
                    var ack = new Button { text = Modding.ModScripts.HandbookArticleSeen(a.mod, a.id) ? "ACKNOWLEDGED" : "ACKNOWLEDGE" };
                    Action acknowledge = () => { Modding.ModScripts.AcknowledgeHandbookArticle(a.mod, a.id); ack.text = "ACKNOWLEDGED"; };
                    ack.clicked += acknowledge;
                    ack.AddToClassList("autopilot-menu-item");
                    results.Add(ack);
                    items.Add(ack);
                    actions.Add(acknowledge);
                }
                var back = new Button(() => Show(Page.Main)) { text = "BACK" };
                back.AddToClassList("autopilot-menu-item");
                results.Add(back);
                items.Add(back);
                actions.Add(() => Show(Page.Main));
                index = 0;
                Highlight();
            }
            search.RegisterValueChangedCallback(e => { handbookSearch = e.newValue; Refresh(); });
            Refresh();
        }
        /// <summary>The "‹ Back" entry, with B on it for a controller (InputGlyph.PadPrompt).</summary>
        void BackItem(Action action)
        {
            Item("‹  " + T(170), action);
            InputGlyph.PadPrompt(items[items.Count - 1] as Button, PadButton.B);
        }
        /// <summary>Rework: a page's body scrolls when it is taller than the panel (a 720-unit-high screen at a large text
        /// size: the last entries and the prompts went under the screen's edge): as tall as its content, shrunk by the panel's
        /// 86 %, the selection kept in view (Highlight).</summary>
        static ScrollView NewBody()
        {
            var sv = new ScrollView(ScrollViewMode.Vertical)
            {
                horizontalScrollerVisibility = ScrollerVisibility.Hidden,
                verticalScrollerVisibility = ScrollerVisibility.Hidden,
            };
            sv.AddToClassList("pause-body");
            FitToContent(sv, float.MaxValue);
            return sv;
        }
        void Item(string text, Action action)
        {
            var b = new Button { text = text, focusable = false };
            b.AddToClassList("autopilot-menu-item");
            b.AddToClassList("gof-semibold");
            b.clicked += action;
            body.Add(b);
            items.Add(b);
            actions.Add(action);
        }
        Label Text(string text, string cls = "pause-text")
        {
            var l = new Label(text) { pickingMode = PickingMode.Ignore };
            l.AddToClassList(cls);
            (scroll != null ? (VisualElement)scroll : body).Add(l);
            return l;
        }
        ScrollView Scroll()
        {
            scroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            scroll.AddToClassList("pause-scroll");
            // A ScrollView doesn't grow with its content: size it to the content, up to 560 px, then it scrolls.
            FitToContent(scroll, 560f);
            body.Add(scroll);
            return scroll;
        }
        /// <summary>Sizes a ScrollView to its content, up to 'max'. Only ever grows (a page builds a new one each time): the
        /// content's height also follows the view's (in 7000.0.0a10 it alternated between two heights 2 px apart as each set
        /// the other), so following it both ways never settled ("Layout update failed to stabilize", ~2000 errors per page).</summary>
        static void FitToContent(ScrollView sv, float max)
        {
            float set = 0f;
            sv.contentContainer.RegisterCallback<GeometryChangedEvent>(e =>
            {
                // Rework: never more than half the screen's height, so the title, the buttons and the prompts stay on a
                // short panel (720 units on a phone or at a large interface size: 560 pushed Back off the bottom).
                float screen = sv.panel != null ? sv.panel.visualTree.layout.height : 0f;
                float limit = screen > 0f && max < float.MaxValue ? Mathf.Min(max, screen * 0.5f) : max;   // the Debug page: the panel's own limit
                float want = Mathf.Min(limit, Mathf.Ceil(e.newRect.height));
                if (want <= set + 0.5f) return;
                set = want;
                sv.style.height = want;
            });
        }
        /// <summary>MissionsWindow's two panels as text: the story objective and the freelance offer.</summary>
        void BuildMissions()
        {
            var db = level != null ? level.Database : null;
            Scroll();
            Text(T(555), "pause-heading");
            bool story = !Session.FreePlay && Story.Step != null && Story.Step.objectiveText >= 0 && db != null;   // as MissionsWindow
            Text(story ? Story.ObjectiveText(db) : Localization.Extra("missionsNoStory", "No story mission right now."));
            Text(T(556), "pause-heading");
            var m = Freelance.Mission;
            if (Freelance.Active && db != null)
            {
                string station = db.Stations.Find(s => s.index == m.clientStation)?.name ?? "";
                Text($"{m.clientName} · {station} · {m.Name}", "pause-subheading");
                Text(MissionsWindow.FreelanceText(db, m));
            }
            else Text(Localization.Extra("missionsNoFreelance", "No mission taken. The visitors in a Space Lounge offer work."));
            if (db != null && ((!Session.FreePlay && Session.CampaignMission >= WantedBoard.StorylineFirst) || db.Wanted.Exists(w => w.IsMod))) BuildWanted(db);
        }
        /// <summary>Remake: the Most Wanted criminals on the move (the board itself is only in the stations' Missions window,
        /// WantedWindow): name, bounty, where last seen and where they travel to.</summary>
        void BuildWanted(Database db)
        {
            Text(T(3219), "pause-heading");
            string Place(int station)
            {
                var st = db.Stations.Find(x => x.index == station);
                return st == null ? T(3229) : $"{st.name} ({st.systemName})";
            }
            int shown = 0;
            foreach (var w in db.Wanted)
            {
                var state = WantedBoard.State(db, w.index);
                if (state == null || !state.active || state.terminated || w.Hunted && !WantedHunt.On) continue;
                Text($"{ItemInfo.TaggedWantedName(w)} · {T(3225)} {ItemInfo.Credits(WantedHunt.Bounty(w, state))}", "pause-subheading");
                Text($"{T(3223)} {Place(state.lastSeen)}\n{T(3224)} {Place(state.travelsTo)}");
                shown++;
            }
            if (shown == 0) Text(Localization.Extra("wantedNoneMoving", "No criminals are on the move."));
        }
        /// <summary>Remake (#176): cargo can be thrown out while flying (not in a cutscene); never what the story made
        /// unsaleable (Gunant's Drill, the Alien Remains ...: Session.Unsaleable), which the story still needs.</summary>
        bool CanJettison(int item) => level != null && level.Player != null && !level.Cutscene && !Session.Unsaleable.Contains(item);
        /// <summary>Remake (#176): the chosen cargo stack: throw all of it or 1 t out in a container behind the ship
        /// (Crate.Jettison), which a tractor beam can take back.</summary>
        void BuildJettison()
        {
            int have = Shop.CargoOf(jettisonItem);
            if (have <= 0 || !CanJettison(jettisonItem)) { Text(Localization.Extra("cargoEmpty", "The cargo hold is empty.")); return; }
            Text($"{GameNames.Item(jettisonItem)} · {have} t", "pause-heading");
            Text(Localization.Extra("cargoJettisonHint", "Thrown out in a container behind the ship. A tractor beam can take it back."));
            Item(Localization.Extra("cargoJettisonAll", "Jettison all ({0} t)").Replace("{0}", have.ToString()).UiCaps(), () => DoJettison(have));
            if (have > 1) Item(Localization.Extra("cargoJettisonOne", "Jettison 1 t").UiCaps(), () => DoJettison(1));
            // Remake (a players' request): leave this cargo to a salvage lock, not the automatic tractor beams.
            int item = jettisonItem;
            bool skip = Settings.TractorSkips(item);
            Item((skip ? Localization.Extra("cargoTractorTake", "Auto tractor beam: collect it again")
                       : Localization.Extra("cargoTractorSkip", "Auto tractor beam: leave it floating")).UiCaps(),
                 () => { Settings.SetTractorSkip(item, !skip); Show(Page.Jettison); });
        }
        void DoJettison(int amount)
        {
            int item = jettisonItem;
            amount = Mathf.Min(amount, Shop.CargoOf(item));
            if (amount > 0 && CanJettison(item))
            {
                Shop.RemoveFromCargo(item, amount); Career.Removed(item, amount);
                Crate.Jettison(level.Player.transform, item, amount, 0);   // a Terran container: the player's own
            }
            Show(Shop.CargoOf(item) > 0 ? Page.Jettison : Page.Cargo);
        }
        /// <summary>The cargo hold: every cargo stack with its tonnage, and the load against the capacity. Remake (#176): a
        /// stack that can be thrown out is an entry opening the Jettison page. Remake (a Discord request, 2026-12-01): in the
        /// station's order (by type under the hangar's headers 265-270, then Hangar.Ordered), the load as a bar split by type,
        /// each item's category under its name.</summary>
        void BuildCargo()
        {
            var db = level != null ? level.Database : null;
            int load = Shop.CargoLoad(), max = db != null ? Shop.MaxLoad(db) : 0;
            Text($"{load} / {max} t", load > max ? "pause-heading--red" : "pause-heading");
            var stacks = Session.Cargo.Where(s => s.amount > 0).ToList();
            if (Settings.OriginalUi)
            {
                // The Original interface style: the plain list in the hold's own order, as the original shows it.
                Scroll();
                if (stacks.Count == 0) { Text(Localization.Extra("cargoEmpty", "The cargo hold is empty.")); return; }
                foreach (var s in stacks) AddCargoRow(s, -1);
                return;
            }
            int TypeOf(int item) => db?.Item(item)?.TypeId ?? 4;
            // the bar: a segment per type, its share of the capacity (of the load when over it)
            var bar = new VisualElement { pickingMode = PickingMode.Ignore };
            bar.AddToClassList("pause-cargo-bar");
            bar.EnableInClassList("pause-cargo-bar--over", load > max);
            float whole = Mathf.Max(1, Mathf.Max(load, max));
            for (int type = 0; type <= 4; type++)
            {
                int t = type, tons = stacks.Where(s => TypeOf(s.item) == t).Sum(s => s.amount);
                if (tons <= 0) continue;
                var seg = new VisualElement { pickingMode = PickingMode.Ignore };
                seg.AddToClassList("pause-cargo-bar-fill");
                seg.AddToClassList("pause-cargo-kind-" + type);
                seg.style.width = Length.Percent(100f * tons / whole);
                bar.Add(seg);
            }
            body.Add(bar);
            Scroll();
            if (stacks.Count == 0) { Text(Localization.Extra("cargoEmpty", "The cargo hold is empty.")); return; }
            int[] typeHeaders = { 265, 266, 267, 269, 270 };
            for (int type = 0; type <= 4; type++)
            {
                int t = type;
                var ofType = stacks.Where(s => TypeOf(s.item) == t).ToList();
                if (ofType.Count == 0) continue;
                var header = new VisualElement { pickingMode = PickingMode.Ignore };
                header.AddToClassList("pause-cargo-group");
                var swatch = new VisualElement { pickingMode = PickingMode.Ignore };
                swatch.AddToClassList("pause-cargo-swatch");
                swatch.AddToClassList("pause-cargo-kind-" + type);
                header.Add(swatch);
                var title = new Label(Localization.Get(typeHeaders[type]).UiCaps()) { pickingMode = PickingMode.Ignore };
                title.AddToClassList("pause-cargo-group-name");
                header.Add(title);
                var sum = new Label($"{ofType.Sum(s => s.amount)} t") { pickingMode = PickingMode.Ignore };
                sum.AddToClassList("pause-cargo-group-tons");
                header.Add(sum);
                scroll.Add(header);
                var order = db != null ? Hangar.Ordered(db, ofType.Select(s => s.item).Distinct()) : ofType.Select(s => s.item).Distinct().ToList();
                foreach (int item in order)
                    foreach (var s in ofType.Where(x => x.item == item)) AddCargoRow(s, type);
            }
        }

        void AddCargoRow(ItemStack s, int type)
        {
            var row = new VisualElement { pickingMode = PickingMode.Ignore };
            row.AddToClassList("pause-cargo-row");
            if (type >= 0) row.AddToClassList("pause-cargo-row--kind-" + type);   // (-1: the Original style's plain row)
            var icon = new VisualElement { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("pause-cargo-icon");
            var tex = ItemInfo.ItemIcon(s.item);
            if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);
            row.Add(icon);
            var info = new VisualElement { pickingMode = PickingMode.Ignore };
            info.AddToClassList("pause-cargo-info");
            var name = new Label(GameNames.Item(s.item)) { pickingMode = PickingMode.Ignore };
            name.AddToClassList("pause-cargo-name");
            info.Add(name);
            string kind = type < 0 ? null : ItemInfo.Category(level != null ? level.Database?.Item(s.item) : null);
            if (!string.IsNullOrEmpty(kind))
            {
                var cat = new Label(kind) { pickingMode = PickingMode.Ignore };
                cat.AddToClassList("pause-cargo-kind");
                info.Add(cat);
            }
            row.Add(info);
            var amount = new Label($"{s.amount} t") { pickingMode = PickingMode.Ignore };
            amount.AddToClassList("pause-cargo-amount");
            row.Add(amount);
            if (CanJettison(s.item))
            {
                // An entry like Item's (the highlight, the keys, a click), laid out as the cargo row.
                int item = s.item;
                Action open = () => { jettisonItem = item; Show(Page.Jettison); };
                var b = new Button { focusable = false };
                b.AddToClassList("autopilot-menu-item");
                b.AddToClassList("pause-cargo-row");
                if (type >= 0) b.AddToClassList("pause-cargo-row--kind-" + type);
                while (row.childCount > 0) b.Add(row[0]);
                b.clicked += open;
                scroll.Add(b);
                items.Add(b);
                actions.Add(open);
                return;
            }
            scroll.Add(row);
        }
        /// <summary>The Options page: the main menu's Options panel (OptionsView) in place of the pause panel, starting on the
        /// first tab. Its rows don't take focus: Tick moves the highlight (TickOptions).</summary>
        void BuildOptions()
        {
            panel.style.display = DisplayStyle.None;
            options = new OptionsView(() => Show(Page.Main), false);
            options.TabChanged += () => { optionIndex = 0; HighlightOptions(); };
            options.FooterChanged += () => KeepOptionSelected(options.FooterFocus);   // the defaults prompt opened / closed
            options.Root.EnableInClassList("can-hover", InputMode.Current == InputKind.KeyboardMouse);
            backdrop.Add(options.Root);
            optionIndex = 0;
            HighlightOptions();
        }
        /// <summary>After a change rows may come or go (the render scale while DLSS / FSR is on): the highlight stays on 'item'.</summary>
        void KeepOptionSelected(VisualElement item)
        {
            int i = options.NavItems().IndexOf(item);
            if (i >= 0) optionIndex = i;
            HighlightOptions();
        }
        void HighlightOptions()
        {
            if (options == null) return;
            var items = options.NavItems();
            if (items.Count == 0) return;
            optionIndex = Mathf.Clamp(optionIndex, 0, items.Count - 1);
            if (InputMode.Current == InputKind.Touch) { options.Select(null); return; }
            if (pointerDriven)
            {
                // Modified: with the mouse only the row under it (the keys go on from there).
                int under = pointerItem != null ? items.IndexOf(pointerItem) : -1;
                if (under >= 0) optionIndex = under;
                options.Select(under >= 0 ? pointerItem : null, false);
                return;
            }
            options.Select(items[optionIndex]);
        }
        static int Dir(bool negative, bool positive) => positive ? 1 : negative ? -1 : 0;
        int Vertical(UnityEngine.InputSystem.Keyboard kb, Gamepad pad)
        {
            bool upPressed = (kb != null && (kb.wKey.wasPressedThisFrame || kb.upArrowKey.wasPressedThisFrame))
                             || (pad != null && (pad.dpad.up.wasPressedThisFrame || pad.leftStick.up.wasPressedThisFrame));
            bool downPressed = (kb != null && (kb.sKey.wasPressedThisFrame || kb.downArrowKey.wasPressedThisFrame))
                               || (pad != null && (pad.dpad.down.wasPressedThisFrame || pad.leftStick.down.wasPressedThisFrame));
            bool upHeld = (kb != null && (kb.wKey.isPressed || kb.upArrowKey.isPressed)) || (pad != null && (pad.dpad.up.isPressed || pad.leftStick.up.isPressed));
            bool downHeld = (kb != null && (kb.sKey.isPressed || kb.downArrowKey.isPressed)) || (pad != null && (pad.dpad.down.isPressed || pad.leftStick.down.isPressed));
            return moveRepeat.Tick(Dir(upPressed, downPressed), Dir(upHeld, downHeld));
        }
        int Sideways(UnityEngine.InputSystem.Keyboard kb, Gamepad pad)
        {
            bool leftPressed = (kb != null && (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame))
                               || (pad != null && (pad.dpad.left.wasPressedThisFrame || pad.leftStick.left.wasPressedThisFrame));
            bool rightPressed = (kb != null && (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame))
                                || (pad != null && (pad.dpad.right.wasPressedThisFrame || pad.leftStick.right.wasPressedThisFrame));
            bool leftHeld = (kb != null && (kb.aKey.isPressed || kb.leftArrowKey.isPressed)) || (pad != null && (pad.dpad.left.isPressed || pad.leftStick.left.isPressed));
            bool rightHeld = (kb != null && (kb.dKey.isPressed || kb.rightArrowKey.isPressed)) || (pad != null && (pad.dpad.right.isPressed || pad.leftStick.right.isPressed));
            return sideRepeat.Tick(Dir(leftPressed, rightPressed), Dir(leftHeld, rightHeld));
        }
        /// <summary>The Options page's keys, like the main menu's: up / down walk the tab row, the tab's rows and the footer
        /// (stopping at the ends); left / right switch tabs on the tab row, step a row, or move between Back and Default
        /// settings (or the defaults prompt's buttons); Q / E and LB / RB switch tabs anywhere; Enter / A takes the row or button.</summary>
        void TickOptions(UnityEngine.InputSystem.Keyboard kb, Gamepad pad)
        {
            options.Root.EnableInClassList("can-hover", InputMode.Current == InputKind.KeyboardMouse);
            int tab = 0;
            if ((kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame)) tab = -1;
            if ((kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame)) tab = 1;
            if (tab != 0) { ButtonSound?.Invoke(false); options.StepTab(tab); return; }   // Modified: the tab's sound

            var items = options.NavItems();
            if (items.Count == 0) return;
            optionIndex = Mathf.Clamp(optionIndex, 0, items.Count - 1);
            int move = Vertical(kb, pad);
            // Modified: the keys take over from the mouse (the first press only shows the highlight when it was over nothing).
            if (move != 0 && KeysTakeOver()) { HighlightOptions(); HoverSound?.Invoke(); return; }
            if (move != 0)
            {
                // The footer (Back and Default settings, or the defaults prompt's buttons) is one row: down from it stays,
                // up from any of its buttons goes to the item before it.
                int next = optionIndex + move;
                bool inFooter = options.IsFooter(items[optionIndex]);
                if (move > 0 && inFooter) next = optionIndex;
                if (move < 0 && inFooter) next = options.FooterStart(items) - 1;
                next = Mathf.Clamp(next, 0, items.Count - 1);
                if (next != optionIndex) HoverSound?.Invoke();   // Modified: the arrows' sound
                optionIndex = next;
                HighlightOptions();
                return;
            }
            int side = Sideways(kb, pad);
            if (side != 0 && KeysTakeOver()) { HighlightOptions(); HoverSound?.Invoke(); return; }
            var current = items[optionIndex];
            var row = options.RowOf(current);
            if (side != 0)
            {
                if (options.IsTab(current)) { if (sideRepeat.Fresh) { ButtonSound?.Invoke(false); options.StepTab(side); } }
                else if (row != null) { if (sideRepeat.Fresh || row.StepsSideways) row.Step(side); KeepOptionSelected(current); }
                else if (options.IsFooter(current))
                {
                    int next = items.IndexOf(options.FooterStep(current, side));
                    if (next != optionIndex) HoverSound?.Invoke();
                    optionIndex = next;
                    HighlightOptions();
                }
                return;
            }
            bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                           || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (!confirm) return;
            if (pointerDriven && pointerItem == null) { KeysTakeOver(); HighlightOptions(); return; }   // Modified: nothing marked yet
            ButtonSound?.Invoke(false);   // Modified: the entry's sound (a click has its own)
            if (row != null) { row.Activate(); KeepOptionSelected(current); }
            else options.Activate(current);   // footer buttons and the guarded Game Rules subsection
        }
    }
}
