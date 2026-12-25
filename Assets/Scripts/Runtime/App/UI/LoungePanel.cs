// LoungePanel.cs
// The Space Lounge's agents over the 3D bar (SpaceLounge 0x197890; Reference/research/freelance_missions.md 3,
// lounge_ui.md 1): tapping a visitor opens the chat with that agent (LoungeChat): portrait (ImageFactory::createChar
// parts), the agent's text, the answer buttons (green Okay / red No thanks, Let me see it or Show it on the map / What's
// the risk?; a single white Okay for closing lines) and one lounge voice greeting. A deal asks through the station's
// confirmation dialog, failed checks show as a message; "Show it on the map" opens the star map in mission mode (view
// only), bought coordinates open it on the new system when the chat closes. The camera does not move while talking.
// The plates over the visitors show what the original's hover label shows (the race until talked to, then the name and
// role); the remake shows them all the time and adds a visitor list for keyboard / controller.
// Plain class driven by StationMenu (like HangarWindow).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public class LoungePanel
    {
        readonly StationMenu menu;
        readonly StationLevel level;
        readonly VisualElement root, tags, list, chatWindow, portrait, choices;
        // Modified: the visitor list as a drawer at the right edge, closed until its arrow tab is pressed (or a controller /
        // the arrow keys move into it): open, it covered the bar's right side.
        readonly VisualElement rowsBox;
        readonly Button drawerTab;
        readonly Label drawerArrow;
        bool drawerOpen;
        bool chatOnLeft;   // the chat window on the left, the visitor talked to right of it (OpenChat)
        readonly Label chatName, chatSub, chatText;
        readonly TextReveal chatReveal;   // the animated dialogue option
        readonly ScrollView chatScroll;
        readonly Button chatClose;
        readonly List<VisualElement> tagItems = new List<VisualElement>();
        readonly List<Button> rows = new List<Button>();
        readonly List<Button> choiceButtons = new List<Button>();
        readonly HashSet<int> smallTalkUsed = new HashSet<int>();   // SpaceLounge+0x58, per lounge visit
        LoungeChat chat;
        int selected = -1;
        bool built;

        static string T(int id) => Localization.Get(id);

        public LoungePanel(StationMenu menu, StationLevel level, VisualElement root)
        {
            if (level != null) level.VisitorPicked = i => { menu.PlayRelease(); OpenChat(i); };   // VR: the laser on a visitor
            this.menu = menu;
            this.level = level;
            this.root = root;
            tags = root.Q("loungeTags");
            list = root.Q("loungeList");
            list.AddToClassList("lounge-list--closed");
            drawerTab = new Button { focusable = false };
            drawerTab.AddToClassList("lounge-drawer-tab");
            drawerArrow = new Label("\u2039") { pickingMode = PickingMode.Ignore };
            drawerArrow.AddToClassList("lounge-drawer-arrow");
            drawerTab.Add(drawerArrow);
            drawerTab.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            drawerTab.clicked += () => { menu.PlayRelease(); SetDrawer(!drawerOpen); };
            list.Add(drawerTab);
            rowsBox = new VisualElement { pickingMode = PickingMode.Ignore };
            rowsBox.AddToClassList("lounge-rows");
            // Keys or a controller giving a row the focus open it (the station's first focus, FocusFirst, the arrows), so a
            // hidden row is never the one selected. Modified: on any focus but the mouse's or a touch (a hovered row takes the
            // focus too, and it is open then anyway); a NavigationMoveEvent here never arrived (StationMenu.OnNavigate, on the
            // root's trickle-down, stops every one), and a FocusIn opened it for a controller only.
            rowsBox.RegisterCallback<FocusInEvent>(_ =>
            {
                if (InputMode.Current != InputKind.Touch && !InputMode.MousePointing) SetDrawer(true);
            });
            list.Add(rowsBox);
            chatWindow = root.Q("chatWindow");
            portrait = root.Q("chatPortrait");
            choices = root.Q("chatChoices");
            chatName = root.Q<Label>("chatName");
            chatSub = root.Q<Label>("chatSub");
            chatText = root.Q<Label>("chatText");
            chatReveal = new TextReveal(chatText);
            chatScroll = root.Q<ScrollView>("chatScroll");
            chatScroll.RegisterCallback<PointerDownEvent>(_ => chatReveal?.Finish());   // a tap shows the whole line
            chatScroll.verticalScrollerVisibility = ScrollerVisibility.Auto;
            chatScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            chatClose = root.Q<Button>("chatClose");
            chatClose.text = Localization.Extra("hudBack", "BACK").OgCase();
            chatClose.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
            chatClose.clicked += () => { menu.PlayRelease(); CloseChat(); };
        }

        /// <summary>Opens or closes the visitor drawer (the arrow points the way it will move).</summary>
        public void SetDrawer(bool open)
        {
            drawerOpen = open;
            list.EnableInClassList("lounge-list--closed", !open);
            drawerArrow.text = open ? "\u203A" : "\u2039";
            // Modified: closed, the rows' left edge stays on screen beside the tab (invisible): not clickable then, and a row
            // keeping the focus (closed with the mouse) gives it up, so Enter can't open a chat with a hidden visitor.
            foreach (var row in rows) row.pickingMode = open ? PickingMode.Position : PickingMode.Ignore;
            if (!open && root.focusController?.focusedElement is VisualElement f && rowsBox.Contains(f)) f.Blur();
        }

        Database Db => level.Database;
        int Station => level.Station != null ? level.Station.index : Session.StationIndex;

        /// <summary>The bar is shown with its intro over: tags and list are up.</summary>
        public bool Active => level != null && level.View == StationView.Lounge && !level.IntroPlaying;
        public bool ChatOpen => chat != null;

        // ---- visitors ---------------------------------------------------------------------------------------

        /// <summary>Modified: the labels set while this window was built, read again from the table loaded now
        /// (StationMenu.RefreshTexts on Localization.Changed). What Open / Build writes already reads it as it goes.</summary>
        public void RefreshTexts()
        {
            if (chatClose != null) chatClose.text = Localization.Extra("hudBack", "BACK").OgCase();
            if (built) Build();   // the visitors' plates and roles; one never shown builds in the new language anyway
        }

        void Build()
        {
            built = true;
            tags.Clear(); rowsBox.Clear(); tagItems.Clear(); rows.Clear();
            for (int i = 0; i < level.VisitorAgentCount; i++)
            {
                int index = i;
                var a = level.VisitorAgent(i);

                var tag = new VisualElement();
                tag.AddToClassList("lounge-tag");
                var name = new Label { pickingMode = PickingMode.Ignore };
                name.AddToClassList("lounge-tag-name");
                name.AddToClassList("gof-semibold");
                tag.Add(name);
                var mark = new VisualElement { pickingMode = PickingMode.Ignore };
                mark.AddToClassList("lounge-tag-mark");
                tag.Add(mark);
                tag.RegisterCallback<PointerDownEvent>(e => { menu.PlayPush(); e.StopPropagation(); });
                tag.RegisterCallback<PointerUpEvent>(e => { menu.PlayRelease(); OpenChat(index); e.StopPropagation(); });
                tags.Add(tag);
                tagItems.Add(tag);

                var row = new Button();
                row.AddToClassList("lounge-row");
                var titles = new VisualElement { pickingMode = PickingMode.Ignore };
                titles.AddToClassList("lounge-row-titles");
                var rn = new Label { pickingMode = PickingMode.Ignore };
                rn.AddToClassList("lounge-row-name");
                rn.AddToClassList("gof-semibold");
                titles.Add(rn);
                var rs = new Label { pickingMode = PickingMode.Ignore };
                rs.AddToClassList("lounge-row-sub");
                titles.Add(rs);
                row.Add(titles);
                row.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
                row.clicked += () => { menu.PlayRelease(); OpenChat(index); };
                row.RegisterCallback<FocusInEvent>(_ => selected = index);
                row.pickingMode = drawerOpen ? PickingMode.Position : PickingMode.Ignore;   // (SetDrawer)
                rowsBox.Add(row);
                rows.Add(row);
            }
            RefreshMarks();
        }

        /// <summary>The plates (race until talked to, then name + role) and a mark on agents not heard yet (remake).</summary>
        void RefreshMarks()
        {
            numbered = InputMode.Current == InputKind.KeyboardMouse;
            for (int i = 0; i < tagItems.Count; i++)
            {
                var a = level.VisitorAgent(i);
                var (name, role) = LoungeChat.Plate(a);
                tagItems[i].Q<Label>(className: "lounge-tag-name").text = role.Length > 0 ? $"{name}  <color=#FFA630>{role}</color>" : name;
                var mark = tagItems[i].Q(className: "lounge-tag-mark");
                mark.style.display = a.accepted ? DisplayStyle.None : DisplayStyle.Flex;
                mark.EnableInClassList("lounge-tag-mark--known", a.known);
                if (i < rows.Count)
                {
                    // Keys and mouse: the row's number key in front (#75; the PC version's numbered menus, like the autopilot's).
                    rows[i].Q<Label>(className: "lounge-row-name").text = numbered && i < 9 ? $"{i + 1}.  {name}" : name;
                    rows[i].Q<Label>(className: "lounge-row-sub").text = role.Length > 0 ? role : a.known || a.IsStory ? T(406 + a.race) : "";
                }
            }
        }

        bool numbered;

        /// <summary>#75: the number keys 1-9 pick the visitors in the list's order (the station menu's 1 / 2 / 3 / 4 / 5 then
        /// aren't its buttons). True when a number key was pressed: a visitor's chat opened, or none that far down.</summary>
        public bool NumberKey(UnityEngine.InputSystem.Keyboard kb)
        {
            if (kb == null || !Active || ChatOpen) return false;
            for (int i = 0; i < 9; i++)
            {
                if (!kb[UnityEngine.InputSystem.Key.Digit1 + i].wasPressedThisFrame && !kb[UnityEngine.InputSystem.Key.Numpad1 + i].wasPressedThisFrame) continue;
                if (i < level.VisitorAgentCount) { menu.PlayRelease(); OpenChat(i); }
                return true;
            }
            return false;
        }

        public void OnViewChanged()
        {
            bool on = Active;
            root.EnableInClassList("lounge-open", on);
            if (!on) { if (ChatOpen) CloseChat(false); smallTalkUsed.Clear(); return; }
            if (!built) Build();
        }

        /// <summary>Per frame: the tags follow the visitors' heads on screen.</summary>
        public void Update()
        {
            bool wasRevealing = chatReveal.Running;
            chatReveal.Tick(Time.unscaledDeltaTime * 1000f);
            if (chat != null && choiceButtons.Count > 0)
            {
                bool ready = !chatReveal.Running;
                foreach (var button in choiceButtons) button.SetEnabled(ready);
                // The reveal ended: the first answer, unless the player moved off the default (BACK) meanwhile.
                if (wasRevealing && ready && (root.focusController?.focusedElement == null || root.focusController.focusedElement == chatClose))
                    menu.Focus(choiceButtons[0]);
            }
            if (built && numbered != (InputMode.Current == InputKind.KeyboardMouse)) RefreshMarks();   // the numbers follow the input
            bool on = Active;
            if (on != root.ClassListContains("lounge-open")) OnViewChanged();
            if (built && tagItems.Count != level.VisitorAgentCount) Build();   // remake multiplayer: event missions' visitors joined
            if (!on || tags.panel == null) return;
            // Remake (#82): the camera puts the visitor talked to in the middle of the room beside the chat window: left of
            // it, or right of it when the window is on the left (chatOnLeft).
            var wb = chatWindow.worldBound;
            float panelW = root.panel.visualTree.worldBound.width;
            if (selected >= 0 && wb.width > 0f && panelW > 0f)
                level.ChatFrameX = chatOnLeft ? Mathf.Clamp((wb.xMax + panelW) * 0.5f / panelW, 0.5f, 0.85f)
                                              : Mathf.Clamp(wb.xMin * 0.5f / panelW, 0.15f, 0.5f);
            var cam = level.MainCamera;
            if (cam == null) return;
            for (int i = 0; i < tagItems.Count; i++)
            {
                var head = level.VisitorHead(i);
                bool front = Vector3.Dot(head - cam.transform.position, cam.transform.forward) > 0f;
                tagItems[i].style.display = front ? DisplayStyle.Flex : DisplayStyle.None;
                if (!front) continue;
                var p = RuntimePanelUtils.CameraTransformWorldToPanel(tags.panel, head, cam);
                tagItems[i].style.left = p.x;
                tagItems[i].style.top = p.y;
                tagItems[i].EnableInClassList("lounge-tag--selected", i == selected);
            }
        }

        // ---- chat -------------------------------------------------------------------------------------------

        public void OpenChat(int index)
        {
            if (index < 0 || index >= level.VisitorAgentCount) return;
            selected = index;
            // Remake (the user's request): a visitor standing in the right half of the view keeps to the right, the chat
            // window on the left; one in the left half the other way round (it was always the window on the right). The room's
            // resting view decides, not the camera of the moment (StationLevel.RightOfRestView).
            chatOnLeft = level.RightOfRestView(index);
            chatWindow.EnableInClassList("chat-window--left", chatOnLeft);
            level.FocusVisitor(index);   // remake: the camera turns to them and zooms in a little
            var a = level.VisitorAgent(index);
            chat = new LoungeChat(Db, a, Station, smallTalkUsed);
            chat.Start();
            menu.PlayVoice(StoryAssets.Load()?.Voice(chat.VoiceName()));   // SpaceLounge::getSoundId
            root.AddToClassList("chat-open");
            var (plateName, plateRole) = LoungeChat.Plate(a);
            chatName.text = plateName.UiCaps();
            chatSub.text = plateRole.Length > 0 ? plateRole : T(406 + a.race);
            var eventOffer = GoF2Remake.Events.EventMissions.OfferOf(a);
            if (eventOffer?.character != null)
                Portrait.ShowCharacter(portrait, Modding.ModCharacters.Find(eventOffer.character), false);   // a mod's character as the client
            else if (eventOffer != null && eventOffer.face == null && eventOffer.speakerId >= 0)
                Portrait.ShowSpeaker(portrait, eventOffer.speakerId, eventOffer.speakerId == 0);   // a story character as the client
            else if (a.corny) Portrait.ShowSpeaker(portrait, Valkyrie.CornySpeaker, false);   // his story portrait (a mod's replacement too)
            else Portrait.Show(portrait, a.portrait, false);
            if (root.focusController?.focusedElement is VisualElement f) f.Blur();
            ShowChat();
        }

        public void CloseChat(bool focusRow = true)
        {
            if (chat == null) return;
            chat = null;
            level.FocusVisitor(-1);   // back to the room's view
            menu.PlayVoice(null);
            root.RemoveFromClassList("chat-open");
            RefreshMarks();
            if (focusRow && selected >= 0 && selected < rows.Count) menu.Focus(rows[selected]);
        }

        void ShowChat()
        {
            AlienText.Set(chatText, chat.Text, chat.Alien);
            chatScroll.scrollOffset = Vector2.zero;
            chatReveal.Begin(chat.Text, chat.Alien, speaker: chat.Agent?.name);
            choices.Clear();
            choiceButtons.Clear();
            foreach (var c in chat.Choices)
            {
                var choice = c;
                var b = new Button { text = LoungeChat.ChoiceLabel(chat.Agent, c) };
                b.AddToClassList("station-button");
                b.AddToClassList("chat-choice");
                b.AddToClassList("gof-semibold");
                // TouchButton colours: Okay green, No thanks red, a lone Okay white.
                if (!chat.SingleOkay && c == LoungeChat.Choice.Okay) b.AddToClassList("chat-choice--ok");
                if (c == LoungeChat.Choice.NoThanks) b.AddToClassList("chat-choice--no");
                b.RegisterCallback<PointerDownEvent>(_ => menu.PlayPush(), TrickleDown.TrickleDown);
                b.clicked += () => { menu.PlayRelease(); Choose(choice); };
                choices.Add(b);
                choiceButtons.Add(b);
            }
            choices.style.display = choiceButtons.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            menu.Focus(choiceButtons.Count > 0 && !chatReveal.Running ? choiceButtons[0] : chatClose);
        }

        void Choose(LoungeChat.Choice c)
        {
            if (chat == null) return;
            var outcome = chat.Choose(c);
            switch (outcome)
            {
                case LoungeChat.Outcome.Confirm:
                {
                    var current = chat;
                    void Deal() { current.Confirm(); if (current.BoughtShip) level.RefreshParkedShips(); AfterDeal(current); }
                    // Remake: "Okay." already is the choice; the confirmation only when it warns (LoungeChat.ConfirmWarning).
                    if (current.ConfirmWarning) menu.ShowDialog(current.ConfirmText, Deal);
                    else Deal();
                    return;
                }
                case LoungeChat.Outcome.ConfirmShip:
                {
                    // Remake (AgentOffer.SellShip, a mod's ship sold in the lounge): like the dealer's trade-in; "Okay." is the
                    // choice (#31), only with the Kaamo Club owned 327 asks "sell your old ship or keep it" (330 / 331); the
                    // turntable's ship swapped, toast 303.
                    var current = chat;
                    void Trade(bool keep, bool move = false, bool toKaamo = false)
                    {
                        string refusal = current.ConfirmShipTrade(keep, move, toKaamo);
                        if (refusal != null) { menu.ShowDialog(refusal, null, true); return; }
                        if (!toKaamo) level.ReplacePlayerShip(Session.ShipIndex);
                        if (keep || toKaamo) level.RefreshParkedShips();
                        menu.ShowToast(toKaamo
                            ? string.Format(KaamoClub.HomeIsValkyrie ? Localization.Extra("shipDeliveredValkyrie", "Your {0} was delivered to the Valkyrie.")
                                : Localization.Extra("shipDeliveredKaamo", "Your {0} was delivered to Kaamo."), ItemInfo.ShipName(current.Agent.sellShip))
                            : Localization.Get(303).Replace("#N", ItemInfo.ShipName(Session.ShipIndex)));
                        AfterDeal(current);
                    }
                    if (KaamoClub.HasStorage)
                    {
                        void Fly() => menu.ShowChoice(Localization.Get(327), Localization.Get(330), Localization.Get(331), () => Trade(false),
                            () => menu.AskMoveEquipment(move => Trade(true, move)), true);
                        if (!NetSession.Active)
                            menu.ShowChoice(string.Format(KaamoClub.HomeIsValkyrie ? Localization.Extra("shipDeliveryChoiceValkyrie", "Fly the new ship, or deliver it to the Valkyrie for {0} without trading your current ship?")
                                    : Localization.Extra("shipDeliveryChoice", "Fly the new ship, or deliver it to Kaamo for {0} without trading your current ship?"), ItemInfo.Credits(current.Agent.sellPrice)),
                                Localization.Extra("shipDeliveryFly", "Fly new ship"), KaamoClub.HomeIsValkyrie ? Localization.Extra("shipDeliveryValkyrie", "Buy to Valkyrie") : Localization.Extra("shipDeliveryKaamo", "Buy to Kaamo"),
                                Fly, () => Trade(false, false, true), true);
                        else Fly();
                    }
                    else Trade(false);
                    return;
                }
                case LoungeChat.Outcome.ShowMap:
                    if (chat.MapTarget >= 0) OpenMissionMap(chat.MapTarget);
                    else ShowGoods();
                    return;
                case LoungeChat.Outcome.Refused:
                    menu.ShowDialog(chat.RefusalText, null, true);   // the ChoiceWindow as a message
                    return;
                case LoungeChat.Outcome.Closed:
                {
                    int reveal = chat.RevealedSystem;
                    CloseChat();
                    if (reveal >= 0)
                    {
                        // Bought coordinates: the star map opens on the newly visible system (StarMap(false, 0, true, sys)).
                        var sys = Db.Systems.Find(s => s.index == reveal);
                        if (sys != null && sys.stations.Count > 0) OpenMissionMap(sys.stations[0], reveal);
                    }
                    return;
                }
            }
            int focused = choiceButtons.FindIndex(b => b == root.focusController?.focusedElement);
            ShowChat();
            if (focused >= 0 && focused < choiceButtons.Count) menu.Focus(choiceButtons[focused]);
        }

        void AfterDeal(LoungeChat done)
        {
            if (chat != done) return;
            ShowChat();
            menu.RefreshCredits();
            RefreshMarks();
        }

        /// <summary>"Let me see it" (offers 2, 3, 8, 9, 10): the goods' name, category and description.</summary>
        void ShowGoods()
        {
            var a = chat.Agent;
            // "Let me see it" (776): ListItemWindow::set(..., showPrice = false), the full-screen details.
            if ((a.offer == AgentOffer.ShipDealer || a.offer == AgentOffer.SellShip) && a.sellShip >= 0) { menu.InfoWindow?.ShowShip(Db, a.sellShip, 0, false); return; }
            if (a.offer == AgentOffer.Crew) { menu.InfoWindow?.ShowShip(Db, Crew.FromAgent(Db, a).ship, 0, false); return; }   // remake: the crew pilot's own ship
            int item = a.offer == AgentOffer.SellBlueprint ? LoungeChat.BlueprintProduct(a.sellBlueprint) : a.sellItem;
            int bpShip = Modding.ModBlueprints.ShipOf(item);   // remake mods: a ship blueprint shows its ship
            if (bpShip >= 0) { menu.InfoWindow?.ShowShip(Db, bpShip, 0, false); return; }
            var it = item >= 0 ? Db.Item(item) : null;
            if (it == null) { chatText.text = chat.Text; return; }
            menu.InfoWindow?.ShowItem(Db, item, level.Station != null ? level.Station.system : -1, false, 0);
        }

        /// <summary>StarMap(true, mission, ...): view only, centred on the target; with 'reveal' the coordinates' reveal
        /// animation of that system (StarMap(false, 0, true, sys)).</summary>
        void OpenMissionMap(int station, int reveal = -1)
        {
            root.AddToClassList("station-map-open");
            var map = StarMap.Open(Db, StarMapMode.Mission, false, _ =>
            {
                root.RemoveFromClassList("station-map-open");
                if (chat != null && choiceButtons.Count > 0) menu.Focus(choiceButtons[0]);
            }, -1, reveal >= 0 ? -1 : station, false, -1, reveal);
            if (map == null) root.RemoveFromClassList("station-map-open");
        }

        // ---- navigation -------------------------------------------------------------------------------------

        /// <summary>Focusable items for up / down: the choices (+ Back) in a chat, else the visitor rows.</summary>
        public VisualElement[] NavItems()
        {
            if (ChatOpen)
            {
                var l = new List<VisualElement>(choiceButtons);
                if (chatClose.resolvedStyle.display == DisplayStyle.Flex) l.Add(chatClose);
                return l.Count > 0 ? l.ToArray() : new VisualElement[] { chatClose };
            }
            return rows.ToArray();
        }

        public void FocusFirst()
        {
            if (ChatOpen) menu.Focus(choiceButtons.Count > 0 ? choiceButtons[0] : chatClose);
            else if (rows.Count > 0)
            {
                SetDrawer(true);   // Modified: asked for the keys and a controller only (StationMenu): the rows shown for them
                menu.Focus(rows[Mathf.Clamp(selected, 0, rows.Count - 1)]);
            }
        }
    }
}
