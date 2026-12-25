// FlightHudGameOver.cs
// FlightHud: game over (MGame's game-over state) and the button sounds (part of the partial FlightHud; its fields are in FlightHud.cs).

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
        int secureRespawnStation = -1;
        bool protectedDeath;

        bool IsProtectedDeath()
        {
            if (!Modding.ModPvpPiracy.Enabled || GoF2Remake.Events.EventRespawn.Active ||
                level == null || level.Challenge != null || Modding.ModBuilder.TestFlying || Modding.ModBuilder.PlayTesting) return false;
            var system = level.Database?.Systems?.Find(s => s != null && s.index == level.Layout.systemIndex);
            bool pirate = GoF2Remake.Multiplayer.NetGame.Active && GoF2Remake.Multiplayer.NetPlayer.Local?.IsPirate == true;
            return !pirate && GalaxyMap.SecurityOf(system) >= 3;
        }

        int SecureRespawnStation()
        {
            if (!protectedDeath || GoF2Remake.Multiplayer.NetGame.Active) return -1;
            var db = level.Database;
            int last = Session.LastDockedStation;
            if (db.Stations.Exists(s => s != null && s.index == last)) return last;
            if (level.Layout.hasStation && level.StationInfo != null) return level.StationInfo.index;
            return GalaxyMap.FallbackStation(db, level.Layout.systemIndex);
        }

        void OnGameOver()
        {
            if (GoF2Remake.Multiplayer.NetArenaClient.InMatch) return;   // an arena match respawns the ship instead
            protectedDeath = IsProtectedDeath();
            secureRespawnStation = SecureRespawnStation();
            // Keep the protected progress even if the player closes the game before tapping the respawn prompt.
            if (secureRespawnStation >= 0) SaveGame.SaveProtectedDeath(secureRespawnStation);
            gameOverMs = 0f;
            gameOver.AddToClassList("game-over--shown");
            // Remake (hardcore): the run's saves go at once (closing the game now can't keep them), Tap leaves to the menu.
            if (secureRespawnStation < 0 && Session.Hardcore && !GoF2Remake.Multiplayer.NetGame.Active && !GoF2Remake.Events.EventRespawn.Active)
            {
                SaveGame.DeleteRun(Session.RunId);
                hardcoreDead = true;
                gameOverText.text = Localization.Extra("hardcoreDead", "Hardcore: your pilot is lost and the saves are deleted. Tap for the main menu.");
                return;
            }
            if (level != null && level.Challenge != null)   // the Supernova Challenge: the round's end asks "Play again?" (ChallengeOrbit)
            {
                gameOverText.text = "";
                return;
            }
            if (Modding.ModBuilder.TestFlying || Modding.ModBuilder.PlayTesting)   // a Mod Builder test flight / play test: back to the builder
            {
                gameOverText.text = Localization.Extra("mbTestDead", "Tap to return to the Mod Builder.");
                return;
            }
            gameOverText.text = secureRespawnStation >= 0
                ? Localization.Extra("secureRespawn", "Tap to respawn at the station without losing progress.")
                : GoF2Remake.Events.EventRespawn.Active || GoF2Remake.Multiplayer.NetCoop.RespawnsInSpace
                ? Localization.Extra("mpRespawnEvent", "Respawning in space...")      // an event's respawn point, a co-op guest beside the leader
                : GoF2Remake.Multiplayer.NetGame.Active
                ? Localization.Extra("mpRespawn", "Tap to respawn at the station.")   // multiplayer: no saves, docked again
                : Localization.Get(Session.HasAutosave ? 196 : 199);
        }
        /// <summary>Overlay fades in after 3000 ms over 4000 ms, then the blinking "Tap to load last savegame.".</summary>
        void UpdateGameOver()
        {
            if (gameOverMs < 0f) return;
            gameOverMs += Time.unscaledDeltaTime * 1000f;
            gameOver.EnableInClassList("game-over--dim", gameOverMs > 3000f);
            bool ready = gameOverMs > 7000f;
            // The original blinks "Tap to load last savegame." every 500 ms; the remake keeps it on (it fades in once).
            gameOverText.EnableInClassList("game-over-text--shown", ready);
            if (ready && ((GoF2Remake.Multiplayer.NetChat.Keys != null && GoF2Remake.Multiplayer.NetChat.Keys.anyKey.wasPressedThisFrame)
                          || (Gamepad.current != null && (Gamepad.current.buttonSouth.wasPressedThisFrame || Gamepad.current.startButton.wasPressedThisFrame))))
                LoadLastSave();
        }
        /// <summary>GameRecord::load(last save) -> the station; no save -> the main menu.</summary>
        void LoadLastSave()
        {
            if (gameOverMs < 7000f) return;
            gameOverMs = -1f;
            if (hardcoreDead) { BackToMenu(); return; }   // hardcore: nothing to load
            if (level != null && level.Challenge != null) { gameOverMs = 7000f; return; }   // the challenge's question answers it
            if (Modding.ModBuilder.TestFlying) { Modding.ModBuilder.EndTestFlight(false); return; }
            if (Modding.ModBuilder.PlayTesting) { ModBuilderPlay.End(); return; }
            // Multiplayer: back at the station last docked at (like single player's auto-save), repaired (docking repairs),
            // everything else kept. Not the faction's home any more: dying was a free trip home.
            if (GoF2Remake.Multiplayer.NetGame.Active)
            {
                int docked = Session.LastDockedStation;
                if (GoF2Remake.Multiplayer.NetState.Instance?.ProfilesOn == true && GoF2Remake.Multiplayer.NetPlayer.Local != null)
                {
                    gameOverMs = 7000f; // keep the prompt retryable until the server approves
                    GoF2Remake.Multiplayer.NetPlayer.Local.RequestDeathRespawnRpc();
                    return;
                }
                if (docked >= 0 && docked < GoF2Remake.Multiplayer.NetGame.Db.Stations.Count) Session.StationIndex = docked;
                Session.DockedFromSpace = false;
                Session.SkipRespawnDockingFine = protectedDeath;
                SceneManager.LoadScene("Station");
                return;
            }
            if (secureRespawnStation >= 0 && Application.CanStreamedLevelBeLoaded("Station"))
            {
                Session.StationIndex = secureRespawnStation;
                Session.DockedFromSpace = false;
                Session.SkipRespawnDockingFine = true; // still autosave this respawn, unlike loading a save
                SceneManager.LoadScene("Station");
                return;
            }
            if (level != null && Story.Index == 158 && level.Campaign != null && level.Campaign.BuiltIndex == 158) { level.LoadLastSave(); return; }   // 0x9e: the duel again (SpaceLevel.LoadLastSave)
            if (Session.LoadAutosave() && Application.CanStreamedLevelBeLoaded("Station")) SceneManager.LoadScene("Station");
            else BackToMenu();
        }
        /// <summary>Hud::drawOrbitInformation during the arrival camera after a gate / Khador jump.</summary>
        void UpdateOrbitInfo()
        {
            bool show = level != null && level.OrbitInfoVisible;
            orbitInfo.EnableInClassList("orbit-info--shown", show);
            root.EnableInClassList("hud-orbit-info", show);   // it takes the speed panel's corner
            if (!show || orbitInfoFilled) return;
            orbitInfoFilled = true;
            var st = level.StationInfo;
            int system = level.Layout.systemIndex, race = level.Layout.raceId;
            bool owned = GalaxyMap.HasOwner(system) && race >= 0 && race <= 3;
            var logo = orbitInfo.Q("orbitLogo");
            var tex = owned ? GoF2Remake.Data.OriginalTextures.Image($"GoF2Hud/logo_{race}") : null;
            logo.style.display = tex != null ? DisplayStyle.Flex : DisplayStyle.None;
            if (tex != null) { logo.style.backgroundImage = new StyleBackground(tex); logo.style.width = tex.width; logo.style.height = tex.height; }
            orbitInfo.Q<Label>("orbitStation").text = GameNames.Station(st);
            orbitInfo.Q<Label>("orbitSystem").text = st == null ? "" : $"{st.systemName} {Localization.Get(137)}";
            string holder = st == null ? "" : GoF2Remake.Multiplayer.NetFactionsClient.OwnerText(st.index);   // a faction's station (NetFactions)
            if (holder.Length > 0) orbitInfo.Q<Label>("orbitSystem").text += $"  ·  {holder}";
            int sec = Mathf.Clamp(GalaxyMap.SecurityOf(level.Database.Systems.Find(s => s.index == system)), 0, 3);
            var secLabel = orbitInfo.Q<Label>("orbitSecurity");
            secLabel.text = Localization.Get(402 + sec);
            secLabel.style.color = (Color)GalaxyMap.SecurityColours[sec];
        }
        /// <summary>The action prompt: mining (mine / abort / stop) when it has something to do, else dock.</summary>
        /// <summary>Remake (#24): inside the docking range Dock beats a lock on the station (its autopilot) or on a planet
        /// behind it (a planet jump): pressing the action after the Dock prompt showed flew the ship off in a planet jump
        /// whenever the lock completed meanwhile, which looked like a launch.</summary>
        bool DockBeforeLock => level != null && level.CanDock && nav != null && !nav.Autopilot && nav.Locked != null
                               && (nav.Locked.kind == Navigation.Kind.Planet || nav.Locked.kind == Navigation.Kind.Station);
        /// <summary>The action's press came from Enter (its second default key).</summary>
        static bool ActionByEnter() =>
            GameControls.Action.activeControl is UnityEngine.InputSystem.Controls.KeyControl k
            && (k.keyCode == UnityEngine.InputSystem.Key.Enter || k.keyCode == UnityEngine.InputSystem.Key.NumpadEnter);
        void Interact()
        {
            if (docking != null && docking.PromptText != null) docking.Interact();
            else if (DockBeforeLock) Dock();
            else if (nav != null && nav.PromptText != null) nav.Interact();
            else if (mining != null && mining.PromptText != null) mining.Interact();
            else if (GoF2Remake.World.LootContainer.InReach(ship != null ? ship.transform : null) is GoF2Remake.World.LootContainer c) c.Open();
            else if (GoF2Remake.World.CarryPuzzle.Act(ship != null ? ship.transform : null)) { }
            else if (GoF2Remake.World.ShipInNeed.Act(ship != null ? ship.transform : null)) { }
            else Dock();
        }
        /// <summary>The panel's pixel size: the screen, or the target texture when rendering offscreen (tests).</summary>
        Vector2Int ScreenSize()
        {
            var rt = runtimePanel != null ? runtimePanel.targetTexture : null;
            return rt != null ? new Vector2Int(rt.width, rt.height) : new Vector2Int(Screen.width, Screen.height);
        }
        /// <summary>The crosshair's centre in its parent's units (the safe area) as UpdateCrosshair last placed it: the touch
        /// gauge and the lock rings follow it (its style.left / top stay 0, the translate carries it).</summary>
        internal Vector2 CrosshairPos { get; private set; }
        void UpdateCrosshair()
        {
            var cam = Camera.main;
            if (cam == null || crosshair.panel == null) return;
            // Hud::draw at crosshairPos: in the turret view (PlayerEgo::setTurretMode) where the turret's gun points, the
            // plasma collectors with their own crosshair (0x1f5e, GoF2Hud/plasma_crosshair_idle; 0x1f5d plasma_crosshair while
            // plasma is in range); else the ship's nose.
            var viewTurret = level != null ? level.Turret : null;
            bool turretView = viewTurret != null && viewTurret.InTurretView;
            var hull = level?.Database?.Ship(Session.ShipIndex);
            var freeLook = level?.FreeLook;
            bool centered = !turretView && freeLook != null && freeLook.FreeLookActive
                && Modding.ModShipView.FreeLookTargeting(hull, Settings.RemakeFreeLook);
            var offset = Modding.ModShipView.CrosshairOffset(hull, freeLook != null && freeLook.FirstPersonActive);
            var aim = turretView ? viewTurret.GunPosition + viewTurret.AimForward * CrosshairDistanceMeters
                : centered ? cam.ViewportToWorldPoint(new Vector3(.5f, .5f, Mathf.Max(1f, cam.nearClipPlane + 1f)))
                : CombatRadar.ShipCrosshairWorldPoint(ship.transform, offset);
            // PlayerEgo::draw: with the mouse steering the crosshair is where the mouse is; the dot marks the nose instead.
            var nose = aim;
            bool mouseCrosshair = !turretView && !centered && ship.MouseCrosshairActive;
            if (mouseCrosshair) aim = ship.CrosshairWorldPoint(cam, nose);
            UpdateNoseDot(cam, mouseCrosshair, nose, aim);
            bool collector = turretView && viewTurret.IsCollector;
            crosshair.EnableInClassList("crosshair--plasma", collector);
            // PlayerEgo::draw: 0x1f5d while Radar::isPlasmaInRange, else 0x1f5e (#78: the remake showed 0x1f5d all the time).
            crosshair.EnableInClassList("crosshair--plasma-in", collector && level.GasClouds != null && level.GasClouds.PlasmaInRange);
            bool visible = Vector3.Dot(aim - cam.transform.position, cam.transform.forward) > 0f;
            crosshair.EnableInClassList("crosshair--hidden", !visible);
            // PlayerEgo::draw 0xae4d0: on the autopilot (+0x158, setAutoPilot) only the throttle is drawn, no crosshair,
            // except in the turret view (#85: the remake kept it). Transparent, not hidden: the throttle gauge and the lock
            // rings still take its place.
            // Modified: the docking's approach is the autopilot too (PlayerEgo::approachDockingPoint flies it; the autopilot
            // menu's docking targets start it without Navigation's autopilot): a player's report, the crosshair stayed.
            bool approach = docking != null && docking.State == ObjectDocking.Phase.Approach;
            crosshair.EnableInClassList("crosshair--autopilot", ((nav != null && nav.Autopilot) || approach) && !turretView);
            if (!visible) { UpdateViewAim(); return; }
            var p = RuntimePanelUtils.CameraTransformWorldToPanel(crosshair.panel, aim, cam);
            var parent = crosshair.parent.worldBound;
            CrosshairPos = new Vector2(p.x - parent.x, p.y - parent.y);
            // By the translate on left / top 0 (left / top ran the panel's layout every frame); the lock ring rides along.
            // Equal left / top writes are skipped by UI Toolkit, so these cost no layout after the first.
            var at = new Translate(CrosshairPos.x, CrosshairPos.y);
            crosshair.style.left = 0f;
            crosshair.style.top = 0f;
            crosshair.style.translate = at;
            lockRingElement.style.left = 0f;
            lockRingElement.style.top = 0f;
            lockRingElement.style.translate = at;
            UpdateViewAim();   // after the ring's place on the nose: mouse aim moves it to the reticle
            if (hitFlashMs > 0f) hitFlashMs -= Time.deltaTime * 1000f;
            crosshair.EnableInClassList("crosshair--hit", hitFlashMs > 0f);
        }
        void UpdateLayout()
        {
            lastScreen = ScreenSize();
            lastSafeArea = Screen.safeArea;
            lastLayout = UiLayout.Revision;
            bool offscreen = runtimePanel != null && runtimePanel.targetTexture != null;
            float w = Mathf.Max(1, lastScreen.x), h = Mathf.Max(1, lastScreen.y);
            var layout = UiLayout.Configure(runtimePanel, root, w, h);   // docs/UI-DESIGN.md "Scaling"
            // The radar ellipse (657 x 491 units) is drawn for a 1080-unit-high panel: shrunk with a shorter one (a phone's,
            // a larger interface size) so its top and bottom dots stay on screen (2026-10-16, players' report at 900).
            RadarScale = Mathf.Min(1f, layout.panel.y / UiLayout.RefHeight);
            var radar = root.Q("radarEllipse");   // a 0 x 0 box at the centre: scaled around it
            if (radar != null) radar.style.scale = new Scale(new Vector3(RadarScale, RadarScale, 1f));
            ApplySafeArea(w, h, offscreen);
            ApplyFoldAware(w, h, offscreen);
            hudLook = -1;   // again on the next frame (a rebuilt layout)
        }
        void ApplyFoldAware(float w, float h, bool offscreen)
        {
            root.EnableInClassList("fold-vertical", false);
            root.EnableInClassList("fold-horizontal", false);
            if (offscreen || !Settings.FoldAwareLayout) return;
            var state = DuoPosture.Current;
            if (state.HasDivision) root.EnableInClassList(state.HorizontalCrease ? "fold-horizontal" : "fold-vertical", true);
        }
        /// <summary>Options > Gameplay "HUD size" / "HUD opacity" (docs/UI-DESIGN.md "HUD"), applied when they change.</summary>
        void ApplyHudLook()
        {
            int key = (Settings.HudScalePercent * 1000 + Settings.HudOpacityPercent) * 1000 + Settings.HintScalePercent;
            if (key == hudLook || root == null) return;
            hudLook = key;
            float s = Settings.HudScalePercent / 100f, a = Settings.HudOpacityPercent / 100f;
            // the hint row also at Options > Gameplay "Button hint size" (#171)
            float hints = s * Settings.HintScalePercent / 100f;
            foreach (var (cls, x, y) in HudScaled)
                root.Query(className: cls).ForEach(e => InputGlyph.ScaleHints(e, new Vector2(x, y), cls == "hints" ? hints : s));
            foreach (var cls in HudFaded) root.Query(className: cls).ForEach(e => e.style.opacity = a);
        }
        /// <summary>Device safe-area insets (the notch / Dynamic Island, the home indicator, cutouts), see SafeArea.</summary>
        void ApplySafeArea(float w, float h, bool offscreen) =>
            SafeArea.Apply(root, safeArea, w, h, offscreen, SafeArea.Mode.Position, px =>
                Debug.Log($"FlightHud: screen {w}x{h}, safe area {Screen.safeArea} -> insets {px} (l r t b), panel {root.layout.size}, input {InputMode.Current}"));
        void Dock()
        {
            if (level != null && level.CanDock) level.Dock(true);
        }
        void OpenPause()
        {
            if (level == null || level.DockedInOrbit || pauseMenu.IsOpen || (health != null && health.Dead) || StarMap.IsOpen || storyDialogue.IsOpen) return;
            if (nav != null && nav.MenuOpen) CloseAutopilotMenu();
            touch?.ReleaseAll();
            ship?.SetSteer(Vector2.zero); ship?.SetTouchFree(Vector2.zero, 0f, false);
            weapons?.SetPrimaryHeld(false);
            pauseMenu.Open(level);
        }
        void BackToMenu()
        {
            GoF2Remake.Multiplayer.NetGame.Shutdown();   // leaving a multiplayer session
            if (Application.CanStreamedLevelBeLoaded(menuScene)) SceneManager.LoadScene(menuScene);
        }
        void PlayButton(bool push)
        {
            if (push && pressFrame == Time.frameCount) return;
            if (!push)
            {
                if (releaseFrame == Time.frameCount) return;
                releaseFrame = Time.frameCount;
            }
            var audio = CombatAudio.Load();
            PlayUi(audio == null ? null : push ? audio.buttonPush : audio.buttonRelease);
        }
        void PlayUi(AudioClip clip) => PlayUi(clip, 1f);
        void PlayUi(AudioClip clip, float volume)
        {
            if (clip == null) return;
            if (uiSource == null)
            {
                uiSource = gameObject.AddComponent<AudioSource>();
                uiSource.playOnAwake = false;
                uiSource.spatialBlend = 0f;
                uiSource.ignoreListenerPause = true;   // the pause menu pauses the listener
            }
            uiSource.PlayOneShot(GoF2Remake.Modding.ModSounds.Get(clip), Settings.SfxVolume * volume);
        }
        /// <summary>Every button and toggle inside this container clicks. Modified: as in the main menu, only the release on the
        /// click (the push on the press is gone, also a button's own: PlayButton); not in the carrier's shop window (its own).</summary>
        void ButtonSounds(VisualElement container)
        {
            if (container == null) return;
            container.RegisterCallback<PointerDownEvent>(e => { if (UiHover.SilentPress(e.target)) pressFrame = Time.frameCount; }, TrickleDown.TrickleDown);
            container.RegisterCallback<ClickEvent>(e => { if (UiHover.ClickSounds(e.target)) PlayButton(false); });
        }
    }
}
