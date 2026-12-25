// FlightHudFrame.cs
// FlightHud: per frame, the helpers Update and LateUpdate call (part of the partial FlightHud; its fields are in FlightHud.cs).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public partial class FlightHud
    {
        /// <summary>A line on the HUD's message plate (single player's event notices, EventHost).</summary>
        public bool ShowMessage(string text) => miningView != null && miningView.ShowMessage(text);
        /// <summary>Globals::mouseCursorActivated: with the option on, the keyboard and mouse in use and the ship flyable, the
        /// cursor is captured and the mouse steers (ShipController.mouseSteering). In Original flight the mouse carries the
        /// crosshair (PlayerEgo+0x94, the centre + the offset; UpdateCrosshair) and the dot marks the nose, where the guns
        /// fire (+0xa0, which the original never draws); in Free flight too, but its guns follow the crosshair (EVERSPACE 2);
        /// in Chorus flight the dot is the virtual joystick's.</summary>
        void UpdateMouseSteering()
        {
            if (ship == null || level == null) return;
            // Remake: Android too, with a mouse connected (the lock is Android's pointer capture); without one a keyboard
            // steers alone at its own sensitivity.
            bool cursor = Settings.MouseSteering && Mouse.current != null && InputMode.Current == InputKind.KeyboardMouse && !Vr.VrMode.Enabled
                      && !pauseMenu.IsOpen && !(nav != null && nav.MenuOpen) && !StarMap.IsOpen && !storyDialogue.IsOpen
                      && !level.Cutscene && level.LaunchCameraOver && Time.timeScale > 0f && (health == null || !health.Dead)
                      // the Liberator too: the mouse steers it (it was off); docked at an object only the turret view (it aims the
                      // turret; the cursor is free for the HUD otherwise)
                      // (#132: the approach to the docking point is an ordinary autopilot leg: the cursor stays locked, it showed
                      // the OS pointer on that leg)
                      && (level.Docking == null || !level.Docking.Busy || level.Docking.State == ObjectDocking.Phase.Approach
                          || PlayerTurret.ViewActive(ship.gameObject))
                      && !GoF2Remake.Multiplayer.NetChat.Typing   // multiplayer: the cursor free for the chat
                      && !MultiplayerWindow.IsOpenAny;            // and for the multiplayer window
            // PlayerEgo::right etc. forward to the MiningGame while drilling (0xacd48): the mouse steers the drill then (the PC
            // version's mining); approaching and landing it does nothing, the cursor stays locked.
            bool idle = mining == null || mining.State == Mining.Phase.Idle;
            // Free look keeps the cursor captured: the mouse orbits the camera instead of steering (FreeLookCamera.mouseLook).
            bool freeLook = level.FreeLook != null && level.FreeLook.FreeLookActive;
            if (level.FreeLook != null) level.FreeLook.mouseLook = cursor && freeLook;
            bool on = cursor && idle && !freeLook;
            ship.mouseSteering = on;
            if (mining != null) mining.mouseDrill = cursor && mining.State == Mining.Phase.Mining;
            var wantLock = cursor ? CursorLockMode.Locked : CursorLockMode.None;
            if (UnityEngine.Cursor.lockState != wantLock) UnityEngine.Cursor.lockState = wantLock;
            // Captured: hidden. Free: shown unless a controller is in use or a cutscene with nothing on screen to point at plays
            // (InputMode.ApplyCutsceneCursor). Set once a frame: shown here and hidden there again, it flickered in cutscenes.
            if (cursor) { if (UnityEngine.Cursor.visible) UnityEngine.Cursor.visible = false; }
            else InputMode.ApplyCutsceneCursor(
                (level.Cutscene || !level.LaunchCameraOver || (nav != null && nav.Jumping) || (jump != null && jump.Cinematic))
                && !pauseMenu.IsOpen && !StarMap.IsOpen && !storyDialogue.IsOpen && !GoF2Remake.Events.EventScreen.QuestionOpen
                && !(dockedMenu != null && dockedMenu.IsOpen) && !(carrierShop != null && carrierShop.IsOpen)
                && !GoF2Remake.Multiplayer.NetChat.Typing && !MultiplayerWindow.IsOpenAny);
            if (mouseReticle != null && mouseReticle.parent == null) mouseReticle = null;   // a UI reload rebuilt the tree
            if (mouseReticle == null && safeArea != null)
            {
                mouseReticle = new VisualElement { pickingMode = PickingMode.Ignore, usageHints = UsageHints.DynamicTransform };
                mouseReticle.AddToClassList("mouse-reticle");
                mouseReticle.style.left = 0f;   // moved by its translate: left / top ran the layout every frame
                mouseReticle.style.top = 0f;
                safeArea.Add(mouseReticle);
            }
            if (mouseReticle == null) return;
            mouseReticle.EnableInClassList("mouse-reticle--nose", ship.MouseCrosshairActive);
            UpdateStickRing(on && ship.Model.FreeFlight, ship.MouseOffset.magnitude / Mathf.Max(1f, Screen.height * ShipController.StickRadius));
            if (ship.MouseCrosshairActive) return;   // the dot is the nose's (UpdateNoseDot)
            // Only once the mouse steers away from the centre (beyond ~4 % of the half screen height and the dead zone).
            bool show = on && !ship.MouseInDeadzone && ship.MouseOffset.magnitude > Screen.height * 0.02f;
            mouseReticle.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (!show || root.panel == null) return;
            var centre = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f) + ship.MouseOffset;
            PlaceMouseReticle(RuntimePanelUtils.ScreenToPanel(root.panel, new Vector2(centre.x, Screen.height - centre.y)));
        }
        void PlaceMouseReticle(Vector2 p)
        {
            var parent = mouseReticle.parent.worldBound;
            mouseReticle.style.translate = new Translate(p.x - parent.x, p.y - parent.y);
        }
        /// <summary>Remake: while the mouse carries the crosshair a dot shows where the ship points, once the
        /// two are apart (~2 % of the screen height); the original draws only the crosshair.</summary>
        void UpdateNoseDot(Camera cam, bool on, Vector3 nose, Vector3 aim)
        {
            if (!on || mouseReticle == null || mouseReticle.panel == null) return;
            Vector3 n = cam.WorldToScreenPoint(nose), a = cam.WorldToScreenPoint(aim);
            bool show = n.z > 0f && ((Vector2)(n - a)).magnitude > Screen.height * 0.02f;
            mouseReticle.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            if (show) PlaceMouseReticle(RuntimePanelUtils.CameraTransformWorldToPanel(mouseReticle.panel, nose, cam));
        }
        /// <summary>Free flight's mouse: a faint circle round the centre, the virtual joystick's reach
        /// (ShipController.StickRadius); it fades in as the aim dot nears it ('reach': the dot's offset of the radius, from
        /// StickRingFrom, fully shown at StickRingFull) and out again as it comes back (always shown it looked like a second
        /// radar ellipse; shown for any steering it came up for every small correction, players' feedback).</summary>
        void UpdateStickRing(bool mode, float reach)
        {
            float target = mode ? Mathf.InverseLerp(StickRingFrom, StickRingFull, reach) : 0f;
            float ms = Time.unscaledDeltaTime * 1000f;
            stickRingShown = Mathf.MoveTowards(stickRingShown, target, ms / (target > stickRingShown ? StickRingFadeInMs : StickRingFadeOutMs));
            if (!mode) stickRingShown = 0f;
            bool show = stickRingShown > 0f;
            if (stickRing != null && stickRing.parent == null) stickRing = null;   // a UI reload rebuilt the tree
            if (stickRing == null && safeArea != null)
            {
                stickRing = new VisualElement { pickingMode = PickingMode.Ignore };
                stickRing.AddToClassList("mouse-stick");
                safeArea.Insert(0, stickRing);
            }
            if (stickRing == null) return;
            stickRing.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
            stickRing.style.opacity = stickRingShown;
            if (!show || root.panel == null) return;
            var c = new Vector2(Screen.width * 0.5f, Screen.height * 0.5f);
            var p0 = RuntimePanelUtils.ScreenToPanel(root.panel, c);
            var p1 = RuntimePanelUtils.ScreenToPanel(root.panel, c + new Vector2(Screen.height * ShipController.StickRadius, 0f));
            float r = Mathf.Abs(p1.x - p0.x);
            var parent = stickRing.parent.worldBound;
            stickRing.style.left = p0.x - parent.x - r;
            stickRing.style.top = p0.y - parent.y - r;
            stickRing.style.width = 2f * r;
            stickRing.style.height = 2f * r;
            stickRing.style.borderTopLeftRadius = stickRing.style.borderTopRightRadius =
                stickRing.style.borderBottomLeftRadius = stickRing.style.borderBottomRightRadius = r;
        }
        /// <summary>View aim (FlightStyles.ViewAim, ShipController.ViewAimActive): a light blue circle fixed in the middle of
        /// the screen (the user's choice): the camera looks along the aim (ChaseCamera.PlaceViewAim, the
        /// turret view's follow, the cockpit), so the middle is where the mouse points; the ship's (or the turret's) crosshair
        /// comes to it.</summary>
        void UpdateViewAim()
        {
            if (viewAimRing != null && viewAimRing.parent == null) viewAimRing = null;   // a UI reload rebuilt the tree
            if (viewAimRing == null && crosshair != null && crosshair.parent != null)
            {
                viewAimRing = new VisualElement { pickingMode = PickingMode.Ignore };
                viewAimRing.AddToClassList("view-aim");
                viewAimRing.AddToClassList("mouse-aim-reticle");
                var inner = new VisualElement { pickingMode = PickingMode.Ignore };
                inner.AddToClassList("view-aim__inner");
                viewAimRing.Add(inner);
                crosshair.parent.Insert(crosshair.parent.IndexOf(crosshair), viewAimRing);
            }
            if (viewAimRing == null) return;
            bool on = ship != null && ship.ViewAimActive && (ship.MouseAimActive || ship.ViewAimStyle)
                && (nav == null || !nav.Autopilot) && viewAimRing.panel != null;
            viewAimRing.style.display = on ? DisplayStyle.Flex : DisplayStyle.None;
            viewAimRing.EnableInClassList("reticle-high-contrast", Settings.ReticleHighContrast);
            // Reticle colour: the stylesheet's (and its high-contrast class's) for the default, else the picked one.
            var ringColor = Settings.ReticleColor == 0 ? new StyleColor(StyleKeyword.Null)
                : new StyleColor(Vr.VrAimReticle.ReticleColor(Settings.ReticleColor, Settings.ReticleHighContrast));
            viewAimRing.style.borderTopColor = ringColor; viewAimRing.style.borderBottomColor = ringColor;
            viewAimRing.style.borderLeftColor = ringColor; viewAimRing.style.borderRightColor = ringColor;
            var innerRing = viewAimRing.Q<VisualElement>(className: "view-aim__inner");
            if (innerRing != null)
            {
                var c = Vr.VrAimReticle.ReticleColor(Settings.ReticleColor, Settings.ReticleHighContrast);
                innerRing.style.backgroundColor = Settings.ReticleColor == 0 ? new StyleColor(StyleKeyword.Null) : new StyleColor(new Color(c.r, c.g, c.b, 0.35f));
            }
            float scale = Settings.ReticleSizePercent * 0.01f;
            viewAimRing.style.width = 96f * scale;
            viewAimRing.style.height = 96f * scale;
            viewAimRing.style.marginLeft = -48f * scale;
            viewAimRing.style.marginTop = -48f * scale;
            if (!on) return;
            // The middle of the screen, where the camera looks along the aim; ES2's free-flight camera follows the ship's
            // nose instead (ChaseCamera.Es2Mode), so there the aimed point is projected: the one the nose and the guns turn
            // to (a point 100 m from the ship along the aim sat a few degrees under it).
            var cam = Camera.main;
            var chase = cam != null ? cam.GetComponent<ChaseCamera>() : null;
            // The panel's y runs down the screen: projected without the flip the reticle went down as the aim went up.
            var p = RuntimePanelUtils.ScreenToPanel(viewAimRing.panel, new Vector2(Screen.width * 0.5f, Screen.height * 0.5f));
            if (chase != null && chase.Es2Mode)
            {
                var aimed = ship.ViewAimPoint(cam, ChaseCamera.AimOrigin(ship.transform));
                if (cam.WorldToScreenPoint(aimed).z > 0f) p = RuntimePanelUtils.CameraTransformWorldToPanel(viewAimRing.panel, aimed, cam);
            }
            var parent = viewAimRing.parent.worldBound;
            viewAimRing.style.left = p.x - parent.x;   // unchanged values cost no layout
            viewAimRing.style.top = p.y - parent.y;
            // Mouse aim locks what the reticle is on, so the lock ring goes there (UpdateCrosshair put it on the nose).
            if (ship.MouseAimActive && lockRingElement != null && lockRingElement.parent != null)
            {
                var ring = lockRingElement.parent.worldBound;
                lockRingElement.style.translate = new Translate(p.x - ring.x, p.y - ring.y);
            }
        }
        /// <summary>Layout::drawFade: the campaign level's full-screen fade.</summary>
        void UpdateFade()
        {
            var c = level != null ? level.Campaign : null;
            float a = c != null ? c.FadeAlpha : 0f;
            screenFade.style.opacity = a;
            // Remake (phone GPU cost): out of the tree's drawing while clear; a full-screen quad at opacity 0 still cost fill.
            screenFade.style.display = a > 0f ? DisplayStyle.Flex : DisplayStyle.None;
            if (c != null && a > 0f) screenFade.style.backgroundColor = c.FadeColor;
        }
        /// <summary>Radio::draw: the campaign level's current radio line (portrait, name, text; its voice once).</summary>
        void UpdateRadio()
        {
            radioReveal.Tick(Time.unscaledDeltaTime * 1000f);   // the animated dialogue option
            var radio = level != null && level.Campaign != null ? level.Campaign.Radio : null;
            var line = radio?.Visible;
            int index = radio != null ? radio.VisibleIndex : -1;
            // Generic chatter (Level::createRadioMessage) in the same box while the level's own radio is quiet.
            var chatter = line == null && level != null && level.Traffic != null ? level.Traffic.ChatterVisible : null;
            if (chatter != null)
            {
                radioBox.EnableInClassList("radio--shown", true);
                if (chatter == shownChatter) return;
                shownChatter = chatter;
                radioShown = -1;
                radioSpeaker.text = chatter.speaker.UiCaps();
                bool chatterAlien = chatter.portrait == null && chatter.character == null && StoryTable.UsesAlienFont(chatter.speakerId);
                AlienText.Set(radioText, chatter.text, chatterAlien);
                if (chatter.character != null) Portrait.ShowCharacter(radioPortrait, Modding.ModCharacters.Find(chatter.character), false);
                else if (chatter.portrait != null) Portrait.Show(radioPortrait, chatter.portrait, false);
                else Portrait.ShowSpeaker(radioPortrait, chatter.speakerId, false);
                var voiceClip = StoryAssets.Load()?.Voice(chatter.voice);
                if (voiceClip != null) level.Traffic.HoldChatter(voiceClip.length * 1000f + 500f);
                if (chatter.portrait == null && StoryTable.IsNarration(chatter.speakerId)) radioReveal.Clear();
                else radioReveal.Begin(chatter.text, chatterAlien, voiceClip);
                if (voiceClip != null && voiceSource != null) { voiceSource.clip = GoF2Remake.Modding.ModSounds.Get(voiceClip); voiceSource.volume = Settings.VoiceVolume; voiceSource.Play(); }
                else if (chatter.hiss && voiceSource != null) { voiceSource.clip = RadioHiss.Clip; voiceSource.volume = Settings.VoiceVolume * 0.7f; voiceSource.Play(); }   // remake (Data.Crew)
                return;
            }
            shownChatter = null;
            radioBox.EnableInClassList("radio--shown", line != null);
            if (line == null || index == radioShown) { if (line == null) radioShown = -1; return; }
            radioShown = index;
            radioSpeaker.text = StoryTable.SpeakerName(line.speaker).UiCaps();
            string lineText = Localization.Get(line.text);
            bool lineAlien = StoryTable.UsesAlienFont(line.speaker);
            AlienText.Set(radioText, lineText, lineAlien);
            // Radio::update: images 21 and 63+ are no story face but a random one of a race (ImageFactory::createChar(male,
            // race): 0x40 Terran, 0x41 Nivelian, 0x15 Midorian, else Vossk), named 1597 + image ("Vossk", ...).
            if (line.speaker == 0x15 || (line.speaker >= 0x3f && line.speaker < 10000))
                Portrait.Show(radioPortrait, AgentGenerator.CreatePortrait(true, line.speaker == 0x40 ? 0 : line.speaker == 0x41 ? 2 : line.speaker == 0x15 ? 3 : 1), false);
            else Portrait.ShowSpeaker(radioPortrait, line.speaker, false);
            var clip = StoryAssets.Load()?.Voice(line.voice);
            if (clip != null) radio.HoldFor(clip.length * 1000f + 500f);
            if (StoryTable.IsNarration(line.speaker)) radioReveal.Clear();
            else radioReveal.Begin(lineText, lineAlien, clip);
            if (clip != null && voiceSource != null) { voiceSource.clip = GoF2Remake.Modding.ModSounds.Get(clip); voiceSource.volume = Settings.VoiceVolume; voiceSource.Play(); }
        }
        /// <summary>The action prompt sits under the radio box while a radio line shows (remake layout: both are centred at
        /// the top; the box's height depends on its lines, so it is measured).</summary>
        void PlaceDockPrompt()
        {
            if (!radioBox.ClassListContains("radio--shown") || dockPrompt.parent == null)
            {
                dockPrompt.style.top = StyleKeyword.Null;
                return;
            }
            var r = radioBox.worldBound;
            if (float.IsNaN(r.yMax) || r.height <= 0f) return;
            float y = dockPrompt.parent.WorldToLocal(new Vector2(r.center.x, r.yMax)).y + 12f;
            dockPrompt.style.top = Mathf.Max(120f, y);
        }
        /// <summary>The autopilot button (HUD key 0x40, MGame::OnTouchEnd): turns the autopilot off, cancels an asteroid
        /// approach, or opens / closes the autopilot menu.</summary>
        void OnAutopilotButton()
        {
            if (nav == null) return;
            if (nav.MenuOpen) CloseAutopilotMenu();
            else if (nav.Autopilot) nav.Interact();
            else if (mining != null && mining.State == Mining.Phase.Approaching) mining.Interact();
            else if (nav.CanOpenMenu) OpenAutopilotMenu();
        }
        /// <summary>The quick menu button (HUD key 4, MGame::OnTouchEnd; the PC version's E "Actions"): opens / closes the
        /// action menu, on the autopilot too.</summary>
        void OnActionsButton()
        {
            if (nav == null) return;
            if (nav.MenuOpen) CloseAutopilotMenu();
            else if (nav.CanOpenActions && HasActionsEntries) OpenAutopilotMenu(true);
        }
    }
}
