// PauseMenuDebug.cs
// PauseMenu: the Debug page (part of the partial PauseMenu; its fields are in PauseMenu.cs).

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
        /// <summary>The Debug page (remake-only, CheatsCatalog) on a wide panel: tabs (Cheats, Actions, Give items, Ships and,
        /// in flight, Spawn; click, Q / E or LB / RB), a line with the last action's result, then the tab's rows: the toggles
        /// and actions in two columns, the item and ship pickers with their buttons, the ship and object spawners side by
        /// side.</summary>
        void BuildDebug()
        {
            optionRows.Clear();
            panel.AddToClassList("pause-panel--wide");
            var db = level != null ? level.Database : Database.Load();
            string X(string key, string english) => Localization.Extra(key, english);

            var names = new List<string> { X("debugCheats", "Cheats"), X("debugActions", "Actions"), X("debugItems", "Give items"), X("debugShips", "Ships"), X("debugPresets", "Presets") };
            if (level != null) names.Add(X("debugSpawn", "Spawn"));
            debugTabCount = names.Count;
            debugTab = Mathf.Clamp(debugTab, 0, debugTabCount - 1);
            var tabs = new VisualElement();
            tabs.AddToClassList("debug-tabs");
            for (int i = 0; i < names.Count; i++)
            {
                int tab = i;
                var b = new Button { text = names[i].UiCaps(), focusable = false };
                b.AddToClassList("debug-tab");
                b.AddToClassList("gof-semibold");
                b.EnableInClassList("debug-tab--active", i == debugTab);
                b.clicked += () => { debugTab = tab; Show(Page.Debug); };
                tabs.Add(b);
            }
            // Modified: a "?" with what the page is for at the tab row's end; its keys as a prompt row under the page.
            MenuKeys.AddDebugIcons(tabs);
            body.Add(tabs);

            var status = new Label(debugStatus) { pickingMode = PickingMode.Ignore };
            status.AddToClassList("debug-status");
            status.EnableInClassList("debug-status--empty", string.IsNullOrEmpty(debugStatus));
            body.Add(status);
            void Notify(string text)
            {
                debugStatus = text ?? "";
                status.text = debugStatus;
                status.EnableInClassList("debug-status--empty", debugStatus.Length == 0);
            }

            // The rows scroll when the screen is short (FlightHud.uss .debug-scroll: the panel's 86 % of the screen is the limit,
            // the list as tall as its rows up to there); the selection keeps itself in view (Highlight).
            var debugScroll = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            debugScroll.AddToClassList("debug-scroll");
            debugScroll.AddManipulator(new DragScroll(debugScroll));
            FitToContent(debugScroll, float.MaxValue);
            body.Add(debugScroll);
            scroll = debugScroll;
            var content = new VisualElement();
            content.AddToClassList("debug-content");
            debugScroll.Add(content);
            void Row(OptionDef def, VisualElement parent, string cls = null)
            {
                var c = new OptionControl(def);
                c.Field.focusable = false;
                c.Changed += () => { foreach (var o in optionRows.Values) o.Refresh(); };   // the item follows its type, labels change
                c.Root.AddToClassList("pause-option");
                if (cls != null) c.Root.AddToClassList(cls);
                parent.Add(c.Root);
                items.Add(c.Root);
                actions.Add(null);
                optionRows[c.Root] = c;
            }
            VisualElement Grid(VisualElement parent)
            {
                var g = new VisualElement();
                g.AddToClassList("debug-grid");
                parent.Add(g);
                return g;
            }
            VisualElement Card(VisualElement parent, string heading)
            {
                var card = new VisualElement();
                card.AddToClassList("debug-card");
                var h = new Label(heading.UiCaps()) { pickingMode = PickingMode.Ignore };
                h.AddToClassList("debug-card-title");
                h.AddToClassList("gof-semibold");
                card.Add(h);
                parent.Add(card);
                return card;
            }

            switch (debugTab)
            {
                case 0:
                {
                    var grid = Grid(content);
                    foreach (var def in CheatsCatalog.TogglesByColumn()) Row(def, grid, "debug-grid-cell");
                    break;
                }
                case 1:
                {
                    var grid = Grid(content);
                    foreach (var def in CheatsCatalog.Actions(db, Notify, level)) Row(def, grid, "debug-grid-cell");
                    // Destroy around you (World.DebugSpawner.KillAround): range and kind, then the button.
                    if (level == null) break;
                    var defs = CheatsCatalog.Destroy(level, Notify);
                    var card = Card(content, X("debugKillTitle", "Destroy around you"));
                    card.AddToClassList("debug-card--below");
                    foreach (var def in defs) if (def.kind != OptionKind.Button) Row(def, card);
                    var buttons = new VisualElement();
                    buttons.AddToClassList("debug-buttons");
                    card.Add(buttons);
                    foreach (var def in defs) if (def.kind == OptionKind.Button) Row(def, buttons, "debug-action");
                    // A wormhole that stays (CheatsCatalog.WormholeTest): where it leads, then its buttons.
                    var holeDefs = CheatsCatalog.WormholeTest(db, level, Notify);
                    var holeCard = Card(content, X("debugWormholeTitle", "Wormhole test"));
                    holeCard.AddToClassList("debug-card--below");
                    foreach (var def in holeDefs) if (def.kind != OptionKind.Button) Row(def, holeCard);
                    var holeButtons = new VisualElement();
                    holeButtons.AddToClassList("debug-buttons");
                    holeCard.Add(holeButtons);
                    foreach (var def in holeDefs) if (def.kind == OptionKind.Button) Row(def, holeButtons, "debug-action");
                    break;
                }
                case 2:
                {
                    var defs = CheatsCatalog.Items(db, null, Notify);
                    var card = Card(content, X("debugItems", "Give items"));
                    foreach (var def in defs) if (def.kind != OptionKind.Button) Row(def, card);
                    var buttons = new VisualElement();
                    buttons.AddToClassList("debug-buttons");
                    card.Add(buttons);
                    foreach (var def in defs) if (def.kind == OptionKind.Button) Row(def, buttons, "debug-action");
                    break;
                }
                case 3:
                {
                    // Fly any ship (World.PlayerHull): the picker, then its buttons.
                    var defs = CheatsCatalog.Hulls(db, level, null, Notify);
                    var card = Card(content, X("debugShipsTitle", "Fly any ship"));
                    foreach (var def in defs) if (def.kind != OptionKind.Button) Row(def, card);
                    var buttons = new VisualElement();
                    buttons.AddToClassList("debug-buttons");
                    card.Add(buttons);
                    foreach (var def in defs) if (def.kind == OptionKind.Button) Row(def, buttons, "debug-action");
                    break;
                }
                case 4:
                {
                    // Ship presets (ShipPresets): the slot, then Save / Load / Delete.
                    var defs = CheatsCatalog.Presets(db, level, null, Notify);
                    var card = Card(content, X("debugPresetsTitle", "Ship presets"));
                    foreach (var def in defs) if (def.kind != OptionKind.Button) Row(def, card);
                    var buttons = new VisualElement();
                    buttons.AddToClassList("debug-buttons");
                    card.Add(buttons);
                    foreach (var def in defs) if (def.kind == OptionKind.Button) Row(def, buttons, "debug-action");
                    break;
                }
                default:
                {
                    // CheatsCatalog.Spawns: the ship rows up to "Spawn ship", then the object rows.
                    var defs = CheatsCatalog.Spawns(db, level, Notify);
                    var columns = new VisualElement();
                    columns.AddToClassList("debug-columns");
                    content.Add(columns);
                    var ship = Card(columns, X("debugSpawnShips", "Ship"));
                    var obj = Card(columns, X("debugSpawnObjects", "Object"));
                    obj.AddToClassList("debug-card--last");
                    bool shipDone = false;
                    foreach (var def in defs)
                    {
                        Row(def, shipDone ? obj : ship, def.kind == OptionKind.Button ? "debug-action" : null);
                        if (def.id == "debugSpawnShip") shipDone = true;
                    }
                    break;
                }
            }
        }
        void Highlight()
        {
            bool keys = InputMode.Current != InputKind.Touch;
            // Modified: with the mouse only the entry under it (none over nothing); the keys go on from there.
            int under = pointerDriven && pointerItem != null ? items.IndexOf(pointerItem) : -1;
            if (under >= 0) index = under;
            int marked = !keys ? -1 : pointerDriven ? under : index;
            for (int i = 0; i < items.Count; i++) items[i].EnableInClassList("autopilot-menu-item--selected", i == marked);
            // A long page (the Debug page on a short screen): the selected row scrolls into view (not under the mouse).
            if (keys && !pointerDriven && scroll != null && index >= 0 && index < items.Count && scroll.contentContainer.Contains(items[index])) scroll.ScrollTo(items[index]);
            else if (keys && !pointerDriven && body is ScrollView page && index >= 0 && index < items.Count && page.contentContainer.Contains(items[index])) page.ScrollTo(items[index]);
        }
    }
}
