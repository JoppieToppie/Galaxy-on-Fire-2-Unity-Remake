// PauseMenuInput.cs
// PauseMenu: input while paused (part of the partial PauseMenu; its fields are in PauseMenu.cs).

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
        // ---- input (unscaled: the game is paused) -------------------------------------------------------------
        public void Tick()
        {
            if (!IsOpen || Time.frameCount - openedFrame < 1) return;   // the key that opened it
            if (Flight.GameControls.BlocksMenus) return;   // a key binding is being captured (Options)
            if (reportCapturing || page == Page.ReportBusy) return;   // the report's screenshot / upload: nothing to press
            if (page == Page.Photo)
            {
                // Back leaves state 0xd for the pause page; the game stays paused.
                if (Photo == null || !Photo.Tick())
                {
                    if (inspectOnly) { Close(); return; }   // Remake: Inspect ship goes back to the docked menu (OpenInspect)
                    backdrop.AddToClassList("pause-backdrop--shown"); Show(Page.Main); openedFrame = Time.frameCount;
                }
                return;
            }
            var kb = GoF2Remake.Multiplayer.NetChat.Keys;
            var pad = Gamepad.current;
            if (page == Page.Handbook && (root.focusController?.focusedElement is VisualElement handbookFocus && (handbookFocus is TextField || handbookFocus.GetFirstAncestorOfType<TextField>() != null)) &&
                (kb == null || !kb.escapeKey.wasPressedThisFrame)) return;
            if (page == Page.Options && options != null)
            {
                bool popup = ChoicePopup.IsOpen || OptionInfo.IsOpen || options.ResetPromptOpen || options.LeavePromptOpen || options.RulesPromptOpen;
                if ((kb != null && (kb.escapeKey.wasPressedThisFrame || (popup && kb.backspaceKey.wasPressedThisFrame)))
                    || (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame)))
                {
                    // An option's open drop-down or its "?" window closes first, as in the main menu (MainMenu.EscBack):
                    // both are laid over the whole document, so a page closed under one left it drawing over the next.
                    if (ChoicePopup.IsOpen) ChoicePopup.Close();
                    else if (OptionInfo.IsOpen) OptionInfo.Hide();
                    else if (!options.CloseResetPrompt()) Show(Page.Main);   // back closes the defaults prompt first
                    return;
                }
                TickOptions(kb, pad);
                return;
            }
            bool back = (kb != null && (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame))
                        || (pad != null && (pad.buttonEast.wasPressedThisFrame || pad.startButton.wasPressedThisFrame));
            if (back)
            {
                if (ChoicePopup.IsOpen) { ChoicePopup.Close(); return; }
                if (page == Page.Choice) actions[actions.Count - 1]?.Invoke();   // the second answer (or the only one)
                else if (page == Page.Main) Close(); else Show(page == Page.Jettison ? Page.Cargo : Page.Main);
                return;
            }
            // The Debug page's tabs: Q / E, LB / RB.
            if (page == Page.Debug && debugTabCount > 1)
            {
                int tab = 0;
                if ((kb != null && kb.qKey.wasPressedThisFrame) || (pad != null && pad.leftShoulder.wasPressedThisFrame)) tab = -1;
                if ((kb != null && kb.eKey.wasPressedThisFrame) || (pad != null && pad.rightShoulder.wasPressedThisFrame)) tab = 1;
                if (tab != 0) { ButtonSound?.Invoke(false); debugTab = (debugTab + tab + debugTabCount) % debugTabCount; Show(Page.Debug); return; }   // Modified: the tab's sound
            }
            int move = Vertical(kb, pad);
            int sideFirst = Sideways(kb, pad);
            // Modified: the keys take over from the mouse; over nothing the first press only shows the highlight.
            if ((move != 0 || sideFirst != 0) && KeysTakeOver()) { Highlight(); HoverSound?.Invoke(); return; }
            int indexBefore = index;
            bool gridMoved = false;
            bool debugGrid = page == Page.Debug && items.Count > 0 && index >= 0 && index < items.Count;
            if (debugGrid && move != 0 && optionRows.TryGetValue(items[index], out var gridRow) && CheatsCatalog.MoveVertical(gridRow.Field, move))
            {
                move = 0;   // the item grid moved its pick a row
                gridMoved = true;
            }
            if (debugGrid && move != 0)
            {
                // The Debug page moves on screen (SpatialNav): the toggles stand two to a row, the Give items buttons
                // side by side; no wrapping round.
                var next = SpatialNav.Next(items, items[index], 0, move, v => v.resolvedStyle.display != DisplayStyle.None);
                if (next != null)
                {
                    index = items.IndexOf(next);
                    Highlight();
                    if (scroll != null && scroll.contentContainer.Contains(next)) scroll.ScrollTo(next);
                }
                move = 0;
            }
            if (move != 0 && items.Count > 0)
            {
                // A press wraps round at the ends, a held key stops there.
                index = moveRepeat.Fresh ? (index + move + items.Count) % items.Count : Mathf.Clamp(index + move, 0, items.Count - 1);
                Highlight();
                if (scroll != null && scroll.contentContainer.Contains(items[index])) scroll.ScrollTo(items[index]);
                else if (scroll != null) scroll.scrollOffset += new Vector2(0f, move * 120f);
            }
            int side = sideFirst;
            // Modified: a titled question's answers stand side by side: left / right move between them.
            if (side != 0 && page == Page.Choice && choiceTitle != null && items.Count > 1)
            {
                int next = Mathf.Clamp(index + side, 0, items.Count - 1);
                if (next != index) { index = next; Highlight(); HoverSound?.Invoke(); }
                side = 0;
            }
            var current = index < items.Count ? items[index] : null;
            optionRows.TryGetValue(current ?? backdrop, out var option);
            if (side != 0 && debugGrid && (option == null || !option.StepsSideways))
            {
                // Left / right move to the item beside (a toggle used to flip); steppers and sliders still step.
                var next = SpatialNav.Next(items, current, side, 0, v => v.resolvedStyle.display != DisplayStyle.None);
                if (next != null) { index = items.IndexOf(next); Highlight(); current = next; optionRows.TryGetValue(current, out option); }
            }
            else if (side != 0 && option != null && (sideRepeat.Fresh || option.StepsSideways)) option.Step(side);
            if (index != indexBefore || gridMoved) HoverSound?.Invoke();   // Modified: the arrows' sound
            bool confirm = (kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame))
                           || (pad != null && pad.buttonSouth.wasPressedThisFrame);
            if (!confirm || current == null) return;
            if (pointerDriven && pointerItem == null) { KeysTakeOver(); Highlight(); return; }   // Modified: nothing marked yet
            ButtonSound?.Invoke(false);   // Modified: the entry's sound (a click has its own)
            if (option != null) option.Activate();
            else actions[index]?.Invoke();
        }
    }
}
