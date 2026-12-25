// PauseMenuWasteSorting.cs
// PauseMenu: the Mining Plant's waste sorting (part of the partial PauseMenu; its fields are in PauseMenu.cs).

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
        /// <summary>The result page of a waste sorting: every ton going through, one big grid of squares gone through one
        /// by one, a ton that found something lit in its tier's colour, the finds best first with their tier names (so not
        /// the colour alone), a rare / exceptional find's line, then the fees beside what the finds are worth. A page
        /// of the question window: OK closes, the game paused meanwhile.</summary>
        public void ShowSorting(SpaceLevel spaceLevel, WasteProcessing.Sorting result, Database db, Action closed)
        {
            choiceTitle = WasteProcessing.Title.UiCaps();
            choiceText = choiceYes = choiceNo = null;
            choiceOnYes = closed;
            choiceOnNo = null;
            choiceEntries = null;
            sorting = result;
            sortingDb = db;
            if (!IsOpen) Open(spaceLevel);
            Show(Page.Choice);
        }
        void BuildSorting()
        {
            var s = sorting;
            var db = sortingDb ?? Database.Shared;
            Label highlight = null;
            string line = WasteProcessing.Highlight(s);
            if (line != null)
            {
                highlight = Text(line.UiCaps(), "pause-heading");
                highlight.AddToClassList("waste-tier--" + (int)s.Best);
                highlight.style.visibility = Visibility.Hidden;
            }
            Text(WasteProcessing.Heading(s));
            // Every ton (players: "show all space trash being processed", "each one a square", "scroll for large amounts",
            // "one big grid of squares", "just go through each item"): a square a ton, gone through one by one, a ton that
            // found something lit in its tier's colour as it is reached; the grid scrolls past GridHeight and follows.
            var grid = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
            grid.AddToClassList("waste-grid-box");
            grid.contentContainer.AddToClassList("waste-grid");
            grid.contentContainer.style.width = TonsPerRow * SquarePx;
            int gridRows = (s.Tons + TonsPerRow - 1) / TonsPerRow;
            grid.style.height = Mathf.Min(gridRows * SquarePx + 2f, GridHeight);
            body.Add(grid);
            var squares = new List<VisualElement>();
            for (int k = 0; k < s.Tons; k++)
            {
                var square = new VisualElement { pickingMode = PickingMode.Ignore };
                square.AddToClassList("waste-ton");
                grid.Add(square);
                squares.Add(square);
            }
            var rows = new List<(VisualElement row, int ton)>();
            if (s.found.Count > 0)
            {
                var list = new ScrollView(ScrollViewMode.Vertical) { horizontalScrollerVisibility = ScrollerVisibility.Hidden };
                list.AddToClassList("pause-scroll");
                FitToContent(list, FindsHeight);
                body.Add(list);
                foreach (var f in s.found)
                {
                    var row = new VisualElement { pickingMode = PickingMode.Ignore };
                    row.AddToClassList("pause-cargo-row");
                    var icon = new VisualElement { pickingMode = PickingMode.Ignore };
                    icon.AddToClassList("pause-cargo-icon");
                    var tex = ItemInfo.ItemIcon(f.item);
                    if (tex != null) icon.style.backgroundImage = new StyleBackground(tex);
                    row.Add(icon);
                    var name = new Label(GameNames.Item(f.item)) { pickingMode = PickingMode.Ignore };
                    name.AddToClassList("pause-cargo-name");
                    row.Add(name);
                    var amount = new Label($"{f.amount} t") { pickingMode = PickingMode.Ignore };
                    amount.AddToClassList("pause-cargo-amount");
                    row.Add(amount);
                    var tier = new Label(WasteProcessing.TierName(f.tier)) { pickingMode = PickingMode.Ignore };
                    tier.AddToClassList("waste-tier-label");
                    tier.AddToClassList("waste-tier--" + (int)f.tier);
                    row.Add(tier);
                    row.style.display = DisplayStyle.None;   // until its ton is reached: no gaps in the list meanwhile
                    list.Add(row);
                    rows.Add((row, f.firstTon));
                }
            }
            var summary = Text(WasteProcessing.Summary(db, s), "pause-subheading");
            summary.style.visibility = Visibility.Hidden;

            int shown = 0;
            float lastTone = -1f;
            // 'skipping': the rest at once (OK / Back, Settings.ReduceMotion): no tones.
            void Step(bool skipping)
            {
                if (shown >= squares.Count) return;
                var t = s.tons[shown];
                var square = squares[shown];
                square.AddToClassList("waste-ton--done");
                square.RemoveFromClassList("waste-ton--charging");
                if (t != WasteProcessing.FindTier.None)
                {
                    square.AddToClassList("waste-ton--" + (int)t);
                    if (t >= WasteProcessing.FindTier.Rare) square.AddToClassList("waste-ton--flash");
                    if (!skipping && Time.realtimeSinceStartup - lastTone >= ToneGap) { lastTone = Time.realtimeSinceStartup; LotSound?.Invoke(t); }
                }
                foreach (var (row, ton) in rows) if (ton == shown) row.style.display = DisplayStyle.Flex;
                if (++shown < squares.Count) return;
                if (highlight != null) highlight.style.visibility = Visibility.Visible;
                summary.style.visibility = Visibility.Visible;
                finishReveal = null;
                SortingSound?.Invoke(s.Best);   // one sound, the best find's
            }
            // A ton at a time; a rare find keeps the player waiting a moment first, its square charging.
            int stepMs = Mathf.Clamp(RevealAllMs / Mathf.Max(1, squares.Count), TonMinMs, TonMs);
            void Next()
            {
                if (shown >= squares.Count) return;
                int ton = shown;
                int left = squares.Count - ton;   // the last SlowLast: x1.5, x2 .. of a ton's time
                int ms = left <= SlowLast ? Mathf.RoundToInt(TonMs * (1f + 0.5f * (SlowLast + 1 - left))) : stepMs;
                if (ton % TonsPerRow == 0) grid.ScrollTo(squares[ton]);   // a big load: the grid follows, a row at a time
                void Show() { if (shown == ton) { Step(false); Next(); } }   // not when skipped meanwhile
                if (s.tons[ton] >= WasteProcessing.FindTier.Rare)
                {
                    squares[ton].AddToClassList("waste-ton--charging");
                    body.schedule.Execute(Show).StartingIn(RareSuspenseMs);
                }
                else body.schedule.Execute(Show).StartingIn(ms);
            }
            finishReveal = () => { while (shown < squares.Count) Step(true); };
            if (Settings.ReduceMotion || squares.Count == 0) { finishReveal(); return; }
            Next();
        }
        public void Open(SpaceLevel spaceLevel)
        {
            if (IsOpen) return;
            level = spaceLevel;
            IsOpen = true;
            FrameGeneration.SetMenu("pause", true);   // no generated frames behind a menu
            openedFrame = Time.frameCount;
            previousTimeScale = Time.timeScale;
            if (!GoF2Remake.Multiplayer.NetGame.Active) Time.timeScale = 0f;   // multiplayer: the world keeps running
            if (level != null && level.Navigation != null) level.Navigation.PauseMenuOpen = true;
            if (level != null && level.Weapons != null) level.Weapons.SetPrimaryHeld(false);
            audioWasPaused = AudioListener.pause;
            if (!GoF2Remake.Multiplayer.NetGame.Active) AudioListener.pause = true;   // multiplayer: the world (and its sound) goes on
            backdrop.AddToClassList("pause-backdrop--shown");
            backdrop.BringToFront();   // over what was added to the HUD after it (the chat, the multiplayer buttons)
            if (backdrop.panel != null && armedPanel != backdrop.panel)
            {
                armedPanel?.visualTree.UnregisterCallback<PointerDownEvent>(ArmOutsidePress, TrickleDown.TrickleDown);
                armedPanel = backdrop.panel;
                armedPanel.visualTree.RegisterCallback<PointerDownEvent>(ArmOutsidePress, TrickleDown.TrickleDown);
            }
            outsidePress = false;
            pointerDriven = false;   // Modified: opened with a key / button: its first entry is highlighted
            Show(Page.Main);
        }
        public void OpenInspect(SpaceLevel spaceLevel)
        {
            if (IsOpen || Photo == null) return;
            Open(spaceLevel);
            inspectOnly = true;
            Show(Page.Photo);
        }
        public void Close()
        {
            if (!IsOpen) return;
            if (Photo != null && Photo.Active) Photo.Exit();
            if (options != null) { options.Root.RemoveFromHierarchy(); options = null; }
            LeaveReport();
            IsOpen = false;
            FrameGeneration.SetMenu("pause", false);
            inspectOnly = false;
            sorting = null;
            choiceEntries = null;
            choiceSections = null;
            finishReveal = null;
            backdrop.RemoveFromClassList("pause-backdrop--shown");
            AudioListener.pause = audioWasPaused;
            if (level != null && level.Navigation != null) level.Navigation.PauseMenuOpen = false;   // restores its own time scale
            else Time.timeScale = previousTimeScale;
            // Options changed here reach the ship at once (SpaceLevel.ApplyOptions).
        }
    }
}
