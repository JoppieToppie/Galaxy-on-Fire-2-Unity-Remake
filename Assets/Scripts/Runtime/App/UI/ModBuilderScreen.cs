// ModBuilderScreen.cs
// Remake-only: what the Mod Builder's two screens share (Modding.ModBuilder): ModBuilderView over the Station scene (its
// hangar, Space Lounge and star map) and ModBuilderSpaceView over the Space scene (a station's orbit). Built in code with
// Resources/GoF2ModBuilder/ModBuilder.uss:
//   top bar      the project, the kinds of content (each edited where it lives in the game: ModBuilder.PlaceOf; a kind of
//                another scene loads it, ModBuilder.GoTo), Undo / Redo, the screen's own buttons, Menu (Options, Save, Exit)
//   panels       a left and a right panel per kind (the screen fills the kinds it edits)
//   modal        pickers (tiles with icons, in sections), confirmations, a name prompt, the reference picker (ModRefs: the
//                game's content, the project's own and other mods', whose pick makes that mod a dependency)
//   status       one line at the foot: what happened, the project's problems as the game read it
// Edits mark the project dirty and are saved 0.4 s after the last one (a save point is an undo step, ModBuilder.History);
// RequestReload lets the game read the project again (ModBuilder.Reload) and waits for the mods' models (ReloadDone).
// Plain C#.

using System;
using Newtonsoft.Json.Linq;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]   // Open: cleared at SubsystemRegistration (ModBuilderScreenAi)
    public abstract partial class ModBuilderScreen
    {
        protected static string T(string key, string english) => Localization.Extra(key, english);

        /// <summary>An add part's role (CustomAddPart) as the builder names it.</summary>
        public static string PartRoleName(string role) =>
            role == CustomAddPart.EngineGlow ? T("mbPartEngineGlow", "Engine glow")
            : role == CustomAddPart.Engine ? T("mbPartEngine", "NPC engine glow") : T("mbPartLights", "Lights");

        protected readonly Action<bool> sound;
        protected readonly VisualElement root, modal;
        protected readonly Label status, projectLabel;
        protected VisualElement uiTop, uiLeft, uiRight;
        protected readonly VisualElement[] leftGroups = new VisualElement[ModBuilder.KindCount], rightGroups = new VisualElement[ModBuilder.KindCount];
        readonly Button[] kindTabs = new Button[ModBuilder.KindCount];
        protected Button undoButton, redoButton;
        protected ModBuilder.Kind kind = (ModBuilder.Kind)(-1);
        protected ModProject Project => ModBuilder.Project;

        // saving and reloading
        protected bool reloadPending, reloading, saveDirty;
        protected float reloadAtMs, saveAtMs, nowMs;
        /// <summary>Things to do once the game has read the project again (an item's number to use, Update).</summary>
        protected readonly List<Action> afterReload = new List<Action>();

        string statusText;
        float statusMs;
        bool statusError;

        /// <summary>The kinds in the top bar's order: the hangar's, the lounge's, the map's and space's, the rooms, the campaign.</summary>
        static readonly (string key, string english, ModBuilder.Kind kind)[] KindTabs =
        {
            ("mbShips", "Ships", ModBuilder.Kind.Ships), ("mbItems", "Items", ModBuilder.Kind.Items), ("mbFx", "Weapon fx", ModBuilder.Kind.WeaponFx),
            ("mbPlayerInfrastructure", "Player-built stations & gates", ModBuilder.Kind.PlayerInfrastructure),
            ("mbAdvancedEconomy", "Advanced economy", ModBuilder.Kind.AdvancedEconomy),
            ("mbNpcFactionWar", "NPC faction warfare", ModBuilder.Kind.NpcFactionWarfare),
            ("mbSkins", "Skins", ModBuilder.Kind.Skins), ("mbKits", "Ship kits", ModBuilder.Kind.Kits), ("mbBlueprints", "Blueprints", ModBuilder.Kind.Blueprints),
            ("mbCharacters", "Characters", ModBuilder.Kind.Characters), ("mbQuests", "Missions", ModBuilder.Kind.Quests), ("mbAudio", "Audio", ModBuilder.Kind.Audio),
            ("mbSystems", "Systems", ModBuilder.Kind.Systems), ("mbModRaces", "Races", ModBuilder.Kind.Races), ("mbStations", "Stations", ModBuilder.Kind.Stations), ("mbNpcShips", "NPC ships", ModBuilder.Kind.NpcShips),
            ("mbInteriors", "Hangars & bars", ModBuilder.Kind.Interiors), ("mbCampaigns", "Campaign", ModBuilder.Kind.Campaigns),
            ("mbScripts", "Scripts", ModBuilder.Kind.Scripts),
        };

        /// <summary>Where each kind is edited, for the tabs' tooltips.</summary>
        static string PlaceName(ModBuilder.Kind k) => ModBuilder.PlaceOf(k) switch
        {
            ModBuilder.Place.Lounge => T("mbPlaceLounge", "Edited in the Space Lounge"),
            ModBuilder.Place.Map => T("mbPlaceMap", "Edited on the star map"),
            ModBuilder.Place.Space => T("mbPlaceSpace", "Edited in space"),
            _ => k == ModBuilder.Kind.Interiors ? T("mbPlaceRoom", "Edited in the room itself") : T("mbPlaceHangar", "Edited in the hangar"),
        };

        protected ModBuilderScreen(VisualElement parent, Action<bool> sound)
        {
            this.sound = sound;
            var sheet = Resources.Load<StyleSheet>("GoF2ModBuilder/ModBuilder");
            root = new VisualElement { name = "modBuilder", pickingMode = PickingMode.Ignore };
            root.AddToClassList("mbv-root");
            if (sheet != null) root.styleSheets.Add(sheet);
            parent.Add(root);
            // W A S D typed into the builder's text fields are the UI's Navigate too: the field keeps them and its focus (the
            // station menu does the same for its root; over the flight HUD nothing else would).
            root.RegisterCallback<NavigationMoveEvent>(e =>
            {
                if (!TextFieldKeys.IsTyping(e, root.focusController?.focusedElement as VisualElement)) return;
                e.StopPropagation();
                root.focusController?.IgnoreEvent(e);
            }, TrickleDown.TrickleDown);
            // So are Space and Enter (the UI's Submit, MenuConfirm): a typed space pressed no button.
            root.RegisterCallback<NavigationSubmitEvent>(e =>
            {
                if (!TextFieldKeys.IsTyping(e, root.focusController?.focusedElement as VisualElement)) return;
                e.StopPropagation();
                root.focusController?.IgnoreEvent(e);
            }, TrickleDown.TrickleDown);
            BuildViewport(root);

            // ---- top bar ----
            var top = uiTop = Add(root, new VisualElement(), "mbv-top");
            var titleBox = Add(top, new VisualElement(), "mbv-title-box");
            Add(titleBox, new Label(T("mbTitle", "Mod Builder").ToUpperInvariant()), "mbv-title", "gof-semibold");
            projectLabel = Add(titleBox, new Label(), "mbv-project");
            // The kinds of content: a strip that scrolls sideways when the screen is narrow (the buttons never give way).
            var kindsScroll = Add(top, new ScrollView(ScrollViewMode.Horizontal), "mbv-kinds-scroll");
            kindsScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            kindsScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            new DragScroll(kindsScroll);
            var kinds = Add(kindsScroll, new VisualElement(), "mbv-kinds");
            foreach (var (k, e, kd) in KindTabs) KindTab(kinds, T(k, e), kd);
            // Rework: the strip cut kinds off with no sign of them (12 don't fit at 16:9, half at 1:1). When it overflows a
            // More button after it lists them all (the options' drop-down, the current one ticked); a pick scrolls the strip
            // to its tab.
            this.kindsScroll = kindsScroll;
            kindsMore = TopButton(top, T("mbMoreKinds", "More") + "  ↓", OpenKindList, "mbv-kinds-more");
            kindsMore.style.display = DisplayStyle.None;
            void Fit()
            {
                // The tabs' own extent (the strip itself is sized to the view, its tabs run past it).
                float end = kinds.childCount > 0 ? kinds[kinds.childCount - 1].layout.xMax : 0f;
                // The row as wide as its tabs: sized to the view, the ScrollView had nothing to scroll, and a picked kind past
                // the view's end stayed out of sight (the theme has no default ScrollView styles to size the content).
                if (end > 0f && Mathf.Abs(kinds.resolvedStyle.minWidth.value - end) > 0.5f)
                {
                    kinds.style.minWidth = end;
                    kindsScroll.contentContainer.style.minWidth = end;
                    int at = (int)kind;   // the current kind's tab in view, now that there is something to scroll
                    if (at >= 0 && at < kindTabs.Length && kindTabs[at] != null)
                        kindsScroll.schedule.Execute(() => { if (kindsScroll.contentContainer.Contains(kindTabs[at])) kindsScroll.ScrollTo(kindTabs[at]); });
                }
                bool over = end > kindsScroll.contentViewport.layout.width + 1f;
                kindsMore.style.display = over ? DisplayStyle.Flex : DisplayStyle.None;
            }
            kinds.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            kindsScroll.RegisterCallback<GeometryChangedEvent>(_ => Fit());
            undoButton = TopButton(top, T("mbUndo", "Undo"), () => UndoRedo(false), "mbv-undo-button");
            redoButton = TopButton(top, T("mbRedo", "Redo"), () => UndoRedo(true), "mbv-redo-button");
            // The AI tools (the MCP server's tab) aren't content: their own button, again = back to the kind before.
            aiButton = TopButton(top, T("mbAiTools", "AI tools"), () =>
            {
                sound(false);
                SelectKind(kind == ModBuilder.Kind.AiTools ? kindBeforeAi : ModBuilder.Kind.AiTools);
            }, "mbv-ai-button");
            AddTopButtons(top);
            TopButton(top, Localization.Get(172), ShowMenu, "mbv-menu-button");   // "Menu", like the station's

            // ---- the panels, one group per kind ----
            uiLeft = Add(root, new VisualElement(), "mbv-left", "mbv-panel");
            uiRight = Add(root, new VisualElement(), "mbv-right", "mbv-panel");
            for (int k = 0; k < ModBuilder.KindCount; k++)
            {
                leftGroups[k] = Add(uiLeft, new VisualElement(), "mbv-group");
                rightGroups[k] = Add(uiRight, new VisualElement(), "mbv-group");
                leftGroups[k].style.display = rightGroups[k].style.display = DisplayStyle.None;
            }
            BuildAiPanels(leftGroups[(int)ModBuilder.Kind.AiTools], rightGroups[(int)ModBuilder.Kind.AiTools]);

            status = new Label { pickingMode = PickingMode.Ignore };
            status.AddToClassList("mbv-status");
            // Clear of the notch / Dynamic Island and the home indicator on phones (the 3D view stays full screen).
            foreach (var e in new[] { uiTop, uiLeft, uiRight, status }) e.AddToClassList(SafeArea.EdgeClass);
            SafeArea.KeepClear(root);
            modal = new VisualElement();
            modal.AddToClassList("mbv-modal");
            modal.RegisterCallback<PointerDownEvent>(e =>
            {
                if (e.target != modal) return;
                if (optionsView == null) CloseModal();
                else if (!optionsView.CloseResetPrompt()) ShowMenu();
            });
            projectLabel.text = Project != null ? Project.Name : "";
        }

        /// <summary>The status line and the modal go over everything the screen added (call at the end of its constructor).</summary>
        protected void FinishLayout()
        {
            root.Add(status);
            root.Add(modal);
        }

        /// <summary>The screen's 3D view under the panels (the pointer over the scene), added first.</summary>
        protected virtual void BuildViewport(VisualElement root) { }
        /// <summary>The screen's own top bar buttons (between Redo and Menu).</summary>
        protected virtual void AddTopButtons(VisualElement top) { }

        // ---- building blocks ---------------------------------------------------------------------------------

        protected static TE Add<TE>(VisualElement parent, TE e, params string[] classes) where TE : VisualElement
        {
            foreach (var c in classes) e.AddToClassList(c);
            parent.Add(e);
            return e;
        }

        protected Button Act(VisualElement parent, string text, Action onClick, params string[] classes)
        {
            var b = new Button(() => { sound(false); onClick(); }) { text = text.ToUpperInvariant() };
            b.AddToClassList("mbv-button");
            foreach (var c in classes) b.AddToClassList(c);
            b.focusable = false;   // keys are the builder's shortcuts, not button presses
            DrawSign(b);
            parent.Add(b);
            return b;
        }

        // The signs' colours: --gof-cyan on the add buttons, --gof-text on the steppers, white under the pointer.
        static readonly Color SignCyan = new Color32(62, 200, 255, 255), SignText = new Color32(216, 236, 247, 255);

        /// <summary>The add buttons' "+" ("+ New ship from .glb") and the steppers' lone "+" / "−" drawn as anti-aliased
        /// strokes (Painter2D, like PadGlyph's symbols): the UI font's glyphs are small and sit low beside the capitals, and
        /// bars made of elements snapped to whole pixels unevenly at the interface's scale (a 1 px across, 2 px upright
        /// at 1.19 units a pixel). The sign is a Label still holding its character, kept invisible, so the button's text
        /// reads the same to the AI tools (McpInput.TextOf); the rest of the label moves into a child Label, since a Button
        /// measures its own text only while it has no children. A button that changes something already there rather
        /// than adding (class mbv-change: "Change a game ship", "Replace a game track") gets a pencil instead, its text
        /// without the "+ ".</summary>
        static void DrawSign(Button b)
        {
            string t = b.text ?? "";
            bool lone = t == "+" || t == "−" || t == "-", change = b.ClassListContains("mbv-change");
            if (!lone && !change && !t.StartsWith("+ ")) return;
            b.text = "";
            b.AddToClassList(lone ? "mbv-sign-only" : "mbv-with-sign");
            var sign = new Label(lone ? t : change ? "" : "+") { pickingMode = PickingMode.Ignore };
            sign.AddToClassList("mbv-sign");
            bool plus = t != "−" && t != "-", hot = false;
            sign.generateVisualContent += ctx =>
            {
                var r = sign.contentRect;
                if (r.width <= 0f || r.height <= 0f) return;
                var p = ctx.painter2D;
                if (change)
                {
                    DrawPencil(p, r.size, hot ? Color.white : SignCyan);
                    return;
                }
                p.lineWidth = Mathf.Max(1.5f, r.height / 6f);
                p.lineCap = LineCap.Butt;
                p.strokeColor = hot ? Color.white : lone ? SignText : SignCyan;
                p.BeginPath();
                p.MoveTo(new Vector2(0f, r.height * 0.5f));
                p.LineTo(new Vector2(r.width, r.height * 0.5f));
                if (plus)
                {
                    p.MoveTo(new Vector2(r.width * 0.5f, 0f));
                    p.LineTo(new Vector2(r.width * 0.5f, r.height));
                }
                p.Stroke();
            };
            b.RegisterCallback<PointerEnterEvent>(_ => { hot = b.enabledInHierarchy; sign.MarkDirtyRepaint(); });
            b.RegisterCallback<PointerLeaveEvent>(_ => { hot = false; sign.MarkDirtyRepaint(); });
            b.Add(sign);
            if (lone) return;
            var label = new Label(change ? t : t.Substring(2).TrimStart()) { pickingMode = PickingMode.Ignore };
            label.AddToClassList("mbv-button-label");
            b.Add(label);
        }

        /// <summary>The change buttons' pencil, filled: its tip at the bottom left, a gap, the body up to the top right.</summary>
        static void DrawPencil(Painter2D p, Vector2 size, Color color)
        {
            // Points along the bottom-left to top-right diagonal (t 0..1), offset across it by +-h.
            const float h = 0.13f;
            Vector2 At(float t, float across) => new Vector2((t + across) * size.x, (1f - t + across) * size.y);
            p.fillColor = color;
            p.BeginPath();
            p.MoveTo(At(0.02f, 0f));
            p.LineTo(At(0.26f, -h));
            p.LineTo(At(0.26f, h));
            p.ClosePath();
            p.Fill();
            p.BeginPath();
            p.MoveTo(At(0.34f, -h));
            p.LineTo(At(0.86f, -h));
            p.LineTo(At(0.86f, h));
            p.LineTo(At(0.34f, h));
            p.ClosePath();
            p.Fill();
        }

        protected Button TopButton(VisualElement parent, string text, Action onClick, string extra = null)
        {
            var b = Act(parent, text, onClick, "mbv-top-button");
            if (extra != null) b.AddToClassList(extra);
            return b;
        }

        ScrollView kindsScroll;
        Button kindsMore;

        /// <summary>The More button: every kind in the drop-down list.</summary>
        void OpenKindList()
        {
            if (ChoicePopup.IsOpenFor(kindsMore)) { ChoicePopup.Close(); return; }
            var names = new string[KindTabs.Length];
            int current = -1;
            for (int i = 0; i < KindTabs.Length; i++)
            {
                names[i] = T(KindTabs[i].key, KindTabs[i].english).ToUpperInvariant();
                if (KindTabs[i].kind == kind) current = i;
            }
            ChoicePopup.Open(kindsMore, names, current, i =>
            {
                var k = KindTabs[i].kind;
                if (k != kind) { sound(false); SelectKind(k); }
            });
        }

        void KindTab(VisualElement parent, string text, ModBuilder.Kind k)
        {
            // The name and the badge as two labels: a Button with text of its own and children lays them over each other.
            var b = new Button { focusable = false };
            b.AddToClassList("mbv-kind");
            Add(b, new Label(text.ToUpperInvariant()) { pickingMode = PickingMode.Ignore }, "mbv-kind-name");
            b.clicked += () => { if (k != kind) { sound(false); SelectKind(k); } };
            b.tooltip = PlaceName(k);
            kindTabs[(int)k] = b;
            parent.Add(b);
        }

        protected Label Heading(VisualElement parent, string text) => Add(parent, new Label(text.ToUpperInvariant()), "mbv-heading", "gof-semibold");

        protected Label Note(VisualElement parent, string text) => Add(parent, new Label(text), "mbv-note");

        protected Label Caption(VisualElement parent, string text) => Add(parent, new Label(text.ToUpperInvariant()), "mbv-label");

        protected VisualElement Row(VisualElement parent, params string[] extra)
        {
            var r = Add(parent, new VisualElement(), "mbv-row");
            foreach (var c in extra) r.AddToClassList(c);
            return r;
        }

        /// <summary>A field's label: a help text in brackets at its end ("Flame size (game units; 24 by default)") goes dim and
        /// smaller on a line under the name, so the narrow label column doesn't wrap the name itself; short units ("(t)",
        /// "(%)", "(optional)") stay as they are.</summary>
        internal static string FieldLabel(string label)
        {
            if (string.IsNullOrEmpty(label) || !label.EndsWith(")")) return label;
            int open = label.LastIndexOf(" (", StringComparison.Ordinal);
            if (open <= 0 || label.Length - open - 3 <= 10) return label;
            string note = label.Substring(open + 2, label.Length - open - 3);
            return label.Substring(0, open) + "\n<color=#9FB3C0>" + note + "</color>";   // dim, at the label's size (never under the caption)
        }

        protected TextField Text(VisualElement parent, string label, string value, int max, Action<string> set, bool multi = false)
        {
            var f = Add(parent, new TextField(FieldLabel(label)) { value = value ?? "", maxLength = max, multiline = multi, isDelayed = true }, "mbv-field");
            if (multi) f.AddToClassList("mbv-field--multi");
            f.RegisterValueChangedCallback(e => set(e.newValue));
            return f;
        }

        protected IntegerField Int(VisualElement parent, string label, int value, int min, int max, Action<int> set)
        {
            var f = Add(parent, new IntegerField(FieldLabel(label)) { value = value, isDelayed = true }, "mbv-field");
            f.RegisterValueChangedCallback(e =>
            {
                int v = Mathf.Clamp(e.newValue, min, max);
                if (v != e.newValue) f.SetValueWithoutNotify(v);
                set(v);
            });
            return f;
        }

        protected FloatField Float(VisualElement parent, string label, float value, float min, float max, Action<float> set)
        {
            var f = Add(parent, new FloatField(FieldLabel(label)) { value = value, isDelayed = true }, "mbv-field");
            f.RegisterValueChangedCallback(e =>
            {
                float v = Mathf.Clamp(e.newValue, min, max);
                if (!Mathf.Approximately(v, e.newValue)) f.SetValueWithoutNotify(v);
                set(v);
            });
            return f;
        }

        /// <summary>An on / off button ("Mirrored: on").</summary>
        protected void FlagButton(VisualElement parent, string label, bool on, Action<bool> set, Action after = null)
        {
            var b = Act(parent, $"{label}: {(on ? T("mbOn", "on") : T("mbOff", "off"))}", () => { set(!on); MarkDirty(); after?.Invoke(); });
            b.EnableInClassList("mbv-toggle--on", on);
        }

        /// <summary>A row of segments, the current one lit; 'pick' gets the picked index.</summary>
        protected void Segments(VisualElement parent, string caption, string[] labels, int current, Action<int> pick)
        {
            if (caption != null) Caption(parent, caption);
            var row = Add(parent, new VisualElement(), "mbv-seg-row");
            for (int i = 0; i < labels.Length; i++)
            {
                int n = i;
                var b = Act(row, labels[i], () => pick(n), "mbv-seg");
                b.EnableInClassList("mbv-seg--on", i == current);
            }
        }

        float nextRemoveCheck;

        /// <summary>Four times a second: the shown kind's Remove buttons only while one of its list's rows is picked (they looked
        /// usable over an empty list; every kind's list is ListRow's mbv-ship-row).</summary>
        protected void UpdateRemoveButtons()
        {
            if (Time.unscaledTime < nextRemoveCheck) return;
            nextRemoveCheck = Time.unscaledTime + 0.25f;
            int k = (int)kind;
            if (k < 0 || k >= leftGroups.Length || leftGroups[k] == null) return;
            bool picked = leftGroups[k].Q(className: "mbv-ship-row--on") != null;
            leftGroups[k].Query<Button>(className: "mbv-remove").ForEach(b => b.SetEnabled(picked));
        }

        /// <summary>A list row with an icon, a name and a line under it (the left panels' lists).</summary>
        protected Button ListRow(VisualElement parent, string name, string sub, bool on, Action pick, Texture2D icon = null, string iconClass = "mbv-ship-icon")
        {
            var row = new Button(() => { sound(false); pick(); }) { focusable = false };
            row.AddToClassList("mbv-ship-row");
            row.EnableInClassList("mbv-ship-row--on", on);
            if (iconClass != null)
            {
                var img = Add(row, new VisualElement { pickingMode = PickingMode.Ignore }, iconClass);
                if (icon != null) img.style.backgroundImage = new StyleBackground(icon);
            }
            var text = Add(row, new VisualElement { pickingMode = PickingMode.Ignore }, "mbv-ship-text");
            Add(text, new Label(name) { pickingMode = PickingMode.Ignore }, "mbv-ship-name");
            if (!string.IsNullOrEmpty(sub)) Add(text, new Label(sub) { pickingMode = PickingMode.Ignore }, "mbv-ship-sub");
            parent.Add(row);
            return row;
        }

        /// <summary>A scrolling list under a heading in a left panel (the kinds' lists).</summary>
        protected ScrollView ListPanel(VisualElement left, string heading)
        {
            Add(left, new Label(heading.ToUpperInvariant()), "mbv-heading", "gof-semibold");
            var scroll = Add(left, new ScrollView(ScrollViewMode.Vertical), "mbv-ship-scroll");
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            new DragScroll(scroll);
            return scroll;
        }

        /// <summary>A scrolling page in a right panel.</summary>
        protected VisualElement PagePanel(VisualElement right)
        {
            var page = Add(right, new ScrollView(ScrollViewMode.Vertical), "mbv-right-scroll");
            page.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            page.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            return Add(page, new VisualElement(), "mbv-page");
        }

        protected static string Pretty(string fileName)
        {
            var s = (fileName ?? "").Replace('_', ' ').Replace('-', ' ').Trim();
            return s.Length == 0 ? "New" : char.ToUpperInvariant(s[0]) + s.Substring(1);
        }

        // ---- kinds --------------------------------------------------------------------------------------------

        /// <summary>A kind is picked in the top bar: in another scene the builder goes there; else the screen shows it.</summary>
        protected void SelectKind(ModBuilder.Kind k)
        {
            if (k != ModBuilder.Kind.AiTools && !EditsHere(k))   // the AI tools' tab is shown wherever the builder is
            {
                if (!TrySaveNow()) return;
                if (ModBuilder.GoTo(k)) return;
            }
            var was = kind;
            if (IsRulesKind(was) && was != k)
            {
                CloseModal();
                configurationPageRevision = -1;
                RequestReload(false);
            }
            if (k == ModBuilder.Kind.AiTools && was != ModBuilder.Kind.AiTools && (int)was >= 0) kindBeforeAi = was;
            kind = k;
            aiButton?.EnableInClassList("mbv-top-button--on", k == ModBuilder.Kind.AiTools);
            // Over the star map the panels go opaque: the systems' names read through them (Systems).
            uiTop?.parent?.EnableInClassList("mbv-on-map", ModBuilder.PlaceOf(k) == ModBuilder.Place.Map);
            ModBuilder.OpenKind = k;
            for (int i = 0; i < ModBuilder.KindCount; i++)
            {
                leftGroups[i].style.display = i == (int)k ? DisplayStyle.Flex : DisplayStyle.None;
                rightGroups[i].style.display = i == (int)k ? DisplayStyle.Flex : DisplayStyle.None;
                kindTabs[i]?.EnableInClassList("mbv-kind--on", i == (int)k);
            }
            ShowKind(k, was);
            if (k == ModBuilder.Kind.AiTools) ShowAiTools();
            // The strip shows the picked kind's tab (picked from the More list, or by a kind of another place).
            var tab = (int)k >= 0 && (int)k < kindTabs.Length ? kindTabs[(int)k] : null;
            if (tab != null && kindsScroll != null)
                kindsScroll.schedule.Execute(() => { if (kindsScroll.contentContainer.Contains(tab)) kindsScroll.ScrollTo(tab); });
        }

        /// <summary>The kinds this screen edits (the others are another scene's).</summary>
        protected abstract bool EditsHere(ModBuilder.Kind k);
        /// <summary>The screen switches to a kind it edits ('was' the one before, -1 at the start).</summary>
        protected abstract void ShowKind(ModBuilder.Kind k, ModBuilder.Kind was);

        // ---- editing ------------------------------------------------------------------------------------------------

        protected void MarkDirty()
        {
            saveDirty = true;
            saveAtMs = nowMs + 400f;
        }

        protected void SaveNow() => TrySaveNow();

        bool historyPending;
        void CaptureHistory()
        {
            try
            {
                ModBuilder.History?.Commit();
                historyPending = false;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                historyPending = true;
                saveAtMs = nowMs + 2000f;
                Status("Project saved. Undo history unavailable, will retry. " + e.Message, true);
            }
        }

        protected bool TrySaveNow()
        {
            try
            {
                Project?.Save();
                CaptureHistory();
                saveDirty = false;
                return true;
            }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            {
                saveDirty = true;
                saveAtMs = nowMs + 2000f;
                Status("Could not save the project: " + e.Message + " (will retry).", true);
                return false;
            }
        }

        /// <summary>The game reads the project again soon ('soon': a structural change, half a second after the last one).</summary>
        protected void RequestReload(bool soon)
        {
            MarkDirty();
            reloadPending = true;
            reloadAtMs = nowMs + (soon ? 600f : 0f);
        }

        /// <summary>A reload may start now (not while a drag edits something).</summary>
        protected virtual bool CanReload => true;
        /// <summary>The game has read the project again and built what it needs (the mods' models).</summary>
        protected virtual bool ReloadDone => ModShips.Ready && !ModLoading.Busy;
        protected virtual void OnReloadStarted() { }
        protected virtual void OnReloaded() { }

        // ---- undo / redo (ModBuilder.History) --------------------------------------------------------------------

        /// <summary>The top bar's Undo / Redo follow what the history holds (an edit not saved yet can be undone too).</summary>
        void UpdateUndoButtons()
        {
            var h = ModBuilder.History;
            undoButton?.SetEnabled(h != null && (h.CanUndo || saveDirty));
            redoButton?.SetEnabled(h != null && h.CanRedo && !saveDirty);
        }

        /// <summary>The screen remembers what is picked before a step is undone; the returned action picks it again.</summary>
        protected virtual Action BeforeUndo() => null;
        /// <summary>A drag is under way: no undo meanwhile.</summary>
        protected virtual bool Dragging => false;

        /// <summary>Back (or forward) one step: the project's files as they were, read again by the game; what was worked on
        /// stays picked when it still exists.</summary>
        protected void UndoRedo(bool redo)
        {
            var h = ModBuilder.History;
            if (h == null || Project == null || Dragging) return;
            string error = ExternalUndo(redo);
            if (error != null) Status(error, true);
        }

        // ---- modal ----------------------------------------------------------------------------------------------

        protected bool ModalOpen => modal.ClassListContains("mbv-modal--shown");

        /// <summary>A picker of tiles; a choice without an action is a section's heading.</summary>
        protected void ShowPicker(string title, List<(string name, Texture2D icon, Action pick)> choices, bool search = false)
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--list", "mbv-panel");
            Heading(box, title);
            var scroll = new ScrollView(ScrollViewMode.Vertical);
            scroll.AddToClassList("mbv-picker-scroll");
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            new DragScroll(scroll);
            var grid = Add(scroll, new VisualElement(), "mbv-picker-grid");
            void Fill(string filter)
            {
                grid.Clear();
                var words = (filter ?? "").ToLowerInvariant().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                string heading = null;
                foreach (var (name, icon, pick) in choices)
                {
                    if (pick == null) { heading = name; continue; }   // a section's heading: shown before its first match
                    if (words.Length > 0 && !words.All(w => name.ToLowerInvariant().Contains(w))) continue;
                    if (heading != null) { Add(grid, new Label(heading.ToUpperInvariant()), "mbv-picker-heading", "gof-semibold"); heading = null; }
                    var tile = new Button(() => { sound(false); CloseModal(); pick(); }) { focusable = false };
                    tile.AddToClassList("mbv-tile");
                    var img = Add(tile, new VisualElement { pickingMode = PickingMode.Ignore }, "mbv-tile-icon");
                    if (icon != null) img.style.backgroundImage = new StyleBackground(icon);
                    Add(tile, new Label(name) { pickingMode = PickingMode.Ignore }, "mbv-tile-name");
                    grid.Add(tile);
                }
            }
            if (search || choices.Count > 24)
            {
                var field = Add(box, new TextField { maxLength = 60 }, "mbv-field", "mbv-search");
                field.textEdition.placeholder = T("mbSearch", "Search");
                field.RegisterValueChangedCallback(e => Fill(e.newValue));
                field.schedule.Execute(() => field.Focus());
            }
            box.Add(scroll);
            Fill(null);
            Act(box, T("mbCancel", "Cancel"), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
        }

        protected void Confirm(string title, string text, Action yes)
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--small", "mbv-panel");
            Heading(box, title);
            Add(box, new Label(text), "mbv-confirm-text");
            var row = Add(box, new VisualElement(), "mbv-row");
            Act(row, Localization.Get(134), () => { CloseModal(); yes(); }, "mbv-danger");
            Act(row, Localization.Get(135), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
        }

        /// <summary>Asks for a line of text (a name); OK hands it over when it isn't empty.</summary>
        protected void AskText(string title, string label, string value, Action<string> ok, int max = 40)
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--small", "mbv-panel");
            Heading(box, title);
            var field = Add(box, new TextField(label) { value = value ?? "", maxLength = max }, "mbv-field");
            var row = Add(box, new VisualElement(), "mbv-row");
            void Done()
            {
                string v = field.value?.Trim();
                if (string.IsNullOrEmpty(v)) { field.Focus(); return; }
                CloseModal();
                ok(v);
            }
            field.RegisterCallback<KeyDownEvent>(e => { if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) { e.StopPropagation(); Done(); } }, TrickleDown.TrickleDown);
            PhoneKeyboard.Attach(field, () => { Done(); return false; });   // phones (#224): the system's input box, Done = OK
            Act(row, T("mbOk", "OK"), Done);
            Act(row, T("mbCancel", "Cancel"), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
            field.schedule.Execute(() => field.Focus());
        }

        /// <summary>A button that opens Edit as JSON for an entry (every field the modding guide lists, the builder's pages
        /// or not).</summary>
        protected void JsonButton(VisualElement page, JObject target, Action after, string note = null)
        {
            var row = Row(page);
            Act(row, T("mbEditJson", "Edit as JSON…"), () => EditJson(target, after, note), "mbv-step");
        }

        /// <summary>The entry's JSON in a text box; Apply puts it back in place (the same object, so the page's references
        /// stay), after checking it parses. Every field of the modding guide can be set this way.</summary>
        protected void EditJson(JObject target, Action after, string note = null)
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--list", "mbv-panel");
            Heading(box, T("mbEditJson", "Edit as JSON…"));
            Note(box, note ?? T("mbEditJsonNote", "Any field the modding guide lists for this entry can go here."));
            var error = Add(box, new Label(), "mbv-note", "mbv-warn");
            error.style.display = DisplayStyle.None;
            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            var field = Add(scroll, new TextField { value = target.ToString(Newtonsoft.Json.Formatting.Indented), multiline = true, maxLength = 200000 }, "mbv-field", "mbv-script");
            var row = Add(box, new VisualElement(), "mbv-row");
            Act(row, T("mbApply", "Apply"), () =>
            {
                JObject parsed;
                try { parsed = JObject.Parse(field.value); }
                catch (Exception e)
                {
                    error.text = "× " + e.Message;
                    error.style.display = DisplayStyle.Flex;
                    return;
                }
                target.RemoveAll();
                foreach (var p in parsed.Properties().ToList()) target.Add(p.Name, p.Value.DeepClone());
                CloseModal();
                MarkDirty();
                after?.Invoke();
            });
            Act(row, T("mbCancel", "Cancel"), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
        }

        int configurationModalRevision = -1;
        int configurationPageRevision = -1;
        protected static bool IsRulesKind(ModBuilder.Kind k) => k == ModBuilder.Kind.AdvancedEconomy || k == ModBuilder.Kind.NpcFactionWarfare;
        protected void RefreshRulesPage()
        {
            if (kind == ModBuilder.Kind.AdvancedEconomy) ShowAdvancedEconomyRules();
            else if (kind == ModBuilder.Kind.NpcFactionWarfare) ShowNpcFactionWarRules();
        }
        void CheckConfigurationModal()
        {
            if (configurationModalRevision < 0 || Project == null || configurationModalRevision == Project.ConfigurationRevision) return;
            CloseModal();
            Status("Configuration changed outside this editor. Reopen it to see the current values.", true);
        }

        protected void CloseModal()
        {
            configurationModalRevision = -1;
            DropPendingAsk();
            modal.RemoveFromClassList("mbv-modal--shown");
            modal.RemoveFromClassList("mbv-modal--options");
            modal.Clear();
            optionsView = null;
        }

        // ---- references (ModRefs) ---------------------------------------------------------------------------------

        /// <summary>A picker of the game's, the project's own and the other mods' content of a kind, in sections; another mod's
        /// pick makes that mod a dependency (the game reads the project again so it is on). 'none' adds a first tile that
        /// clears the field.</summary>
        protected void PickRef(RefKind refKind, string title, Action<RefEntry> pick, Func<RefEntry, bool> filter = null, string none = null, bool registerDependency = true)
        {
            var choices = new List<(string, Texture2D, Action)>();
            if (none != null) choices.Add((none, null, () => pick(null)));
            string group = null;
            foreach (var e in ModRefs.List(refKind, Project))
            {
                if (filter != null && !filter(e)) continue;
                if (e.group != group)
                {
                    group = e.group;
                    string head = e.group == ModRefs.GameGroup ? T("mbFromGame", "The game") : e.own ? string.Format(T("mbFromThisMod", "This mod: {0}"), e.group)
                                : string.Format(T("mbFromMod", "Mod: {0} (becomes a dependency)"), e.group);
                    choices.Add((head, null, null));
                }
                var entry = e;
                choices.Add((string.IsNullOrEmpty(e.sub) ? e.name : $"{e.name}\n{e.sub}", RefIcon(refKind, e), () =>
                {
                    if (registerDependency && ModRefs.Use(Project, entry))
                    {
                        Status(string.Format(T("mbDependencyAdded", "\"{0}\" is now a dependency: it is on whenever this mod is."), entry.group), false);
                        RequestReload(false);
                    }
                    pick(entry);
                }));
            }
            ShowPicker(title, choices, true);
        }

        /// <summary>A reference entry's icon (an item's or a ship's shop icon; a race emblem for systems).</summary>
        protected static Texture2D RefIcon(RefKind k, RefEntry e)
        {
            switch (k)
            {
                case RefKind.Item: return e.icon >= 0 ? ItemInfo.ItemIcon(e.icon) : null;
                case RefKind.Ship:
                    if (e.icon >= 0) return ItemInfo.ShipIcon(e.icon);
                    int i = ModContent.ShipIndexOf(e.value);
                    return i >= 0 ? ItemInfo.ShipIcon(i) : null;
                default: return null;
            }
        }

        /// <summary>A stored reference as a label ("Falcon (Ship Pack)"), or the 'none' text.</summary>
        protected string RefLabel(RefKind k, string value, string none) => string.IsNullOrEmpty(value) ? none : ModRefs.Label(k, value, Project);

        /// <summary>A field that names other content: its current pick and a Choose… button (and × to clear it when 'clear').</summary>
        protected void RefField(VisualElement parent, string caption, RefKind k, string value, Action<string> set, string none = null, bool clear = true,
                                Func<RefEntry, bool> filter = null, bool registerDependency = true)
        {
            Caption(parent, caption);
            var row = Row(parent);
            Add(row, new Label(RefLabel(k, value, none ?? T("mbNone", "none"))), "mbv-inline-label");
            Act(row, T("mbChoose", "Choose…"), () => PickRef(k, caption, e => set(e?.value), filter, registerDependency: registerDependency));
            if (clear && !string.IsNullOrEmpty(value)) Act(row, "×", () => set(null), "mbv-step");
        }

        // ---- files --------------------------------------------------------------------------------------------

        bool picking;
        protected string pickedName;

        /// <summary>The system's file picker (ModImport.Pick, polled); 'handle' gets the copied file, which goes afterwards.</summary>
        protected void PickRaw(string title, string filterName, string[] extensions, Action<ModImport.Picked> handle)
        {
            if (picking || Project == null) return;
            if (!ModImport.Available) { Status(T("mbNoPicker", "No file picker here: put the file into the project's folder."), true); return; }
            picking = true;
            var poll = ModImport.Pick(title, filterName, extensions);
            ModImport.Picked picked = null;
            root.schedule.Execute(() =>
            {
                picked = poll();
                if (picked == null) return;
                picking = false;
                if (picked.cancelled) return;
                if (picked.error != null) { Status(string.Format(T("mbPickFailed", "The file couldn't be read: {0}"), picked.error), true); return; }
                try { pickedName = picked.name; handle(picked); }
                catch (Exception e) { Status(string.Format(T("mbPickFailed", "The file couldn't be read: {0}"), e.Message), true); }
                finally { ModImport.Discard(picked.path); }
            }).Every(200).Until(() => picked != null);
        }

        /// <summary>The picker for one kind of file: its first bytes must be 'magic', else 'wrong' is shown.</summary>
        protected void PickFile(string title, string filterName, string extension, byte[] magic, string wrong, Action<string> use) =>
            PickRaw(title, filterName, new[] { extension }, picked =>
            {
                var head = new byte[magic.Length];
                using (var f = System.IO.File.OpenRead(picked.path)) f.Read(head, 0, head.Length);
                if (!head.SequenceEqual(magic)) { Status(wrong, true); return; }
                use(picked.path);
            });

        /// <summary>A model: a .glb (glTF binary) as it is, or the game's own .aem (an original-game mod's), converted to a .glb
        /// first (Modding.AemImport); 'use' gets a .glb file. After an .aem, pickedAemLength is its length along the nose
        /// (game units: a ship's modelLength, so it keeps the size it had in the game), else 0.</summary>
        protected void PickGlb(string title, Action<string> use) =>
            PickRaw(title, T("mbModelFilter", "Models (.glb, .aem)"), new[] { "glb", "aem" }, picked =>
            {
                pickedAemLength = 0f;
                var head = new byte[8];
                using (var f = System.IO.File.OpenRead(picked.path)) f.Read(head, 0, head.Length);
                if (head[0] == 'g' && head[1] == 'l' && head[2] == 'T' && head[3] == 'F') { use(picked.path); return; }
                if (!AemImport.Is(head))
                {
                    Status(T("mbNotModel", "That isn't a .glb or .aem model. In Blender: File > Export > glTF 2.0, glTF Binary."), true);
                    return;
                }
                var model = AemImport.Read(System.IO.File.ReadAllBytes(picked.path), out string error);
                if (model == null) { Status(string.Format(T("mbPickFailed", "The file couldn't be read: {0}"), error), true); return; }
                string glb = System.IO.Path.Combine(Application.temporaryCachePath, "aem_" + Guid.NewGuid().ToString("N") + ".glb");
                System.IO.File.WriteAllBytes(glb, AemImport.ToGlb(model, System.IO.Path.GetFileNameWithoutExtension(picked.name ?? "model")));
                pickedAemLength = model.Length;
                try { use(glb); if (model.truncated) Status("Truncated .aem: only partial geometry was imported.", true); }
                finally { try { System.IO.File.Delete(glb); } catch { } }
            });

        /// <summary>The last picked model's length when it was an .aem (game units), else 0 (PickGlb).</summary>
        protected float pickedAemLength;

        /// <summary>The picker for an image (ImageImport: PNG, JPG, TGA, BMP, DDS, the game's .aei): 'use' gets it as a PNG
        /// (a temporary file, copied into the project by 'use').</summary>
        protected void PickImage(string title, Action<string> use) =>
            PickRaw(title, T("mbImageFilter", "Images"), ImageImport.Extensions, picked =>
            {
                string png = ImageImport.ToPng(picked.path, picked.name, out string error);
                if (png == null) { Status(error, true); return; }
                try { use(png); }
                finally { try { System.IO.File.Delete(png); } catch { } }
            });

        /// <summary>PickImage that also takes an animated texture as it is (a GIF or a .webm / .mp4 video, by its first bytes;
        /// Modding.ModAnimatedTextures): 'use' gets a temporary file with its type's extension (.png for a still image).</summary>
        protected void PickTexture(string title, Action<string> use) =>
            PickRaw(title, T("mbImageFilter", "Images"), ImageImport.Extensions.Concat(new[] { "gif", "webm", "mp4" }).ToArray(), picked =>
            {
                string ext = AnimatedExtension(picked.path), error = null;
                string file = ext != null ? System.IO.Path.Combine(Application.temporaryCachePath, "anim_" + Guid.NewGuid().ToString("N") + ext)
                    : ImageImport.ToPng(picked.path, picked.name, out error);
                if (file == null) { Status(error, true); return; }
                try
                {
                    if (ext != null) System.IO.File.Copy(picked.path, file, true);
                    use(file);
                }
                finally { try { System.IO.File.Delete(file); } catch { } }
            });

        /// <summary>".gif", ".webm" or ".mp4" by the file's first bytes; null for anything else.</summary>
        public static string AnimatedExtension(string path)
        {
            var h = new byte[12];
            int n;
            using (var f = System.IO.File.OpenRead(path)) n = f.Read(h, 0, h.Length);
            if (n >= 4 && h[0] == 'G' && h[1] == 'I' && h[2] == 'F' && h[3] == '8') return ".gif";
            if (n >= 4 && h[0] == 0x1A && h[1] == 0x45 && h[2] == 0xDF && h[3] == 0xA3) return ".webm";
            if (n >= 8 && h[4] == 'f' && h[5] == 't' && h[6] == 'y' && h[7] == 'p') return ".mp4";
            return null;
        }

        /// <summary>A sound or music file (.ogg, .wav, .mp3): 'use' gets a temporary copy whose extension is its type (the
        /// pickers' copy is "picked.tmp", which ModProject.SetAudio turned into .ogg whatever the file was).</summary>
        protected void PickAudio(string title, Action<string> use) =>
            PickRaw(title, T("mbAudioFilter", "Sound files"), new[] { "ogg", "wav", "mp3" }, picked =>
            {
                string ext = ModAudio.ExtensionOf(ModAudio.SniffFile(picked.path));
                if (ext == null)
                {
                    ext = System.IO.Path.GetExtension(picked.name ?? "").ToLowerInvariant();
                    if (ModAudio.TypeOf(ext) == AudioType.UNKNOWN) { Status(T("mbNotAudio", "That isn't an .ogg, .wav or .mp3 file."), true); return; }
                }
                string copy = System.IO.Path.Combine(Application.temporaryCachePath, "audio_" + Guid.NewGuid().ToString("N") + ext);
                System.IO.File.Copy(picked.path, copy, true);
                try { use(copy); }
                finally { try { System.IO.File.Delete(copy); } catch { } }
            });

        // ---- the Menu (like the station's: Options, leaving) ----------------------------------------------------

        protected OptionsView optionsView;

        /// <summary>The top bar's Menu (or Esc with nothing else open): Resume, Options (the game's, OptionsView), Save and
        /// Exit the Mod Builder (back to the projects page).</summary>
        protected void ShowMenu()
        {
            CloseModal();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--menu", "mbv-panel");
            Heading(box, Localization.Get(172));
            Act(box, T("mbResume", "Resume"), CloseModal, "mbv-menu-item");
            Act(box, Localization.Get(31), ShowOptions, "mbv-menu-item");   // Options
            Act(box, T("mbDependencies", "Dependencies"), ShowDependencies, "mbv-menu-item");
            Act(box, T("mbModDetails", "Mod details"), ShowModDetails, "mbv-menu-item");
            Act(box, T("mbModDocumentation", "Modding documentation"), ShowModdingDocumentation, "mbv-menu-item");
            Act(box, T("mbFlightRules", "Flight rules"), ShowFlightRules, "mbv-menu-item");
            Act(box, T("mbTranslations", "Translations"), () => ShowTranslations(ModProject.TextLanguages[0]), "mbv-menu-item");
            Act(box, T("mbOptimize", "Optimize models and textures"), () => OpenOptimize(), "mbv-menu-item");
            Act(box, T("mbSave", "Save"), () => { if (!TrySaveNow()) return; CloseModal(); Status(T("mbSaved", "Saved."), false); }, "mbv-menu-item");
            Act(box, T("mbExitBuilder", "Exit the Mod Builder"), () => { if (!TrySaveNow()) return; CloseModal(); ModBuilder.End(); }, "mbv-menu-item", "mbv-danger");
            modal.AddToClassList("mbv-modal--shown");
        }

        // Documentation uses the same read-only source as MCP read_guide. Load only when opened;
        // never reparse the full reference during a builder update or in space.
        VisualElement DocumentationBox(string heading)
        {
            CloseModal();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--list", "mbv-panel");
            Heading(box, heading);
            modal.AddToClassList("mbv-modal--shown");
            return box;
        }

        ScrollView DocumentationScroll(VisualElement box)
        {
            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            new DragScroll(scroll);
            return scroll;
        }

        void ShowModdingDocumentation()
        {
            ModdingGuide.Preload();
            var box = DocumentationBox(T("mbModDocumentation", "Modding documentation"));
            Note(box, T("mbModDocumentationIntro", "The bundled modding guide. The same files and sections are available to an MCP assistant through read_guide."));
            var query = Add(box, new TextField { maxLength = 200 }, "mbv-field", "mbv-search");
            Act(box, T("mbModDocumentationSearch", "Search documentation"), () => ShowModdingGuideSearch(query.value), "mbv-step");
            var scroll = DocumentationScroll(box);
            foreach (var (file, about) in ModdingGuide.Files)
            {
                if (!ModdingGuide.Has(file)) continue;
                string selected = file;
                Act(scroll, file, () => ShowModdingGuideFile(selected), "mbv-menu-item");
                Note(scroll, about);
            }
            if (!ModdingGuide.Files.Any(f => ModdingGuide.Has(f.file)))
                Note(scroll, T("mbModDocumentationUnavailable", "This build does not contain the modding guide."));
            Act(box, T("mbBack", "Back"), ShowMenu, "mbv-step");
        }

        void ShowModdingGuideSearch(string query)
        {
            var box = DocumentationBox(T("mbModDocumentationSearch", "Search documentation"));
            Note(box, query ?? "");
            var scroll = DocumentationScroll(box);
            var hits = ModdingGuide.Search(query, null, 40);
            if (hits.Count == 0) Note(scroll, T("mbModDocumentationNoResults", "No matches. Try fewer or different words."));
            foreach (var (file, line, heading, text) in hits)
            {
                string selected = file;
                int from = line;
                Act(scroll, $"{file}:{line}  {heading}", () => ShowModdingGuidePage(selected, from), "mbv-menu-item");
                Note(scroll, text);
            }
            if (hits.Count == 40)
                Note(scroll, T("mbModDocumentationMoreMatches", "First 40 matches shown. Narrow your search for more specific results."));
            Act(box, T("mbBack", "Back"), ShowModdingDocumentation, "mbv-step");
        }

        void ShowModdingGuideFile(string file)
        {
            var box = DocumentationBox(file);
            var scroll = DocumentationScroll(box);
            Act(scroll, T("mbModDocumentationBeginning", "Read from beginning"), () => ShowModdingGuidePage(file, 1), "mbv-menu-item");
            foreach (var (line, level, title) in ModdingGuide.Headings(file))
            {
                int from = line;
                Act(scroll, new string(' ', (level - 1) * 2) + title, () => ShowModdingGuidePage(file, from), "mbv-menu-item");
            }
            Act(box, T("mbBack", "Back"), ShowModdingDocumentation, "mbv-step");
        }

        void ShowModdingGuidePage(string file, int line)
        {
            // Bounded pages keep the large original-data reference usable on phones.
            // Track the actual lines included so a long table never skips entries.
            string all = ModdingGuide.Text(file);
            if (all == null) { ShowModdingDocumentation(); return; }
            var lines = all.Split('\n');
            int start = Mathf.Clamp(line - 1, 0, lines.Length - 1), end = start, size = 0;
            while (end < lines.Length && end - start < 60 &&
                (end == start || size + lines[end].Length + 1 <= 16000))
                size += lines[end++].Length + 1;
            var box = DocumentationBox(file);
            Note(box, $"{start + 1}–{end} / {lines.Length}");
            var scroll = DocumentationScroll(box);
            Add(scroll, new TextField
            {
                value = string.Join("\n", lines, start, end - start),
                multiline = true,
                isReadOnly = true
            }, "mbv-field", "mbv-script");
            var row = Row(box);
            if (start > 0)
            {
                int previous = start, previousSize = 0;
                while (previous > 0 && start - previous < 60 &&
                    (previous == start || previousSize + lines[previous - 1].Length + 1 <= 16000))
                    previousSize += lines[--previous].Length + 1;
                // End the previous page at the current start rather than skipping text.
                Act(row, T("mbModDocumentationPrevious", "Previous"), () => ShowModdingGuidePage(file, previous + 1), "mbv-step");
            }
            if (end < lines.Length)
                Act(row, T("mbModDocumentationNext", "Next"), () => ShowModdingGuidePage(file, end + 1), "mbv-step");
            Act(row, T("mbModDocumentationContents", "Contents"), () => ShowModdingGuideFile(file), "mbv-step");
            Act(box, T("mbModDocumentation", "Modding documentation"), ShowModdingDocumentation, "mbv-step");
        }

        int economyTab, economyStockPage, economyRoutePage, economyFleetPage;
        int economyFaction = -1, economyBulkField, economyBulkValue;
        string economyCommodity;
        readonly List<string> economySystems = new List<string>();
        const int EconomyPageSize = 20;

        List<JObject> EconomyPage(VisualElement parent, List<JObject> all, int page, Action<int> set)
        {
            int pages = Math.Max(1, (all.Count + EconomyPageSize - 1) / EconomyPageSize);
            page = Math.Clamp(page, 0, pages - 1);
            var bar = Row(parent);
            var previous = Act(bar, "Previous", () => { set(page - 1); ShowAdvancedEconomyRules(); }, "mbv-step");
            previous.SetEnabled(page > 0);
            Add(bar, new Label($"Page {page + 1} / {pages} ({all.Count} matching)"), "mbv-inline-label");
            var next = Act(bar, "Next", () => { set(page + 1); ShowAdvancedEconomyRules(); }, "mbv-step");
            next.SetEnabled(page + 1 < pages);
            return all.Skip(page * EconomyPageSize).Take(EconomyPageSize).ToList();
        }

        int EconomySystem(string reference, bool station)
        {
            if (string.IsNullOrEmpty(reference)) return -1;
            if (!station)
                return ModWorld.TryResolveSystem(reference, out int system) ||
                    ModWorld.TryResolveSystem(Project.Id + ":" + reference, out system) ? system : -1;
            if (!ModWorld.TryResolveStation(reference, out int id) &&
                !ModWorld.TryResolveStation(Project.Id + ":" + reference, out id)) return -1;
            return Database.Shared.Stations.Find(st => st.index == id)?.system ?? -1;
        }

        internal string EconomyLoadError { get; private set; }

        void ShowAdvancedEconomyRules()
        {
            EconomyLoadError = null;
            if (Project == null) { EconomyLoadError = "No project is open."; return; }
            try { Project.RefreshProtectedConfigurations(); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            { EconomyLoadError = e.Message; Status(e.Message, true); return; }
            configurationPageRevision = Project.ConfigurationRevision;
            var box = rightGroups[(int)ModBuilder.Kind.AdvancedEconomy];
            box.Clear();
            Heading(box, T("mbAdvancedEconomy", "Advanced economy"));
            Segments(box, null, new[] { "General", "Production", "Freight", "Pricing", "Routes", "A-Life" }, economyTab,
                v => { economyTab = v; ShowAdvancedEconomyRules(); });
            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            var rules = Project.AdvancedEconomyRules;
            bool Bool(string key, bool fallback = false) => rules[key]?.Type == JTokenType.Boolean ? (bool)rules[key] : fallback;
            int Number(string key, int fallback) => int.TryParse(rules[key]?.ToString(), out int n) ? n : fallback;
            void Flag(string key, string label, bool fallback = false) => FlagButton(Row(scroll), label, Bool(key, fallback),
                v => rules[key] = v, ShowAdvancedEconomyRules);
            void Option(string key, string label, int fallback, int min, int max) => Int(scroll, label, Number(key, fallback), min, max, v => { rules[key] = v; MarkDirty(); });
            if (economyTab == 0)
            {
                Flag("enabled", "Enable advanced economy");
                Flag("persistentInventory", "Persistent commodity stock (multiplayer session)");
                Flag("saveInventory", "Save stock across persistent server restarts");
                Flag("simulateUnvisitedStations", "Simulate unvisited configured stations");
                Note(scroll, "Only explicitly configured commodities are managed. Unconfigured shops retain vanilla behavior.");
            }
            if (economyTab == 5)
            {
                Flag("persistentNpcLife", "Persistent NPC life (requires physical freight and saved inventory)");
                Option("lifePatrolsPerOrbit", "Patrols per orbit before population scaling", 2, 0, 8);
                Option("lifeReplacementSeconds", "NPC replacement delay (seconds)", 300, 60, 86400);
                Flag("lifeMining", "Persistent miners supply local ore production", true);
                Option("lifeMiningTravelSeconds", "Abstract mining haul/return time (seconds)", 60, 10, 600);
                Option("lifePirateCrewsPerBase", "Persistent pirate crews per base", 2, 0, 8);
                Option("lifeEscortReward", "Dynamic freight escort reward (credits; 0 disables)", 5000, 0, 1000000);
                Option("lifeEscortSeconds", "Consecutive escort duration (seconds)", 20, 5, 300);
                Option("lifeEscortRangeKm", "Escort range (km)", 3, 1, 15);
                Note(scroll, "Existing physical freight registrations are retained. Persistent patrols replace ordinary local traffic, miners haul actual managed ore, and finite pirate crews pursue real freight shipments. Military fleet reinforcement is unchanged.");
            }
            if (economyTab == 2)
            {
                Flag("regionalTrade", "Regional trade");
                Flag("physicalFreight", "Physical freight (requires regional trade and saved inventory)");
                Option("rhinoCapacity", "Rhino freight capacity (t)", 2500, 1, ModAdvancedEconomy.MaxStock);
                Option("cormorantCapacity", "Cormorant freight capacity (t)", 400, 1, ModAdvancedEconomy.MaxStock);
                Option("nativeFreighterCapacity", "Native racial freighter capacity (t)", Number("rhinoCapacity", 2500), 1, ModAdvancedEconomy.MaxStock);
                Option("nativeFreighterSpeedPercent", "Native racial freighter speed (%)", 100, 10, 500);
                Option("freightPerOrbit", "Maximum physical freighters per orbit", 4, 1, 16);
                Option("freightSalvagePercent", "Freight cargo recoverable after destruction (%)", 25, 0, 100);
                Option("freightDispatchSeconds", "Freight dispatch check (seconds)", 60, 1, ModAdvancedEconomy.MaxFreightSeconds);
                Heading(scroll, "Freight dispatch rules");
                Flag("freightMixedShipments", "Consolidate mixed commodity shipments", true);
                Option("freightMinimumShipment", "Minimum shipment (t)", ModAdvancedEconomy.DefaultFreightMinimumShipment, 1, ModAdvancedEconomy.MaxStock);
                Option("freightMinimumUtilizationPercent", "Minimum hull utilization (%)", ModAdvancedEconomy.DefaultFreightMinimumUtilization, 0, 100);
                Flag("freightEmergencyDispatch", "Allow smaller emergency shipments", true);
                if (Bool("freightEmergencyDispatch", true))
                    Option("freightCriticalStockPercent", "Critical destination stock (% of target)", ModAdvancedEconomy.DefaultFreightCriticalStock, 0, 100);
                Note(scroll, "Applies to native racial and custom freight hulls. Mixing combines up to 16 commodities with the same supplier and destination; thresholds apply to total cargo. Each commodity retains its route cap. Minimums are capped by feasible route, target and hull capacity. Emergency checks include inbound cargo. Disabling mixing affects only new shipments.");
                Option("freightTravelMinSeconds", "Abstract jump minimum (seconds)", 30, 1, ModAdvancedEconomy.MaxFreightSeconds);
                Option("freightTravelMaxSeconds", "Abstract jump maximum (seconds)", 90, 1, ModAdvancedEconomy.MaxFreightSeconds);
                Option("freightUnloadMinSeconds", "Unloading minimum (seconds)", 15, 1, ModAdvancedEconomy.MaxFreightSeconds);
                Option("freightUnloadMaxSeconds", "Unloading maximum (seconds)", 30, 1, ModAdvancedEconomy.MaxFreightSeconds);
                Option("freightWreckLifetimeSeconds", "Freight wreck lifetime (seconds)", 300, 1, ModAdvancedEconomy.MaxFreightSeconds);
                Option("rhinoFreightSpeedPercent", "Rhino speed (% of normal freighter speed)", 75, 10, 500);
                Option("cormorantFreightSpeedPercent", "Cormorant speed (% of normal freighter speed)", 125, 10, 500);
                RefField(scroll, "Default Terran bulk freighter hull", RefKind.Ship, rules["rhinoShip"]?.ToString(), value =>
                {
                    rules["rhinoShip"] = value; MarkDirty(); ShowAdvancedEconomyRules();
                }, "Rhino (default)");
                RefField(scroll, "Default Terran light freighter hull", RefKind.Ship, rules["cormorantShip"]?.ToString(), value =>
                {
                    rules["cormorantShip"] = value; MarkDirty(); ShowAdvancedEconomyRules();
                }, "Cormorant (default)");
                Heading(scroll, "Economy traffic fleets by race");
                Note(scroll, "A race with custom entries uses only those entries. Other races use their native freight model; Terrans additionally use the default light and bulk hulls. Use native for the racial cargo ship, or select any ship from the content picker.");
                var fleets = rules["freightFleets"] as JArray ?? new JArray();
                foreach (var entry in EconomyPage(scroll, fleets.OfType<JObject>().ToList(), economyFleetPage, v => economyFleetPage = v))
                {
                    string race = entry["race"]?.ToString() ?? "terran";
                    string ship = entry["ship"]?.ToString() ?? "native";
                    Heading(scroll, race + " / " + (ship == "native" ? "Native racial freighter" : RefLabel(RefKind.Ship, ship, "Unknown hull")));
                    Text(scroll, "Race (game race name, number or mod_id:race_id)", race, 256,
                        v => { entry["race"] = v.Trim(); MarkDirty(); });
                    RefField(scroll, "Economy hull", RefKind.Ship, ship == "native" ? null : ship, v =>
                    {
                        entry["ship"] = string.IsNullOrEmpty(v) ? "native" : v;
                        MarkDirty(); ShowAdvancedEconomyRules();
                    }, "Native racial freighter");
                    Act(scroll, "Use native racial freighter", () =>
                    {
                        entry["ship"] = "native"; MarkDirty(); ShowAdvancedEconomyRules();
                    }, "mbv-step");
                    int FleetNumber(string key, int fallback) => int.TryParse(entry[key]?.ToString(), out int n) ? n : fallback;
                    Int(scroll, "Cargo capacity (t)", FleetNumber("capacity", Number("nativeFreighterCapacity", Number("rhinoCapacity", 2500))), 1, ModAdvancedEconomy.MaxStock,
                        v => { entry["capacity"] = v; MarkDirty(); });
                    Int(scroll, "Relative selection weight", FleetNumber("weight", 1), 1, 1000,
                        v => { entry["weight"] = v; MarkDirty(); });
                    Int(scroll, "Flight speed (%)", FleetNumber("speedPercent", 100), 10, 500,
                        v => { entry["speedPercent"] = v; MarkDirty(); });
                    Act(scroll, "Remove fleet entry", () =>
                    {
                        entry.Remove(); MarkDirty(); ShowAdvancedEconomyRules();
                    }, "mbv-step");
                }
                Act(scroll, "+ Economy fleet hull", () =>
                {
                    if (rules["freightFleets"] == null) rules["freightFleets"] = fleets;
                    fleets.Add(new JObject { ["race"] = "terran", ["ship"] = "native", ["capacity"] = Number("nativeFreighterCapacity", Number("rhinoCapacity", 2500)),
                        ["weight"] = 1, ["speedPercent"] = 100 });
                    MarkDirty(); ShowAdvancedEconomyRules();
                }, "mbv-add");
            }
            if (economyTab == 4)
            {
                Flag("automaticRoutes", "Automatically discover suppliers and multi-system routes");
                Flag("playerGateRouting", "Use unrestricted player-built jumpgates");
                Flag("restrictedGateRouting", "Use restricted gates only with explicit owner NPC permission");
                Flag("tradeDisruption", "War-related shipment losses");
                Option("automaticRouteCapacity", "Automatic route cargo capacity", 100, 1, ModAdvancedEconomy.MaxStock);
                Option("automaticRouteWarLossPercent", "Automatic route max wartime loss (%)", 0, 0, 100);
                Option("ticksPerHop", "Minimum ticks per gate hop (legacy abstract trade)", 1, 1, 12);
                Option("maxAutomaticHops", "Maximum automatic route hops", 8, 1, 8);
            }
            if (economyTab == 3)
            {
                Flag("dynamicPricing", "Dynamic server prices (requires saved inventory and profiles)");
                Flag("transportCosts", "Import transport costs in dynamic prices");
                Flag("playerMarketTrade", "Allow opt-in NPC purchases from player marketplaces");
                Flag("npcConstructionSupply", "Allow NPC surplus to fill funded construction buy orders");
                Option("npcConstructionUnitsPerTick", "NPC construction supply units per tick", 100, 1, ModAdvancedEconomy.MaxStock);
                Option("playerMarketBudgetPerTick", "NPC player-market credits per tick", 0, 0, 1000000000);
                Option("playerMarketUnitsPerTick", "NPC player-market units per tick", 100, 1, ModAdvancedEconomy.MaxStock);
                Option("scarcityMarkupPercent", "Maximum scarcity markup (%)", 100, 0, 500);
                Option("surplusDiscountPercent", "Maximum surplus discount (%)", 30, 0, 90);
                Option("warMarkupPercent", "Maximum war price markup (%)", 50, 0, 500);
                Option("transportCostPerHopPercent", "Import cost per hop (%)", 5, 0, 100);
                Option("sellSpreadPercent", "Buy/sell spread (%)", 10, 1, 99);
            }
            if (economyTab == 1)
            {
                Flag("stationProduction", "Station production");
                Flag("stationConsumption", "Station consumption");
                Flag("warPressure", "Frontline commodity demand");
                Option("frontlinePressurePercent", "Frontline pressure (%)", 50, 0, 100);
                Option("battlePressurePercent", "Active battle pressure (%)", 100, 0, 100);
                Int(scroll, "Station production / consumption tick (seconds)", Number("tickIntervalSeconds", 900), 60, 86400,
                    v => { rules["tickIntervalSeconds"] = v; MarkDirty(); });
                Note(scroll, "All features are off by default. Only explicitly configured commodity rows are managed. Other shops and player markets retain their existing rules.");
                var rows = rules["stockRules"] as JArray ?? new JArray();
                Heading(scroll, "Commodity stock rules");
                var factions = Database.Shared.Systems.Select(system => (int)system.raceId).Where(id => id >= 0).Distinct().OrderBy(id => id).ToList();
                factions.Insert(0, -1);
                var factionLabels = factions.Select(id => id == -1 ? "All factions" : ModRaces.Name(id) + " (" + id + ")").ToList();
                var factionPicker = Add(scroll, new DropdownField("System faction", factionLabels, Math.Max(0, factions.IndexOf(economyFaction))), "mbv-field");
                factionPicker.RegisterValueChangedCallback(e =>
                {
                    economyFaction = factions[factionLabels.IndexOf(e.newValue)];
                    economyStockPage = 0; ShowAdvancedEconomyRules();
                });
                Note(scroll, economySystems.Count == 0 ? "All systems (select one or more to narrow the filter)." : "Selected systems:");
                foreach (string reference in economySystems.ToList())
                {
                    var line = Row(scroll);
                    Add(line, new Label(RefLabel(RefKind.System, reference, reference)), "mbv-inline-label");
                    Act(line, "×", () => { economySystems.Remove(reference); economyStockPage = 0; ShowAdvancedEconomyRules(); }, "mbv-step");
                }
                Act(scroll, "+ Select system", () => PickRef(RefKind.System, "Add system to filter", picked =>
                {
                    if (picked != null && !economySystems.Contains(picked.value)) economySystems.Add(picked.value);
                    economyStockPage = 0; ShowAdvancedEconomyRules();
                }, registerDependency: false), "mbv-add");
                RefField(scroll, "Commodity filter", RefKind.Item, economyCommodity, value =>
                {
                    economyCommodity = value; economyStockPage = 0; ShowAdvancedEconomyRules();
                }, "All commodities", filter: entry => entry.type == 4, registerDependency: false);
                var systemIds = new HashSet<int>(economySystems.Select(reference => EconomySystem(reference, false)).Where(id => id >= 0));
                bool ResolveCommodity(string reference, out int id) => ModContent.TryResolveItem(reference, out id) ||
                    ModContent.TryResolveItem(Project.Id + ":" + reference, out id);
                bool Matches(JObject row)
                {
                    if (economySystems.Count == 0 && economyFaction == -1 && string.IsNullOrEmpty(economyCommodity)) return true;
                    int system = EconomySystem((row["system"] ?? row["station"])?.ToString(), row["system"] == null);
                    if (economySystems.Count > 0 && !systemIds.Contains(system)) return false;
                    if (economyFaction != -1 && Database.Shared.Systems.Find(x => x.index == system)?.raceId != economyFaction) return false;
                    if (string.IsNullOrEmpty(economyCommodity)) return true;
                    string item = row["item"]?.ToString();
                    return string.Equals(item, economyCommodity, StringComparison.OrdinalIgnoreCase) ||
                        (item != null && ResolveCommodity(item, out int a) && ResolveCommodity(economyCommodity, out int b) && a == b);
                }
                var matching = rows.OfType<JObject>().Where(Matches).ToList();
                var bulkKeys = new[] { "targetStock", "maximumStock", "initialStock", "productionPerTick", "consumptionPerTick", "warDemandPerTick" };
                var bulkLabels = new List<string> { "Target stock", "Maximum stock", "Initial stock", "Production per tick", "Consumption per tick", "Extra war demand" };
                var bulkPicker = Add(scroll, new DropdownField("Bulk field", bulkLabels, economyBulkField), "mbv-field");
                bulkPicker.RegisterValueChangedCallback(e => economyBulkField = bulkLabels.IndexOf(e.newValue));
                Int(scroll, "Bulk value", economyBulkValue, 0, ModAdvancedEconomy.MaxStock, value => economyBulkValue = value);
                var bulk = Act(scroll, $"Apply bulk value to {matching.Count} matching rules (all pages)", () =>
                {
                    if (economySystems.Count == 0 && economyFaction == -1 && string.IsNullOrEmpty(economyCommodity))
                    { Status("Select a system, faction or commodity filter before bulk editing.", true); return; }
                    string key = bulkKeys[economyBulkField];
                    int value = economyBulkValue;
                    var draft = (JObject)rules.DeepClone();
                    var draftRows = (JArray)draft["stockRules"];
                    foreach (var row in matching) ((JObject)draftRows[rows.IndexOf(row)])[key] = value;
                    try
                    {
                        foreach (var row in draftRows.OfType<JObject>())
                        {
                            int target = ModJson.Int(row, "targetStock", 100, ModAdvancedEconomy.File);
                            int maximum = ModJson.Int(row, "maximumStock", target, ModAdvancedEconomy.File);
                            int initial = ModJson.Int(row, "initialStock", target, ModAdvancedEconomy.File);
                            if (target < 1 || maximum < target || maximum > ModAdvancedEconomy.MaxStock || initial < 0 || initial > maximum)
                                throw new ModJsonException("Bulk edit would create invalid stock limits. Adjust maximum, target or initial stock first.");
                        }
                        ModAdvancedEconomy.ValidateConfiguration(Database.Shared, ModManager.BuilderProject, draft);
                    }
                    catch (Exception e) { Status("Bulk edit rejected: " + e.Message, true); return; }
                    foreach (var row in matching) row[key] = value;
                    MarkDirty(); ShowAdvancedEconomyRules();
                    Status($"Updated {matching.Count} stock rules.", false);
                }, "mbv-step");
                bulk.SetEnabled(matching.Count > 0);
                foreach (var row in EconomyPage(scroll, matching, economyStockPage, v => economyStockPage = v))
                {
                    int Value(string key, int fallback) => int.TryParse(row[key]?.ToString(), out int n) ? n : fallback;
                    void Field(string key, string label, int fallback, int min)
                    {
                        IntegerField field = null;
                        field = Int(scroll, label, Value(key, fallback), min, ModAdvancedEconomy.MaxStock, v =>
                        {
                            int target = key == "targetStock" ? v : Value("targetStock", 100);
                            int maximum = key == "maximumStock" ? v : Value("maximumStock", target);
                            int initial = key == "initialStock" ? v : Value("initialStock", target);
                            if (key == "targetStock" || key == "maximumStock" || key == "initialStock")
                            {
                                if (target < 1 || maximum < target || maximum > ModAdvancedEconomy.MaxStock || initial < 0 || initial > maximum)
                                {
                                    field.SetValueWithoutNotify(Value(key, fallback));
                                    Status("Maximum stock must cover target and initial stock.", true);
                                    return;
                                }
                            }
                            row[key] = v;
                            MarkDirty();
                        });
                    }
                    bool systemRule = row["system"] != null;
                    string location = (systemRule ? row["system"] : row["station"])?.ToString();
                    string commodity = row["item"]?.ToString();
                    Heading(scroll, $"{RefLabel(systemRule ? RefKind.System : RefKind.Station, location, "Unknown location")} / {RefLabel(RefKind.Item, commodity, "Unknown commodity")}");
                    Field("targetStock", "Target stock", 100, 1);
                    Field("maximumStock", "Maximum stock", 100, 1);
                    Field("initialStock", "Initial stock", 100, 0);
                    Field("productionPerTick", "Production per tick", 0, 0);
                    Field("consumptionPerTick", "Consumption per tick", 0, 0);
                    Field("warDemandPerTick", "Extra demand at maximum war pressure", 0, 0);
                    Act(scroll, "Remove rule", () => { row.Remove(); MarkDirty(); ShowAdvancedEconomyRules(); }, "mbv-step");
                }
                void AddStockRule(RefKind kind, string key)
                {
                    PickRef(kind, kind == RefKind.System ? "Select system" : "Select station", location =>
                    {
                        if (location == null) { ShowAdvancedEconomyRules(); return; }
                        PickRef(RefKind.Item, "Select commodity", item =>
                        {
                            if (item != null && !rows.OfType<JObject>().Any(r =>
                                r[key]?.ToString() == location.value && r["item"]?.ToString() == item.value))
                            {
                                rows.Add(new JObject { [key] = ProjectEntry.RefToken(location.value),
                                    ["item"] = ProjectEntry.RefToken(item.value), ["initialStock"] = 100,
                                    ["targetStock"] = 100, ["maximumStock"] = 200,
                                    ["productionPerTick"] = 0, ["consumptionPerTick"] = 0, ["warDemandPerTick"] = 0 });
                                if (rules["stockRules"] != rows) rules["stockRules"] = rows;
                                MarkDirty();
                            }
                            ShowAdvancedEconomyRules();
                        }, e => e.type == 4);
                    });
                }
                Act(scroll, "+ Station commodity rule", () => AddStockRule(RefKind.Station, "station"), "mbv-add");
                Act(scroll, "+ System commodity profile", () => AddStockRule(RefKind.System, "system"), "mbv-add");
                Note(scroll, "System rules apply to NPC stations in the selected system. Explicit station rules override the same commodity's system rule within this mod.");
            }
            if (economyTab == 4)
            {
                Heading(scroll, "Trade routes");
                var routes = rules["tradeRoutes"] as JArray ?? new JArray();
                foreach (var route in EconomyPage(scroll, routes.OfType<JObject>().ToList(), economyRoutePage, v => economyRoutePage = v))
                {
                    string from = RefLabel(RefKind.Station, route["source"]?.ToString(), "Unknown source");
                    string to = RefLabel(RefKind.Station, route["destination"]?.ToString(), "Unknown destination");
                    string item = RefLabel(RefKind.Item, route["item"]?.ToString(), "Unknown commodity");
                    Heading(scroll, $"{from} → {to}: {item}");
                    void RouteField(string key, string label, int fallback, int min, int max) =>
                        Int(scroll, label, int.TryParse(route[key]?.ToString(), out int n) ? n : fallback, min, max,
                            v => { route[key] = v; MarkDirty(); });
                    RouteField("capacity", "Cargo capacity", 100, 1, ModAdvancedEconomy.MaxStock);
                    RouteField("travelTicks", "Travel time (legacy economy ticks)", 1, 1, 96);
                    RouteField("warLossPercent", "Maximum war loss (%)", 0, 0, 100);
                    Act(scroll, "Remove route", () => { route.Remove(); MarkDirty(); ShowAdvancedEconomyRules(); }, "mbv-step");
                }
                Act(scroll, "+ Trade route", () => PickRef(RefKind.Station, "Select source station", source =>
                {
                    if (source == null) { ShowAdvancedEconomyRules(); return; }
                    PickRef(RefKind.Station, "Select destination station", destination =>
                    {
                        if (destination == null) { ShowAdvancedEconomyRules(); return; }
                        PickRef(RefKind.Item, "Select commodity", commodity =>
                        {
                            if (commodity != null && !routes.OfType<JObject>().Any(r =>
                                r["source"]?.ToString() == source.value && r["destination"]?.ToString() == destination.value &&
                                r["item"]?.ToString() == commodity.value))
                            {
                                routes.Add(new JObject { ["source"] = ProjectEntry.RefToken(source.value),
                                    ["destination"] = ProjectEntry.RefToken(destination.value), ["item"] = ProjectEntry.RefToken(commodity.value),
                                    ["capacity"] = 100, ["travelTicks"] = 1, ["warLossPercent"] = 0 });
                                if (rules["tradeRoutes"] != routes) rules["tradeRoutes"] = routes;
                                MarkDirty();
                            }
                            ShowAdvancedEconomyRules();
                        }, e => e.type == 4);
                    }, e => e.value != source.value);
                }), "mbv-add");
                Note(scroll, "Routes require managed stock for the commodity at both stations and an operational path through the jumpgate network. Invalid routes are reported on reload. Dynamic pricing requires durable inventory saving on a profile server.");
            }
            Act(box, T("mbSave", "Save"), () => RequestReload(false));
        }

        void ShowNpcFactionWarRules()
        {
            if (Project == null) return;
            try { Project.RefreshProtectedConfigurations(); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            { Status(e.Message, true); return; }
            configurationPageRevision = Project.ConfigurationRevision;
            var box = rightGroups[(int)ModBuilder.Kind.NpcFactionWarfare];
            box.Clear();
            Heading(box, T("mbNpcFactionWar", "NPC faction warfare"));
            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            var rules = Project.NpcFactionWarRules;
            bool Bool(string key, bool fallback) => rules[key]?.Type == JTokenType.Boolean ? (bool)rules[key] : fallback;
            int Number(string key, int fallback) => int.TryParse(rules[key]?.ToString(), out int n) ? n : fallback;
            FlagButton(Row(scroll), T("mbNpcWarEnabled", "Enable NPC faction warfare"), Bool("enabled", false),
                v => rules["enabled"] = v, ShowNpcFactionWarRules);
            FlagButton(Row(scroll), T("mbDynamicFrontlines", "Dynamic frontlines"), Bool("dynamicFrontlines", true),
                v => rules["dynamicFrontlines"] = v, ShowNpcFactionWarRules);
            Note(scroll, "When off, only explicitly selected frontlines can host battles. Exclusions and core protection win.");
            FlagButton(Row(scroll), T("mbGateOnlyFrontlines", "Gate-only frontlines"), Bool("gateOnlyFrontlines", false),
                v => rules["gateOnlyFrontlines"] = v, ShowNpcFactionWarRules);
            Note(scroll, "When enabled, nearby systems without gate links cannot create a frontier. Captured footholds still count.");
            Int(scroll, "Ships per side", Number("shipsPerSide", 12), 4, NpcFactionWar.MaxShipsPerSide, v => { rules["shipsPerSide"] = v; MarkDirty(); });
            Int(scroll, "Interval (seconds)", Number("intervalSeconds", 1200), 60, 86400, v => { rules["intervalSeconds"] = v; MarkDirty(); });
            Int(scroll, "Battle time (seconds)", Number("battleSeconds", 480), 60, 3600, v => { rules["battleSeconds"] = v; MarkDirty(); });
            Heading(scroll, "Faction wars and battleships");
            var pairs = rules["warPairs"] as JArray ?? new JArray();
            FlagButton(Row(scroll), "Include original faction wars", Bool("includeDefaultWars", true), v => { rules["includeDefaultWars"] = v; rules["warPairs"] = pairs; }, ShowNpcFactionWarRules);
            foreach (var pair in pairs.OfType<JArray>().Where(p => p.Count == 2).ToList())
            {
                Text(scroll, "Faction A (name or mod_id:race_id)", pair[0].ToString(), 256, v => { pair[0] = v.Trim(); MarkDirty(); });
                Text(scroll, "Faction B (name or mod_id:race_id)", pair[1].ToString(), 256, v => { pair[1] = v.Trim(); MarkDirty(); });
                Act(scroll, "Remove war pair", () => { pair.Remove(); MarkDirty(); ShowNpcFactionWarRules(); }, "mbv-step");
            }
            Act(scroll, "+ War pair", () => { if (rules["warPairs"] == null) rules["warPairs"] = pairs; pairs.Add(new JArray("terran", "vossk")); MarkDirty(); ShowNpcFactionWarRules(); }, "mbv-add");
            var capitals = rules["battleships"] as JObject ?? new JObject();
            foreach (var faction in new[] { ("0", "Terran"), ("1", "Vossk"), ("2", "Nivelian"), ("3", "Midorian"), ("4", "Octopod"), ("5", "Cyborg"), ("6", "Bobolian"), ("7", "Grey"), ("8", "Pirates"), ("9", "Void"), ("10", "Specters") }.Concat(ModRaces.All.Select(d => (d.key, ModRaces.Name(d.race)))))
            {
                string key = faction.Item1;
                var fleet = capitals[key] as JObject ?? new JObject();
                var hulls = fleet["hulls"] as JArray ?? new JArray();
                Heading(scroll, faction.Item2 + " battleships");
                void AttachFleet() { fleet["hulls"] = hulls; capitals[key] = fleet; rules["battleships"] = capitals; MarkDirty(); }
                Int(scroll, "Spawn chance (%)", (int?)fleet["chancePercent"] ?? 0, 0, 100, v => { fleet["chancePercent"] = v; AttachFleet(); });
                foreach (var hull in hulls.ToList())
                {
                    string ship = hull is JObject obj ? obj["ship"]?.ToString() : hull.ToString();
                    var row = Row(scroll);
                    Add(row, new Label(ship == "native_terran" || ship == "native_vossk" ? ship : RefLabel(RefKind.Ship, ship, "Unknown hull")), "mbv-inline-label");
                    if (hull is JObject weighted) Int(row, "Weight", (int?)weighted["weight"] ?? 1, 1, 1000, v => { weighted["weight"] = v; MarkDirty(); });
                    Act(row, "×", () => { hull.Remove(); AttachFleet(); ShowNpcFactionWarRules(); }, "mbv-step");
                }
                void AddHull(string ship) { if (hulls.Count >= 64) return; hulls.Add(new JObject { ["ship"] = ship, ["weight"] = 1 }); if (fleet["chancePercent"] == null) fleet["chancePercent"] = 80; AttachFleet(); ShowNpcFactionWarRules(); }
                Act(scroll, "+ Select hull", () => PickRef(RefKind.Ship, "Choose battleship hull", e => { if (e != null) AddHull(e.value); else ShowNpcFactionWarRules(); }), "mbv-add");
                Act(scroll, "+ Native Terran battleship", () => AddHull("native_terran"), "mbv-add");
                Act(scroll, "+ Native Vossk battleship", () => AddHull("native_vossk"), "mbv-add");
            }
            Heading(scroll, "Victory rewards");
            Int(scroll, "Double-sided damage threshold (%)", Number("doubleSidedDamageThresholdPercent", ModNpcFactionWar.DefaultDoubleSidedDamageThresholdPercent),
                0, ModNpcFactionWar.MaxDoubleSidedDamageThresholdPercent,
                v => { rules["doubleSidedDamageThresholdPercent"] = v; MarkDirty(); });
            Note(scroll, "Disqualify a pilot who deals at least this much hull damage to each fleet. 100% is one ship's full hull; 0 disables this exclusion.");
            Note(scroll, "Choose legacy (shared credits, full loot), split (both shared), or flat (both per player). Personal bonuses apply after distribution. Rewards are collected by docking at the captured station.");
            var rewards = rules["rewards"] as JObject ?? new JObject();
            RewardSection("default", "Default victory rewards");
            RewardSection("0", "Terran victory");
            RewardSection("1", "Vossk victory");
            RewardSection("2", "Nivelian victory");
            RewardSection("3", "Midorian victory");
            for (int race = 4; race <= 10; race++) RewardSection(race.ToString(), GoF2Remake.Flight.Standing.RaceName(race) + " victory");
            foreach (var race in ModRaces.All) RewardSection(race.key, ModRaces.Name(race.race) + " victory");

            void RewardSection(string key, string title)
            {
                Heading(scroll, title);
                bool isDefault = key == "default";
                var section = rewards[key] as JObject ?? new JObject();
                var fallback = rewards["default"] as JObject;
                int inherited = int.TryParse(fallback?["credits"]?.ToString(), out int pool) ? pool : 100000;
                int credits = int.TryParse(section["credits"]?.ToString(), out int n) ? n : inherited;
                void Attach()
                {
                    if (rewards[key] != section) rewards[key] = section;
                    if (rules["rewards"] != rewards) rules["rewards"] = rewards;
                    MarkDirty();
                }
                string Mode() => section["distribution"]?.ToString() ?? fallback?["distribution"]?.ToString() ?? "legacy";
                Act(scroll, "Distribution: " + Mode(), () =>
                {
                    section["distribution"] = Mode() == "legacy" ? "split" : Mode() == "split" ? "flat" : "legacy";
                    Attach(); ShowNpcFactionWarRules();
                }, "mbv-add");
                foreach (var option in new[] { ("reputationBonusPercent", "Bonus at 100 reputation (%)", 0), ("participationBonusPercent", "Bonus per prior victory (%)", 0), ("participationBonusCapPercent", "Prior victory bonus cap (%)", 100) })
                {
                    int value = int.TryParse(section[option.Item1]?.ToString() ?? fallback?[option.Item1]?.ToString(), out int configured) ? configured : option.Item3;
                    Int(scroll, option.Item2, value, 0, 1000, v => { section[option.Item1] = v; Attach(); });
                }
                bool scaleLoot = (bool?)(section["scaleLoot"] ?? fallback?["scaleLoot"]) ?? false;
                FlagButton(Row(scroll), "Apply bonuses to equipment", scaleLoot, v => { section["scaleLoot"] = v; Attach(); }, ShowNpcFactionWarRules);
                if (!isDefault) Act(scroll, "Inherit default distribution and bonuses", () =>
                {
                    foreach (string field in new[] { "distribution", "reputationBonusPercent", "participationBonusPercent", "participationBonusCapPercent", "scaleLoot" }) section.Remove(field);
                    Attach(); ShowNpcFactionWarRules();
                }, "mbv-add");
                Int(scroll, "Base credit reward", credits, 0, int.MaxValue, value =>
                {
                    section["credits"] = value;
                    Attach();
                });
                if (!isDefault)
                    Act(scroll, "Inherit default credits", () =>
                    {
                        section.Remove("credits"); Attach(); ShowNpcFactionWarRules();
                    }, "mbv-add");

                var loot = section["loot"] as JArray;
                if (loot == null && !isDefault)
                {
                    Note(scroll, "Loot inherits the default list.");
                    Act(scroll, "Override loot", () =>
                    {
                        section["loot"] = fallback?["loot"]?.DeepClone() as JArray ?? new JArray();
                        Attach(); ShowNpcFactionWarRules();
                    }, "mbv-add");
                    return;
                }
                loot ??= new JArray();
                foreach (var entry in loot.OfType<JObject>().ToList())
                {
                    var row = Row(scroll);
                    string reference = entry["item"]?.ToString();
                    Add(row, new Label(RefLabel(RefKind.Item, reference, "Unknown item")), "mbv-inline-label");
                    int amount = int.TryParse(entry["amount"]?.ToString(), out int count) ? count : 1;
                    Int(row, "Base quantity", amount, 1, 10000, value => { entry["amount"] = value; Attach(); });
                    Act(row, "×", () => { entry.Remove(); Attach(); ShowNpcFactionWarRules(); }, "mbv-step");
                    foreach (var field in new[] {
                        ("chancePercent", "Base drop chance (%)", 100, 0, 100),
                        ("minReputation", "Minimum faction reputation", -100, -100, 100),
                        ("minPriorVictories", "Minimum prior victories", 0, 0, int.MaxValue),
                        ("reputationChanceBonusPercent", "Chance bonus at 100 reputation (points)", 0, 0, 100),
                        ("victoryChanceBonusPercent", "Chance bonus per prior victory (points)", 0, 0, 100),
                        ("victoryChanceCapPercent", "Prior victory chance bonus cap (points)", 100, 0, 100) })
                    {
                        int value = int.TryParse(entry[field.Item1]?.ToString(), out int configured) ? configured : field.Item3;
                        Int(scroll, field.Item2, value, field.Item4, field.Item5, v => { entry[field.Item1] = v; Attach(); });
                    }
                    string quantityMode = entry["scaleQuantity"]?.Type == JTokenType.Boolean ? ((bool)entry["scaleQuantity"] ? "On" : "Off") : "Inherit";
                    Act(scroll, "Quantity bonus: " + quantityMode, () =>
                    {
                        if (quantityMode == "Inherit") entry["scaleQuantity"] = true;
                        else if (quantityMode == "On") entry["scaleQuantity"] = false;
                        else entry.Remove("scaleQuantity");
                        Attach(); ShowNpcFactionWarRules();
                    }, "mbv-add");
                }
                if (loot.Count < 32)
                    Act(scroll, "+ Equipment", () => PickRef(RefKind.Item, "Select victory loot", entry =>
                    {
                        if (entry != null)
                        {
                            loot.Add(new JObject { ["item"] = ProjectEntry.RefToken(entry.value), ["amount"] = 1 });
                            if (section["loot"] != loot) section["loot"] = loot;
                            Attach();
                        }
                        ShowNpcFactionWarRules();
                    }), "mbv-add");
                if (!isDefault)
                    Act(scroll, "Inherit default loot", () =>
                    {
                        section.Remove("loot"); Attach(); ShowNpcFactionWarRules();
                    }, "mbv-add");
            }

            Heading(scroll, "Pirate activity");
            Int(scroll, "Bounty movement minimum (seconds)", Number("pirateMoveMin", 600), 60, 3600, v => { rules["pirateMoveMin"] = v; MarkDirty(); });
            Int(scroll, "Bounty movement maximum (seconds)", Number("pirateMoveMax", 1200), 60, 7200, v => { rules["pirateMoveMax"] = v; MarkDirty(); });
            Int(scroll, "Escape charge (seconds)", Number("pirateEscapeSeconds", 12), 3, 120, v => { rules["pirateEscapeSeconds"] = v; MarkDirty(); });
            Int(scroll, "Outpost defenders (0 = tier default)", Number("pirateGuardCount", 0), 0, 24, v => { rules["pirateGuardCount"] = v; MarkDirty(); });
            Int(scroll, "Optional pirate capital ship ID (-1 = none)", Number("pirateCapitalShip", -1), -1, 1000000, v => { rules["pirateCapitalShip"] = v; MarkDirty(); });
            SystemList("frontlineSystems", "Explicit frontline systems");
            SystemList("excludedSystems", "Excluded systems");
            SystemList("coreSystems", "Protected core systems");
            SystemList("unprotectedDefaultCores", "Default cores with protection removed");
            Note(scroll, "Explicit frontlines can override built-in hub protection, but not an explicit core, exclusion or maximum security.");
            Act(box, T("mbSave", "Save"), () => RequestReload(false));

            void SystemList(string key, string title)
            {
                Heading(scroll, title);
                var values = rules[key] as JArray ?? new JArray();
                foreach (var token in values.ToList())
                {
                    var row = Row(scroll);
                    string reference = token.ToString();
                    Add(row, new Label(RefLabel(RefKind.System, reference, reference)), "mbv-inline-label");
                    Act(row, "×", () => { token.Remove(); MarkDirty(); ShowNpcFactionWarRules(); }, "mbv-step");
                }
                Act(scroll, "+ System", () => PickRef(RefKind.System, title, entry =>
                {
                    if (entry != null)
                    {
                        if (!values.Any(t => t.ToString() == entry.value)) values.Add(ProjectEntry.RefToken(entry.value));
                        if (rules[key] != values) rules[key] = values;
                        MarkDirty();
                    }
                    ShowNpcFactionWarRules();
                }), "mbv-add");
            }
        }

        JObject displayedInfrastructure;

        protected void RefreshPlayerInfrastructure()
        {
            if (Project != null && !JToken.DeepEquals(displayedInfrastructure, Project.PlayerInfrastructure))
                ShowPlayerInfrastructure();
        }

        protected void ShowPlayerInfrastructure()
        {
            if (Project == null) return;
            displayedInfrastructure = (JObject)Project.PlayerInfrastructure.DeepClone();
            var original = (JObject)displayedInfrastructure.DeepClone();
            var draft = (JObject)displayedInfrastructure.DeepClone();
            var box = rightGroups[(int)ModBuilder.Kind.PlayerInfrastructure];
            box.Clear();
            Heading(box, T("mbPlayerInfrastructure", "Player-built stations & gates"));
            ModPlayerInfrastructure settings;
            try { settings = ModPlayerInfrastructure.Parse(draft); }
            catch (ModJsonException error)
            {
                Note(box, error.Message);
                Act(box, "Repair rules JSON", () => EditJson(draft, () =>
                {
                    try { ModPlayerInfrastructure.Parse(draft); }
                    catch (ModJsonException invalid) { Status(invalid.Message, true); return; }
                    SaveInfrastructure(draft, original);
                }, "Repair the player infrastructure rules"));
                return;
            }

            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            if (!draft.HasValues) Note(scroll, "This project inherits its player infrastructure rules until you apply a configuration.");
            Heading(scroll, "Construction and models");
            var enabled = Add(scroll, new Toggle("Allow new player station projects") { value = settings.Enabled }, "mbv-field");
            var gates = Add(scroll, new Toggle("Allow new sponsored jumpgate projects") { value = settings.JumpgatesEnabled }, "mbv-field");
            var stockStations = Add(scroll, new Toggle("Offer original station models") { value = settings.IncludeStockStations }, "mbv-field");
            var stockGates = Add(scroll, new Toggle("Offer original jumpgate models") { value = settings.IncludeStockJumpgates }, "mbv-field");
            Heading(scroll, "Construction duration");
            var stationBuildSeconds = Add(scroll, new IntegerField("Stations (seconds)") { value = settings.StationBuildSeconds }, "mbv-field");
            var jumpgateBuildSeconds = Add(scroll, new IntegerField("Jumpgates (seconds)") { value = settings.JumpgateBuildSeconds }, "mbv-field");
            var moduleBuildFields = new Dictionary<string, IntegerField>();
            foreach (string kind in ModPlayerInfrastructure.TimedModules)
                moduleBuildFields.Add(kind, Add(scroll, new IntegerField(kind + " (seconds)") { value = settings.ModuleBuildSeconds(kind) }, "mbv-field"));
            Note(scroll, "Timers start once the project is fully funded. A duration of 0 completes it immediately.");
            var refineryRecipes = Add(scroll, new TextField("Refinery recipe overrides (JSON)") { multiline = true,
                value = draft["refineryRecipes"]?.ToString() ?? "" }, "mbv-field");
            Note(scroll, "Leave blank for stock recipes. Entries use input, output, inputUnits and outputUnits item IDs and quantities.");
            var factoryRecipes = Add(scroll, new TextField("Factory recipe overrides (JSON)") { multiline = true,
                value = draft["factoryRecipes"]?.ToString() ?? "" }, "mbv-field");
            Note(scroll, "Factory entries use id, output, outputUnits and a materials list with item and amount. Server station-economy overrides take precedence.");
            Note(scroll, "Author dry-dock designs in blueprints.json. Pilots can start eligible jobs from the shipyard.");
            Heading(scroll, "Storage and station economy");
            var storageCapacity = Add(scroll, new IntegerField("Storage units per level") { value = settings.StorageCapacityPerLevel }, "mbv-field");
            var storageTypes = Add(scroll, new IntegerField("Distinct item types per station") { value = settings.StorageItemTypes }, "mbv-field");
            var plotClaimPrice = Add(scroll, new IntegerField("New station plot claim price (CR)") { value = settings.StationPlotClaimPrice }, "mbv-field");
            Note(scroll, "Paid from the builder’s personal credits when reserving a vacant orbit. Zero disables the fee.");
            var claimPrice = Add(scroll, new IntegerField("Public station claim price (CR)") { value = settings.StationClaimPrice }, "mbv-field");
            var renamePrice = Add(scroll, new IntegerField("Station rename price (CR)") { value = settings.StationRenamePrice }, "mbv-field");
            Note(scroll, "Capacity: 1–1,000,000; item types: 1–4,096; prices: 0–2,147,483,647. Lowering storage limits never deletes existing property.");
            Heading(scroll, "Siege respawning");
            var siegeOfficers = Add(scroll, new Toggle("Allow defending faction officers") { value = settings.SiegeRespawnFactionOfficers }, "mbv-field");
            var siegeAdmins = Add(scroll, new Toggle("Allow station administrators with operations permission") { value = settings.SiegeRespawnStationAdministrators }, "mbv-field");
            var siegeBuilders = Add(scroll, new Toggle("Allow original builders with retained rights") { value = settings.SiegeRespawnOriginalBuilders }, "mbv-field");
            Note(scroll, "Owners and defending faction leaders retain their respawn privileges. Ordinary defenders must use permitted fallback stations.");
            Heading(scroll, "Race policies and player identity");
            var stationRaceMarketLimit = Add(scroll, new IntegerField("Race marketplace adjustment cap (%)")
                { value = settings.StationRaceMarketLimitPercent }, "mbv-field");
            var stationRaceRevenue = Add(scroll, new Toggle("Pay race marketplace fees to the station owner or faction")
                { value = settings.StationRaceRevenueToOwner }, "mbv-field");
            Note(scroll, "A cap of 0 disables adjustments. When fee payout is off, fees leave the economy.");
            var stationRacePolicies = Add(scroll, new Toggle("Enable station race policies")
                { value = settings.StationRacePoliciesEnabled }, "mbv-field");
            var stationRaceExemptions = Add(scroll, new Toggle("Allow station ownership authorities to grant race exemptions")
                { value = settings.StationRaceExemptionsEnabled }, "mbv-field");
            var playerIdentity = Add(scroll, new Toggle("Allow players to choose a race and portrait")
                { value = settings.PlayerIdentityEnabled }, "mbv-field");
            var gateRacePolicies = Add(scroll, new Toggle("Enable jumpgate race policies")
                { value = settings.JumpgateRacePoliciesEnabled }, "mbv-field");
            var gateRaceExemptions = Add(scroll, new Toggle("Allow gate managers to grant race exemptions")
                { value = settings.JumpgateRaceExemptionsEnabled }, "mbv-field");
            Heading(scroll, "Station and jumpgate models");
            var integrity = Add(scroll, new FloatField("Fresh scrap integrity") { value = settings.ScrapIntegrity }, "mbv-field");
            var stationScale = Add(scroll, new FloatField("Minimum station scale") { value = settings.MinimumStationScale }, "mbv-field");
            var jumpgateScale = Add(scroll, new FloatField("Minimum jumpgate scale") { value = settings.MinimumJumpgateScale }, "mbv-field");
            Note(scroll, $"Scales apply to stock and player-built structures in solo and modded multiplayer. Enter 1–{ModPlayerInfrastructure.MaxStructureScale}.");
            Note(scroll, "Use one mod_id:id reference per line. Gate references point to systems with a custom jumpgate.");
            var stationModels = Add(scroll, new TextField("Additional station models")
                { multiline = true, value = string.Join("\n", settings.StationModels) }, "mbv-field");
            Note(scroll, "Optional model thumbnails: one station reference = image ID or mod-relative image path per line.");
            var modelImages = Add(scroll, new TextField("Station model thumbnail IDs") { multiline = true,
                value = string.Join("\n", settings.StationModelImages.Select(entry => entry.Key + " = " + entry.Value)) }, "mbv-field");
            var gateModels = Add(scroll, new TextField("Additional jumpgate models")
                { multiline = true, value = string.Join("\n", settings.JumpgateModels) }, "mbv-field");

            AddInfrastructureModelPicker(scroll, "Add a project station", stationModels, Project.Stations
                .Where(station => !string.IsNullOrEmpty(station.Model)).Select(station =>
                    (station.Name, station.IsOverride ? station.OverrideRef : Project.Key(station.LocalId))));
            AddInfrastructureModelPicker(scroll, "Add a project gate", gateModels, Project.Systems
                .Where(system => system.ToJson()["jumpgate"] is JObject gate && gate["model"] != null).Select(system =>
                    (system.Name, system.IsOverride ? system.OverrideRef : Project.Key(system.LocalId))));

            Heading(scroll, "Orbital defenses and structures");
            var stockDefense = Add(scroll, new Toggle("Offer the stock orbital defense")
                { value = (bool?)draft["includeStockOrbitalDefense"] ?? true }, "mbv-field");
            var defenseLimit = Add(scroll, new IntegerField("Defense limit per orbit")
                { value = settings.OrbitalDefenseLimit }, "mbv-field");
            Note(scroll, $"Enter 0–{ModPlayerInfrastructure.MaxOrbitalDefenseLimit}. Build orders reserve a slot. A limit of 0 blocks new defense orders.");
            var otherStructureLimit = Add(scroll, new IntegerField("Other structure limit per orbit")
                { value = settings.OtherOrbitalStructureLimit }, "mbv-field");
            Note(scroll, $"Enter 0–{ModPlayerInfrastructure.MaxOtherOrbitalStructureLimit} for structures without weapons.");
            Heading(scroll, "Stock sentry maintenance");
            var stockMaintenance = Add(scroll, new IntegerField("Maintenance interval (seconds)") { value = settings.StockDefenseMaintenanceSeconds }, "mbv-field");
            var stockDecay = Add(scroll, new FloatField("Overdue integrity loss (% maximum per day)") { value = settings.StockDefenseDecayPercentPerDay }, "mbv-field");
            var stockFloor = Add(scroll, new FloatField("Minimum integrity from decay (%)") { value = settings.StockDefenseMinimumIntegrityPercent }, "mbv-field");
            Note(scroll, "Stock sentries require upkeep. Interval: 60–31,536,000 seconds; decay: 0.001–100%; floor: 15–99%. New sentries use these values; existing maintained sentries keep their saved contract.");
            Heading(scroll, "Orbital structure catalogue");
            Note(scroll, "Configure each preset using the fields below. Advanced JSON remains available for additional fields.");
            Note(scroll, "Use the example buttons to create a defense or a non-combat structure.");
            Note(scroll, "Add maintenance with intervalSeconds and materials for upkeep. Optional decayPercentPerDay defaults to 1. Optional minimumIntegrityPercent defaults to 15 and can be set from 15 to 100.");
            var structures = Add(scroll, new TextField("Orbital structure presets") { multiline = true,
                value = draft["orbitalStructures"]?.ToString(Newtonsoft.Json.Formatting.Indented) ?? "[]" }, "mbv-field");
            void AddPreset(bool defense)
            {
                try
                {
                    var entries = JArray.Parse(structures.value);
                    string prefix = defense ? "custom-defense" : "custom-structure";
                    string id = prefix;
                    for (int i = 2; entries.OfType<JObject>().Any(entry => string.Equals((string)entry["id"], id, StringComparison.OrdinalIgnoreCase)); i++)
                        id = prefix + "-" + i;
                    var preset = new JObject
                    {
                        ["id"] = id, ["name"] = defense ? "Custom defense" : "Custom structure",
                        ["assembly"] = "turret_002_static", ["defense"] = defense,
                        ["modelScale"] = 1f, ["hitRadius"] = 250f, ["integrity"] = 12000f,
                        ["buildSeconds"] = 0, ["materials"] = new JArray(new JObject { ["item"] = 156, ["amount"] = 200 })
                    };
                    if (defense)
                    {
                        preset["targetPlayers"] = true; preset["targetNpcs"] = true;
                        preset["range"] = 5000; preset["damage"] = 120; preset["fireIntervalSeconds"] = 3;
                        preset["maintenance"] = new JObject { ["intervalSeconds"] = 86400, ["decayPercentPerDay"] = 1,
                            ["minimumIntegrityPercent"] = 15, ["materials"] = new JArray(new JObject { ["item"] = 156, ["amount"] = 10 }) };
                    }
                    entries.Add(preset);
                    structures.value = entries.ToString(Newtonsoft.Json.Formatting.Indented);
                }
                catch (Newtonsoft.Json.JsonException e) { Status("Repair the preset JSON first: " + e.Message, true); }
            }
            var templates = Row(scroll);
            Act(templates, "+ Defense preset", () => AddPreset(true));
            Act(templates, "+ Other structure", () => AddPreset(false));
            var graphical = Add(scroll, new VisualElement());
            var errorLabel = Add(box, new Label(), "mbv-note", "mbv-warn");
            void RenderPresets()
            {
                graphical.Clear();
                JArray entries;
                try
                {
                    entries = JArray.Parse(structures.value);
                    // A malformed value should be repairable in the raw editor, not crash its graphical view.
                    ModPlayerInfrastructure.Parse(new JObject { ["orbitalStructures"] = entries.DeepClone() });
                }
                catch (Exception e) when (e is Newtonsoft.Json.JsonException || e is ModJsonException || e is FormatException || e is OverflowException)
                { Note(graphical, "Repair the advanced JSON: " + e.Message); return; }
                void Sync() => structures.SetValueWithoutNotify(entries.ToString(Newtonsoft.Json.Formatting.Indented));
                void MaterialEditor(VisualElement parent, JObject owner, string heading)
                {
                    Heading(parent, heading);
                    var costs = owner["materials"] as JArray;
                    if (costs == null) { costs = new JArray(); owner["materials"] = costs; }
                    foreach (var token in costs.ToList())
                    {
                        if (!(token is JObject cost)) continue;
                        var line = Add(parent, new VisualElement(), "mbv-panel");
                        int item = (int?)cost["item"] ?? 156;
                        var choices = Database.Shared.Items.Where(entry => entry != null && entry.index >= 0)
                            .OrderBy(entry => entry.name).ToList();
                        var labels = choices.Select(entry => entry.name + " [#" + entry.index + "]").ToList();
                        int current = choices.FindIndex(entry => entry.index == item);
                        if (current < 0) { labels.Insert(0, "Unresolved item #" + item); }
                        var pick = Add(line, new DropdownField("Material", labels, Math.Max(0, current)), "mbv-field");
                        bool unresolved = current < 0;
                        pick.RegisterValueChangedCallback(_ =>
                        {
                            int index = pick.index - (unresolved ? 1 : 0);
                            if (index < 0 || index >= choices.Count) return;
                            int chosen = choices[index].index;
                            if (costs.OfType<JObject>().Any(other => other != cost && (int?)other["item"] == chosen))
                            { errorLabel.text = "A preset cannot repeat a material item."; RenderPresets(); return; }
                            cost["item"] = chosen; Sync();
                        });
                        Int(line, "Units", (int?)cost["amount"] ?? 1, 1, 100000, value => { cost["amount"] = value; Sync(); });
                        if (costs.Count > 1) Act(line, "Remove material", () => { cost.Remove(); Sync(); RenderPresets(); });
                    }
                    Act(parent, "+ Material", () =>
                    {
                        if (costs.Count >= 32) { errorLabel.text = "At most 32 material entries are allowed."; return; }
                        int item = Database.Shared.Items.Find(entry => entry != null && entry.index >= 0 &&
                            !costs.OfType<JObject>().Any(cost => (int?)cost["item"] == entry.index))?.index ?? -1;
                        if (item < 0) return;
                        costs.Add(new JObject { ["item"] = item, ["amount"] = 1 });
                        Sync(); RenderPresets();
                    });
                }
                foreach (var token in entries.ToList())
                {
                    if (!(token is JObject preset)) { Note(graphical, "Invalid preset: expected an object."); continue; }
                    var group = Add(graphical, new VisualElement(), "mbv-panel");
                    Heading(group, (string)preset["name"] ?? "Unnamed preset");
                    Text(group, "Preset ID", (string)preset["id"], 48, value => { preset["id"] = value.Trim(); Sync(); });
                    Text(group, "Display name", (string)preset["name"], 64, value => { preset["name"] = value.Trim(); Sync(); });
                    bool defense = (bool?)preset["defense"] ?? false;
                    var defenseToggle = Add(group, new Toggle("Armed defense") { value = defense }, "mbv-field");
                    defenseToggle.RegisterValueChangedCallback(e =>
                    {
                        preset["defense"] = e.newValue;
                        if (!e.newValue) preset.Remove("maintenance");
                        Sync(); RenderPresets();
                    });
                    if (defense)
                    {
                        var sentries = ModPlayerInfrastructure.SentryAssemblies.ToList();
                        int index = sentries.IndexOf(ModPlayerInfrastructure.DefenseAssembly((string)preset["assembly"]));
                        var model = Add(group, new DropdownField("Deployable sentry model", sentries, index), "mbv-field");
                        model.RegisterValueChangedCallback(_ =>
                        {
                            if (model.index < 0) return;
                            preset.Remove("stationModel");
                            preset["assembly"] = sentries[model.index];
                            Sync();
                        });
                        Note(group, "Defense models are 35 times the deployed sentry size.");
                    }
                    else
                    {
                        var modelType = Add(group, new DropdownField("Model source", new List<string> { "Assembly", "Station reference" },
                            preset["stationModel"] == null ? 0 : 1), "mbv-field");
                        modelType.RegisterValueChangedCallback(_ =>
                        {
                            if (modelType.index == 0) { preset.Remove("stationModel"); preset["assembly"] = "turret_002_static"; }
                            else { preset.Remove("assembly"); preset["stationModel"] = "70"; }
                            Sync(); RenderPresets();
                        });
                        string modelKey = preset["stationModel"] == null ? "assembly" : "stationModel";
                        Text(group, modelKey == "assembly" ? "Assembly name" : "Station model reference", (string)preset[modelKey], 128,
                            value => { preset[modelKey] = value.Trim(); Sync(); });
                        if (modelKey == "assembly")
                        {
                            var assemblies = Database.Shared.Assemblies.Where(entry => entry != null && !string.IsNullOrEmpty(entry.name))
                                .Select(entry => entry.name).Distinct().OrderBy(name => name).ToList();
                            if (assemblies.Count > 0)
                            {
                                var options = new List<string> { "Choose an assembly…" }; options.AddRange(assemblies);
                                var pick = Add(group, new DropdownField("Available models", options, 0), "mbv-field");
                                pick.RegisterValueChangedCallback(_ =>
                                {
                                    if (pick.index > 0) { preset["assembly"] = options[pick.index]; Sync(); RenderPresets(); }
                                });
                            }
                        }
                    }
                    Text(group, "Allowed sponsor races (one reference per line; empty = all)",
                        string.Join("\n", (preset["sponsorRaces"] as JArray)?.Values<string>() ?? Enumerable.Empty<string>()), 4096,
                        value => { preset["sponsorRaces"] = InfrastructureReferences(value); Sync(); }, true);
                    void Number(string key, string label, float fallback, float min, float max) =>
                        Float(group, label, (float?)preset[key] ?? fallback, min, max, value => { preset[key] = value; Sync(); });
                    void Whole(string key, string label, int fallback, int min, int max) =>
                        Int(group, label, (int?)preset[key] ?? fallback, min, max, value => { preset[key] = value; Sync(); });
                    if (!defense) Number("modelScale", "Model scale", 1, 0.01f, 10);
                    Number("hitRadius", "Hit radius (m)", 250, 10, 2000);
                    Number("integrity", "Maximum integrity", 12000, 1, 10000000);
                    Whole("buildSeconds", "Build duration (seconds)", 0, 0, 2592000);
                    MaterialEditor(group, preset, "Construction materials");
                    if (defense)
                    {
                        foreach (string target in new[] { "targetPlayers", "targetNpcs" })
                        {
                            var flag = Add(group, new Toggle(target == "targetPlayers" ? "Target hostile players" : "Target hostile NPCs")
                                { value = (bool?)preset[target] ?? true }, "mbv-field");
                            flag.RegisterValueChangedCallback(e => { preset[target] = e.newValue; Sync(); });
                        }
                        Number("range", "Weapon range (m)", 5000, 50, 20000);
                        Number("damage", "Damage per shot", 120, 1, 10000);
                        Whole("fireIntervalSeconds", "Fire interval (seconds)", 3, 1, 120);
                        var upkeep = Add(group, new Toggle("Require maintenance") { value = preset["maintenance"] is JObject }, "mbv-field");
                        upkeep.RegisterValueChangedCallback(e =>
                        {
                            if (e.newValue) preset["maintenance"] = new JObject { ["intervalSeconds"] = 86400, ["decayPercentPerDay"] = 1,
                                ["minimumIntegrityPercent"] = 15, ["materials"] = new JArray(new JObject { ["item"] = 156, ["amount"] = 10 }) };
                            else preset.Remove("maintenance");
                            Sync(); RenderPresets();
                        });
                        if (preset["maintenance"] is JObject maintenance)
                        {
                            Int(group, "Maintenance interval (seconds)", (int?)maintenance["intervalSeconds"] ?? 86400, 60, 31536000,
                                value => { maintenance["intervalSeconds"] = value; Sync(); });
                            Float(group, "Overdue integrity decay (% per day)", (float?)maintenance["decayPercentPerDay"] ?? 1, 0, 100,
                                value => { maintenance["decayPercentPerDay"] = value; Sync(); });
                            Float(group, "Minimum remaining integrity (%)", (float?)maintenance["minimumIntegrityPercent"] ?? 15, 15, 100,
                                value => { maintenance["minimumIntegrityPercent"] = value; Sync(); });
                            MaterialEditor(group, maintenance, "Maintenance materials");
                        }
                    }
                    Act(group, "Remove preset", () => { preset.Remove(); Sync(); RenderPresets(); }, "mbv-danger");
                }
            }
            structures.isDelayed = true;
            structures.RegisterValueChangedCallback(_ => RenderPresets());
            RenderPresets();
            var actions = Row(box);
            Act(actions, T("mbApply", "Apply"), () =>
            {
                draft["enabled"] = enabled.value;
                draft["jumpgatesEnabled"] = gates.value;
                draft["storageCapacityPerLevel"] = storageCapacity.value;
                draft["storageItemTypes"] = storageTypes.value;
                draft["stationPlotClaimPrice"] = plotClaimPrice.value;
                draft["stationClaimPrice"] = claimPrice.value;
                draft["stationRenamePrice"] = renamePrice.value;
                draft["siegeRespawnFactionOfficers"] = siegeOfficers.value;
                draft["siegeRespawnStationAdministrators"] = siegeAdmins.value;
                draft["siegeRespawnOriginalBuilders"] = siegeBuilders.value;
                draft["stockDefenseMaintenanceSeconds"] = stockMaintenance.value;
                draft["stockDefenseDecayPercentPerDay"] = stockDecay.value;
                draft["stockDefenseMinimumIntegrityPercent"] = stockFloor.value;
                draft["stationBuildSeconds"] = stationBuildSeconds.value;
                draft["jumpgateBuildSeconds"] = jumpgateBuildSeconds.value;
                var moduleTimes = new JObject();
                foreach (var module in moduleBuildFields) moduleTimes[module.Key] = module.Value.value;
                draft["moduleBuildSeconds"] = moduleTimes;
                draft["includeStockStations"] = stockStations.value;
                draft["includeStockJumpgates"] = stockGates.value;
                draft["scrapIntegrity"] = integrity.value;
                draft["minimumStationScale"] = stationScale.value;
                draft["minimumJumpgateScale"] = jumpgateScale.value;
                draft["stationRaceMarketLimitPercent"] = stationRaceMarketLimit.value;
                draft["stationRaceRevenueToOwner"] = stationRaceRevenue.value;
                draft["stationRacePoliciesEnabled"] = stationRacePolicies.value;
                draft["stationRaceExemptionsEnabled"] = stationRaceExemptions.value;
                draft["playerIdentityEnabled"] = playerIdentity.value;
                draft["jumpgateRacePoliciesEnabled"] = gateRacePolicies.value;
                draft["jumpgateRaceExemptionsEnabled"] = gateRaceExemptions.value;
                draft["stationModels"] = InfrastructureReferences(stationModels.value);
                draft["jumpgateModels"] = InfrastructureReferences(gateModels.value);
                draft["includeStockOrbitalDefense"] = stockDefense.value;
                draft["orbitalDefenseLimit"] = defenseLimit.value;
                draft["otherOrbitalStructureLimit"] = otherStructureLimit.value;
                try
                {
                    if (string.IsNullOrWhiteSpace(refineryRecipes.value)) draft.Remove("refineryRecipes");
                    else draft["refineryRecipes"] = JArray.Parse(refineryRecipes.value);
                    if (string.IsNullOrWhiteSpace(factoryRecipes.value)) draft.Remove("factoryRecipes");
                    else draft["factoryRecipes"] = JArray.Parse(factoryRecipes.value);
                    var images = new JObject();
                    foreach (string line in (modelImages.value ?? "").Split('\n'))
                    {
                        if (string.IsNullOrWhiteSpace(line)) continue;
                        int split = line.IndexOf('=');
                        if (split <= 0 || split == line.Length - 1) throw new ModJsonException("Use station reference = image ID for each thumbnail.");
                        string reference = line.Substring(0, split).Trim();
                        if (images[reference] != null) throw new ModJsonException("Duplicate thumbnail reference: " + reference);
                        images.Add(reference, line.Substring(split + 1).Trim());
                    }
                    draft["stationModelImages"] = images;
                    draft["orbitalStructures"] = JArray.Parse(structures.value);
                    ModPlayerInfrastructure.Parse(draft);
                }
                catch (Exception error) when (error is ModJsonException || error is Newtonsoft.Json.JsonException)
                {
                    errorLabel.text = error.Message;
                    return;
                }
                SaveInfrastructure(draft, original);
            });
            Act(actions, "Use inherited rules", () => SaveInfrastructure(new JObject(), original, true));
            Act(actions, "Discard changes", ShowPlayerInfrastructure);
        }

        void SaveInfrastructure(JObject rules, JObject original, bool inherit = false)
        {
            try { Project.RefreshProtectedConfigurations(); }
            catch (Exception e) when (e is System.IO.IOException || e is UnauthorizedAccessException)
            { Status(e.Message, true); return; }
            if (!JToken.DeepEquals(original, Project.PlayerInfrastructure))
            {
                Status("Player infrastructure changed on disk while this draft was open. Discard/reopen the draft before applying it.", true);
                return;
            }
            if (inherit) Project.RemovePlayerInfrastructureConfiguration();
            else Project.PlayerInfrastructure = rules;
            MarkDirty();
            if (!TrySaveNow()) { RequestReload(false); return; }
            RequestReload(false);
            RefreshPlayerInfrastructure();
            Status(T("mbSaved", "Saved."), false);
        }

        static JArray InfrastructureReferences(string text) => new JArray((text ?? "").Split('\n')
            .Select(reference => reference.Trim()).Where(reference => !string.IsNullOrEmpty(reference)));

        void AddInfrastructureModelPicker(VisualElement panel, string title, TextField field,
            IEnumerable<(string name, string reference)> models)
        {
            var choices = models.Where(model => !string.IsNullOrEmpty(model.reference)).ToList();
            if (choices.Count == 0) return;
            var labels = choices.Select(model => (string.IsNullOrEmpty(model.name) ? model.reference : model.name)
                + " [" + model.reference + "]").ToList();
            labels.Insert(0, "Choose a model");
            var picker = Add(panel, new DropdownField(title, labels, 0), "mbv-field");
            picker.RegisterValueChangedCallback(_ =>
            {
                if (picker.index <= 0) return;
                string reference = choices[picker.index - 1].reference;
                if (!InfrastructureReferences(field.value).Values<string>().Contains(reference, StringComparer.OrdinalIgnoreCase))
                    field.value = string.IsNullOrWhiteSpace(field.value) ? reference : field.value.TrimEnd() + "\n" + reference;
                picker.SetValueWithoutNotify(labels[0]);
            });
        }

        void ShowOptions()
        {
            modal.Clear();
            optionsView = new OptionsView(ShowMenu, true);
            optionsView.Root.EnableInClassList("can-hover", true);
            optionsView.Changed += c => { if (c.def.kind == OptionKind.Choice || c.def.kind == OptionKind.Toggle) sound(false); };
            modal.Add(optionsView.Root);
            modal.AddToClassList("mbv-modal--options");
            modal.AddToClassList("mbv-modal--shown");
            optionsView.Select(optionsView.ActiveTab);
        }

        /// <summary>mod.json's other fields: the website, the credits and the Mods screen's picture.</summary>
        void ShowModDetails()
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--list", "mbv-panel");
            Heading(box, T("mbModDetails", "Mod details"));
            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            Text(scroll, T("mbName", "Name"), Project.Name, 60, v => { if (v.Trim().Length > 0) { Project.Name = v.Trim(); MarkDirty(); } });
            Text(scroll, T("mbAuthor", "Author"), Project.Author, 60, v => { Project.Author = v.Trim(); MarkDirty(); });
            Text(scroll, T("mbVersion", "Version"), Project.Version, 20, v => { if (v.Trim().Length > 0) { Project.Version = v.Trim(); MarkDirty(); } });
            Text(scroll, T("mbDescription", "Description"), Project.Description, 600, v => { Project.Description = v; MarkDirty(); }, true);
            Text(scroll, T("mbWebsite", "Website"), Project.Website, 200, v => { Project.Website = v; MarkDirty(); });
            Text(scroll, T("mbModTag", "Tag (dim after the names of what it adds: GoF3, HD...)"), Project.Tag, 24, v => { Project.Tag = v; MarkDirty(); });
            Text(scroll, T("mbCredits", "Credits (who made what)"), Project.Credits, 2000, v => { Project.Credits = v; MarkDirty(); }, true);
            var row = Row(scroll);
            Add(row, new Label($"{T("mbPreview", "Picture")}: {Project.PreviewImage ?? T("mbNone", "none")}"), "mbv-inline-label");
            if (ModImport.Available)
                Act(row, T("mbChoose", "Choose…"), () => PickImage(T("mbPreview", "Picture"), png => { Project.SetPreviewImage(png); MarkDirty(); ShowModDetails(); }), "mbv-step");
            Note(scroll, T("mbPreviewNote", "The picture beside the mod in the Mods screen (preview.png, 16:9)."));
            Act(box, T("mbClose", "Close"), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
        }

        /// <summary>The project's texts in another language (text/&lt;lang&gt;.json): every name and description beside its
        /// English, saved as typed.</summary>
        void ShowTranslations(string lang)
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--list", "mbv-panel");
            Heading(box, T("mbTranslations", "Translations"));
            int at = Array.IndexOf(ModProject.TextLanguages, lang);
            Segments(box, null, ModProject.TextLanguages.Select(l => l.ToUpperInvariant()).ToArray(), Math.Max(0, at), n => ShowTranslations(ModProject.TextLanguages[n]));
            var scroll = Add(box, new ScrollView(ScrollViewMode.Vertical), "mbv-picker-scroll");
            var texts = Project.Texts(lang);
            var all = Project.TranslatableTexts();
            if (all.Count == 0) Note(scroll, T("mbNothingToTranslate", "Nothing to translate yet: names and descriptions of items, ships, systems and stations show here."));
            foreach (var (key, english) in all)
            {
                Caption(scroll, key);
                if (!string.IsNullOrEmpty(english)) Note(scroll, english);
                texts.TryGetValue(key, out string cur);
                string k = key;
                Text(scroll, lang.ToUpperInvariant(), cur, 600, v => { Project.SetText(lang, k, v); MarkDirty(); }, key.EndsWith(".description"));
            }
            Note(scroll, T("mbTranslationsNote", "Empty = English. Missions and characters carry their own languages."));
            Act(box, T("mbClose", "Close"), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
        }

        /// <summary>The mods this one depends on (mod.json "dependencies"): each with its state, Remove; and the other mods the
        /// project's files name that aren't one yet (Add).</summary>
        protected void ShowDependencies()
        {
            modal.Clear();
            var box = Add(modal, new VisualElement(), "mbv-modal-box", "mbv-modal-box--list", "mbv-panel");
            Heading(box, T("mbDependencies", "Dependencies"));
            Note(box, T("mbDependenciesNote", "Mods whose content this one uses; picking another mod's content adds it here."));
            var deps = Project.Dependencies;
            var named = Project.ModsNamed();
            foreach (var d in deps)
            {
                var m = ModManager.Find(d);
                var row = Row(box);
                string state = m == null ? T("mbDepMissing", "not installed") : m.Broken ? T("mbDepBroken", "has errors") : "v" + m.Version;
                Add(row, new Label($"{m?.Name ?? d}  ·  {state}" + (named.Contains(d) ? "" : "  ·  " + T("mbDepUnused", "not used by this mod's files"))), "mbv-inline-label");
                string id = d;
                Act(row, T("mbRemove", "Remove"), () =>
                {
                    Project.RemoveDependency(id);
                    RequestReload(false);
                    ShowDependencies();
                }, "mbv-danger");
            }
            if (deps.Count == 0) Note(box, T("mbNoDependencies", "None: this mod uses only the game's content and its own."));
            foreach (var d in named.Where(n => !deps.Contains(n, StringComparer.OrdinalIgnoreCase)))
            {
                var m = ModManager.Find(d);
                var row = Row(box);
                Add(row, new Label(string.Format(T("mbDepNamed", "The files name \"{0}\", which isn't a dependency"), m?.Name ?? d)), "mbv-inline-label");
                string id = d;
                Act(row, "+ " + T("mbAdd", "Add"), () =>
                {
                    Project.AddDependency(id, ModManager.Find(id)?.Version);
                    RequestReload(false);
                    ShowDependencies();
                });
            }
            Act(box, T("mbClose", "Close"), CloseModal);
            modal.AddToClassList("mbv-modal--shown");
        }

        // ---- status -------------------------------------------------------------------------------------------

        protected void Status(string text, bool error)
        {
            statusText = text;
            statusError = error;
            statusMs = error ? 8000f : 4000f;
        }

        /// <summary>The project's errors and warnings as the game read it (a broken entry keeps it out of the game).</summary>
        protected void ShowProblems()
        {
            var mod = ModManager.BuilderProject;
            if (mod == null) return;
            if (mod.Errors.Count > 0) Status("× " + string.Join("\n× ", mod.Errors.Take(3)), true);
            else if (mod.Warnings.Count > 0) Status("! " + string.Join("\n! ", mod.Warnings.Take(3)), false);
        }

        // ---- per frame ---------------------------------------------------------------------------------------

        /// <summary>Narrower screens get narrower panels: below 16:10 'mbv-narrow', below about 4:3 'mbv-compact' too.</summary>
        protected void UpdateLayoutClasses()
        {
            float w = root.layout.width, h = root.layout.height;
            if (float.IsNaN(w) || h <= 0f) return;
            float aspect = w / h;
            root.EnableInClassList("mbv-narrow", aspect < 1.58f);
            root.EnableInClassList("mbv-compact", aspect < 1.4f);
        }

        /// <summary>The shared part of a frame: saving, the reload, the undo buttons, the status line. False: nothing more this
        /// frame (the builder is closing).</summary>
        protected bool UpdateCommon(float dt)
        {
            if (!ModBuilder.Active) return false;
            UpdateLayoutClasses();
            nowMs += dt;
            if (saveDirty && nowMs >= saveAtMs) SaveNow();
            else if (historyPending && !saveDirty && nowMs >= saveAtMs) CaptureHistory();
            CheckConfigurationModal();
            if (IsRulesKind(kind) && Project != null && configurationPageRevision != Project.ConfigurationRevision)
            {
                CloseModal();
                RefreshRulesPage();
            }
            UpdateOptimize();
            UpdateUndoButtons();
            if (reloadPending && !saveDirty && nowMs >= reloadAtMs && CanReload)
            {
                reloadPending = false;
                reloading = true;
                ModBuilder.Reload();
                OnReloadStarted();
            }
            if (reloading)
            {
                if (!ReloadDone) { statusMs = Mathf.Max(statusMs, 300f); if (!statusError) statusText = T("mbUpdating", "Updating the preview…"); }
                else
                {
                    reloading = false;
                    ShowProblems();
                    OnReloaded();
                    var queued = afterReload.ToArray();
                    afterReload.Clear();
                    foreach (var a in queued) a();
                }
            }
            if (statusMs > 0f) statusMs -= dt;
            status.text = statusMs > 0f ? statusText : "";
            status.style.display = status.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            status.EnableInClassList("mbv-status--error", statusError);
            return true;
        }

        /// <summary>Esc (the open modal, a text field, then the screen's own, then the Menu), Q / E in the Options, Ctrl+Z / Y.
        /// True: the keys are taken this frame (a modal or text field has them).</summary>
        protected bool ReadCommonKeys(Func<bool> escape = null)
        {
            var kb = Keyboard.current;
            if (kb == null || (optionsView != null && OptionControl.ConsumingEditKeys)) return true;
            var focused = root.panel?.focusController?.focusedElement as VisualElement;
            bool typing = focused != null && TextFieldKeys.InTextField(focused);
            if (kb.escapeKey.wasPressedThisFrame)
            {
                if (optionsView != null) { if (!optionsView.CloseResetPrompt()) ShowMenu(); }   // Options: back to the Menu
                else if (ModalOpen) CloseModal();
                else if (typing) focused.Blur();
                else if (escape == null || !escape()) ShowMenu();   // nothing else to close: the Menu, like the station's Esc
                return true;
            }
            if (optionsView != null)
            {
                // Q / E switch the Options tabs, as in the game's menus.
                if (kb.qKey.wasPressedThisFrame) optionsView.StepTab(-1);
                if (kb.eKey.wasPressedThisFrame) optionsView.StepTab(1);
                return true;
            }
            if (typing || ModalOpen) return true;
            // Ctrl+Z undo, Ctrl+Y / Ctrl+Shift+Z redo (a text field keeps its own).
            if (kb.ctrlKey.isPressed && kb.zKey.wasPressedThisFrame) { UndoRedo(kb.shiftKey.isPressed); return true; }
            if (kb.ctrlKey.isPressed && kb.yKey.wasPressedThisFrame) { UndoRedo(true); return true; }
            return false;
        }
    }
}
