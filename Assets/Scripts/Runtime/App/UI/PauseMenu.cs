// PauseMenu.cs
// The in-flight pause menu (MenuTouchWindow mode 1, Reference/research/mainmenu_notes.md 2.4): header 40 "Pause", then
// 41 Resume, 129 Missions (from campaign 16; remake: also in the alien orbit, and the Most Wanted criminals on the move),
// 166 Cargo hold (from 2), 31 Options, 59 Action Freeze (PhotoMode), 395 Skip (LevelScript::canSkipCutsceneNow: the prologue / rescue, 154, 157, 158) and 522 Back to Main Menu
// (confirm 523). The game and its sounds pause while it is open. Options is the main menu's Options panel (OptionsView:
// the same tabs and rows, OptionsCatalog) but the text language. Also the ChoiceWindow (Ask: Loma's toll 448, the flight hints). The share buttons (60 / 61) are dead
// code in the original (the remake's 60 saves the picture).
// Plain class driven by FlightHud: Esc / controller Menu / the touch Menu button open it; Esc / B step back; a click / tap
// beside the menu resumes (remake; not on a question, which wants its answer).
// Remake: "Report an issue" (PauseMenuReport.cs: the form, sending, the result).

using System;
using System.Collections.Generic;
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
        enum Page { Main, Missions, Cargo, Jettison, Options, Quit, Photo, Choice, Debug, Report, ReportBusy, ReportDone, Handbook, Recording }

        bool MovieAvailable => OpenMovie != null && MovieMode.Available(level);

        readonly VisualElement root, backdrop, panel;
        VisualElement body, pagePrompts;
        readonly Label title;
        /// <summary>The panel shape's amber line under the title (docs/UI-DESIGN.md "Shapes"): only on the Debug page, a
        /// window like the Options page (OptionsView); the short menus keep their plain title.</summary>
        readonly VisualElement accent;
        readonly Action backToMenu;
        readonly List<VisualElement> items = new List<VisualElement>();
        readonly List<Action> actions = new List<Action>();
        Page page;
        int index, openedFrame;
        ScrollView scroll;
        SpaceLevel level;
        bool audioWasPaused;
        float previousTimeScale = 1f;
        /// <summary>The Options page (built anew each time it opens), in place of the panel while it shows.</summary>
        OptionsView options;
        int optionIndex;

        public bool IsOpen { get; private set; }
        /// <summary>ChoiceWindow::set: sound 126 when the confirmation shows.</summary>
        public Action InfoSound;
        /// <summary>59 Action Freeze (MenuTouchWindow button 0x13 -> state 0xd); set by FlightHud.</summary>
        public PhotoMode Photo;
        /// <summary>Movie mode's entry (FlightHud's MovieMode.Enter).</summary>
        public Action<SpaceLevel> OpenMovie;
        /// <summary>Modified: the hover sound (the mouse onto an entry, the keys moving the highlight); set by FlightHud.</summary>
        public Action HoverSound;
        /// <summary>Modified: the button sounds (true push, false release): a tab switched with Q / E, an entry taken with the
        /// keys (a click has FlightHud.ButtonSounds); set by FlightHud.</summary>
        public Action<bool> ButtonSound;

        /// <summary>Modified: the mouse moved last: only the entry under it is highlighted (none when it is over nothing), as
        /// in the station's and the main menu's menus; the keys / a controller bring the highlight back.</summary>
        bool pointerDriven;
        /// <summary>The entry (or the Options page's row / tab / footer button) under the mouse, null over nothing.</summary>
        VisualElement pointerItem;

        static string T(int id) => Localization.Get(id).UiCaps();

        public PauseMenu(VisualElement root, Action backToMenu)
        {
            this.backToMenu = backToMenu;
            this.root = root;
            backdrop = new VisualElement();
            backdrop.AddToClassList("pause-backdrop");
            panel = new VisualElement();
            panel.AddToClassList("pause-panel");
            title = new Label { pickingMode = PickingMode.Ignore };
            title.AddToClassList("autopilot-menu-title");
            title.AddToClassList("gof-semibold");
            title.AddToClassList("pause-title");
            body = NewBody();
            accent = new VisualElement { pickingMode = PickingMode.Ignore };
            accent.AddToClassList("panel-accent");
            accent.style.display = DisplayStyle.None;
            panel.Add(title);
            panel.Add(accent);
            panel.Add(body);
            backdrop.Add(panel);
            root.Add(backdrop);
            // Modified: the mouse drives the highlight while it moves (see pointerDriven), with the menus' hover sound.
            backdrop.RegisterCallback<PointerMoveEvent>(e =>
            {
                if (e.pointerType != PointerType.mouse || pointerDriven || !IsOpen) return;
                pointerDriven = true;
                Rehighlight();
            }, TrickleDown.TrickleDown);
            backdrop.RegisterCallback<PointerOverEvent>(e =>
            {
                if (e.pointerType != PointerType.mouse || !IsOpen || !(e.target is VisualElement t)) return;
                var item = ItemAt(t);
                if (item == pointerItem) return;
                pointerItem = item;
                if (pointerDriven) Rehighlight();
            });
            UiHover.Hook(backdrop, () => HoverSound?.Invoke());   // the tabs only (Options, Debug)
            // Remake: a click / tap on the backdrop beside the menu resumes, as Resume. On the release, so the mouse button
            // isn't still down as fire when the flight takes over, and only for a press that began there too.
            backdrop.RegisterCallback<PointerDownEvent>(e => outsidePress = outsideArmed && e.target == backdrop);
            backdrop.RegisterCallback<PointerUpEvent>(e =>
            {
                bool resume = outsidePress && e.target == backdrop && IsOpen && page != Page.Choice && page != Page.Photo && page != Page.ReportBusy;
                outsidePress = false;
                if (resume) Close();
            });
        }

        /// <summary>The press began outside the menu with nothing over it to close first (outsideArmed).</summary>
        bool outsidePress;
        /// <summary>Taken at the very top of the panel before the press reaches anything: an open drop-down list, "?" window,
        /// "Keep these settings?" or text entry closes on a press outside it, and that press shouldn't also resume.</summary>
        bool outsideArmed;
        IPanel armedPanel;

        void ArmOutsidePress(PointerDownEvent e) =>
            outsideArmed = !ChoicePopup.IsOpen && !OptionInfo.IsOpen && !Flight.GameControls.BlocksMenus;

        /// <summary>Modified: the page's entry at 't' (the Options page: the row, tab or footer button), null when none.</summary>
        VisualElement ItemAt(VisualElement t)
        {
            if (page == Page.Options && options != null)
            {
                foreach (var nav in options.NavItems())
                {
                    var area = options.RowOf(nav)?.Root ?? nav;
                    if (area == t || area.Contains(t)) return nav;
                }
                return null;
            }
            for (var v = t; v != null && v != backdrop; v = v.parent) if (items.Contains(v)) return v;
            return null;
        }

        void Rehighlight()
        {
            if (page == Page.Options) HighlightOptions();
            else Highlight();
        }

        /// <summary>Modified: a key / button moved the highlight: the keys take over from the mouse. True when the mouse was
        /// over nothing: this press only shows the highlight where it was (it doesn't move it yet).</summary>
        bool KeysTakeOver()
        {
            if (!pointerDriven) return false;
            pointerDriven = false;
            return pointerItem == null;
        }

        // ---- open / close -----------------------------------------------------------------------------------

        string choiceText, choiceYes, choiceNo, choiceTitle;
        Action choiceOnYes, choiceOnNo;

        /// <summary>A ChoiceWindow in flight (MGame+0x90, e.g. Loma's toll 448): the game and its sounds pause (MGame+0x5d,
        /// pauseSounds) until it is answered; Back picks the second answer. 'no' null = a message with one button.</summary>
        public void Ask(SpaceLevel spaceLevel, string text, string yes, string no, Action onYes, Action onNo, string title = null)
        {
            sorting = null;
            choiceEntries = null;
            choiceTitle = title;   // Modified: a titled question has its answers side by side
            choiceText = text;
            choiceYes = yes;
            choiceNo = no;
            choiceOnYes = onYes;
            choiceOnNo = onNo;
            if (!IsOpen) Open(spaceLevel);
            Show(Page.Choice);
        }

        /// <summary>Remake: a menu's sections and entries (Choose), null for a question.</summary>
        List<MenuSection> choiceSections;
        List<(string label, Action action)> choiceEntries;

        /// <summary>Remake: a menu of every option at once in the question window (the Mining Plant's: what the hold's ore and
        /// waste would give, then ore into cores, waste sorting, leave): 'sections' over the entries (BuildSection),
        /// 'entries' as shown (their own case), each closing the window before its action; Back takes the last.</summary>
        public void Choose(SpaceLevel spaceLevel, string title, List<MenuSection> sections, List<(string label, Action action)> entries)
        {
            sorting = null;
            choiceTitle = title;
            choiceText = null;
            choiceSections = sections;
            choiceYes = choiceNo = null;
            choiceOnYes = choiceOnNo = null;
            choiceEntries = entries;
            if (!IsOpen) Open(spaceLevel);
            Show(Page.Choice);
        }

        /// <summary>A menu section (Choose): its heading in amber, its line, then its rows like the cargo page's (icon, name,
        /// tons) with the note beside each, cyan when the menu's action does something with it, dimmed otherwise (what is
        /// missing); its 'empty' line without rows.</summary>
        void BuildSection(MenuSection section)
        {
            Text(section.heading.UiCaps(), "pause-heading");
            if (!string.IsNullOrEmpty(section.text)) Text(section.text, "menu-section-text");
            if (section.rows.Count == 0) { Text(section.empty, "menu-section-empty"); return; }
            foreach (var r in section.rows)
            {
                var row = new VisualElement { pickingMode = PickingMode.Ignore };
                row.AddToClassList("pause-cargo-row");
                var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                icon.AddToClassList("pause-cargo-icon");
                var tex = ItemInfo.ItemIcon(r.item);
                if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);
                row.Add(icon);
                var name = new Label(GameNames.Item(r.item)) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("pause-cargo-name");
                row.Add(name);
                var amount = new Label(r.amount) { pickingMode = PickingMode.Ignore };
                amount.AddToClassList("pause-cargo-amount");
                row.Add(amount);
                var note = new Label(r.note) { pickingMode = PickingMode.Ignore };
                note.AddToClassList("menu-row-note");
                note.EnableInClassList("menu-row-note--ready", r.ready);
                row.Add(note);
                body.Add(row);
            }
        }

        // ---- the Mining Plant's waste sorting (remake, WasteProcessing) --------------------------------------------------

        WasteProcessing.Sorting sorting;
        Database sortingDb;
        /// <summary>The result page's one sound, when every ton has gone through: the best find's (set by FlightHud).</summary>
        public Action<WasteProcessing.FindTier> SortingSound;
        /// <summary>A soft tone as a ton with a find lights, by its tier (set by FlightHud: LotTones); none while skipping.</summary>
        public Action<WasteProcessing.FindTier> LotSound;
        /// <summary>While the tons are still going through: shows the rest at once (OK / Back then skip, a second press closes).</summary>
        Action finishReveal;
        /// <summary>One ton every this many ms on the result page, faster for a big load so all of it goes through in about
        /// RevealAllMs (Settings.ReduceMotion: all at once); a rare find waits RareSuspenseMs, its square charging; the last
        /// SlowLast tons slow down like a reel coming to a stop. A find's tone at most every ToneGap seconds (a fast run).</summary>
        const int TonMs = 70, TonMinMs = 8, RevealAllMs = 8000, RareSuspenseMs = 1400, SlowLast = 5;
        const float ToneGap = 0.09f;
        /// <summary>The grid: a square a ton, TonsPerRow a row, SquarePx each with its margins; it scrolls past GridHeight
        /// (a big load), following the ton being sorted. The finds' list scrolls past FindsHeight, so the page itself stays
        /// put (its heading, the fees, OK).</summary>
        const int TonsPerRow = 40;
        const float SquarePx = 14f, GridHeight = 196f, FindsHeight = 220f;

        /// <summary>Remake: opened straight into the photo tools for the docked menu's Inspect ship (FlightHud.DockedMenu);
        /// Back closes the menu (back to the docked menu) instead of going to the pause page.</summary>
        bool inspectOnly;

        /// <summary>A scene change with the menu open (a multiplayer session ending): the sound comes back.</summary>
        void OnDestroy()
        {
            if (Photo != null && Photo.Active) Photo.Exit();
            if (IsOpen) AudioListener.pause = audioWasPaused;
        }

        // ---- pages --------------------------------------------------------------------------------------------

        /// <summary>Remake (#176): the cargo item the Jettison page throws out.</summary>
        int jettisonItem = -1;

        readonly Dictionary<VisualElement, OptionControl> optionRows = new Dictionary<VisualElement, OptionControl>();

        // Held directions repeat (HeldRepeat): up / down walk on, left / right step a slider or a stepper on; a toggle, the tab
        // row and the Debug page's grid move once per press.
        readonly HeldRepeat moveRepeat = new HeldRepeat(), sideRepeat = new HeldRepeat();

        // ---- the Debug page ----------------------------------------------------------------------------------

        int debugTab, debugTabCount;
        string debugStatus = "";

    }
}
