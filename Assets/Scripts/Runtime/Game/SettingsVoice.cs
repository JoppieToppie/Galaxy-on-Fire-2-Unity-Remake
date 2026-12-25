// SettingsVoice.cs
// Settings: the multiplayer voice chat options (part of the partial Settings; its fields are in Settings.cs).

using System;
using System.Collections.Generic;
using UnityEngine;
using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    public static partial class Settings
    {
        static string GetString(string key, string fallback)
        {
            if (defaultReads >= 0) { defaultReads++; return fallback; }
            return PlayerPrefs.GetString(Prefix + key, fallback);
        }

        /// <summary>Voice chat in multiplayer sessions (Vivox): off = no sign-in to the voice service at all.</summary>
        public static bool VoiceChat { get => GetBool("voiceChat", true); set => SetBool("voiceChat", value); }
        /// <summary>How the microphone opens: 0 push to talk (held), 1 push to talk (a press starts, the next ends), 2 open
        /// mic (the voice service's voice detection; the squad key still talks to the squad).</summary>
        public static int VoiceMode { get => Mathf.Clamp(Mathf.RoundToInt(Get("voiceMode", VoiceHold)), 0, 2); set => Set("voiceMode", Mathf.Clamp(value, 0, 2)); }
        /// <summary>The other pilots' voices, 0..1 (on top of the master volume).</summary>
        public static float VoiceChatVolume { get => Get("voiceChatVolume", 1f); set => Set("voiceChatVolume", Mathf.Clamp01(value)); }
        /// <summary>The microphone's level, 0..1 (0.5 = as recorded; the voice service's -50..50).</summary>
        public static float VoiceMicVolume { get => Get("voiceMicVolume", 0.5f); set => Set("voiceMicVolume", Mathf.Clamp01(value)); }
        /// <summary>Open mic: how readily it opens, 0..1 (the voice detection's sensitivity, 0.43 its default).</summary>
        public static float VoiceSensitivity { get => Get("voiceSensitivity", 0.43f); set => Set("voiceSensitivity", Mathf.Clamp01(value)); }
        /// <summary>The comms sound on other pilots' voices (VoiceRadio): 0 full (static, distance, interference, squelch),
        /// 1 light (the comms band only, a clean signal), 2 off (the voices as recorded).</summary>
        public static int VoiceEffects { get => Mathf.Clamp(Mathf.RoundToInt(Get("voiceEffects", VoiceFxFull)), 0, 2); set => Set("voiceEffects", Mathf.Clamp(value, 0, 2)); }
        /// <summary>The click and static of one's own key-up / release (push to talk).</summary>
        public static bool VoiceKeySounds { get => GetBool("voiceKeySounds", true); set => SetBool("voiceKeySounds", value); }
        /// <summary>The "who is talking" names beside the chat.</summary>
        public static bool VoiceTalkingLabel { get => GetBool("voiceTalkingLabel", true); set => SetBool("voiceTalkingLabel", value); }
        /// <summary>The microphone by the voice service's device name; "" = the system's default.</summary>
        public static string VoiceMic
        {
            get => GetString("voiceMic", "");
            set { PlayerPrefs.SetString(Prefix + "voiceMic", value ?? ""); PlayerPrefs.Save(); RaiseChanged(); }
        }
        public static int CrewCargoDrop { get => CampaignOption(Session.GameRules, "crewCargoDrop"); set => Set("crewCargoDrop", Mathf.Clamp(value, CrewCargoAll, CrewCargoNone)); }
        public static int HudMode { get => Mathf.Clamp(Mathf.RoundToInt(Get("hudMode", HudFull)), HudFull, HudOff); set => Set("hudMode", Mathf.Clamp(value, HudFull, HudOff)); }
        /// <summary>Remake (docs/UI-DESIGN.md "HUD"): the flight HUD's panels (status bars, readouts, lock plate, messages,
        /// hints, crosshair) at 70..150 % of their size, apart from the menus' Interface size (FlightHud.ApplyHudLook).</summary>
        public static int HudScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("hudScale", 100f)), 70, 150); set => Set("hudScale", Mathf.Clamp(value, 70, 150)); }
        /// <summary>Remake (#171, a player's request: the controller buttons' frames came out large at a big Interface /
        /// Text size): the key and button hint rows of the flight HUD, the station and the star map at 50..100 % of their
        /// size, apart from those (InputGlyph.TrackHintsOption; in flight times the HUD size, FlightHud.ApplyHudLook).</summary>
        public static int HintScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("hintScale", 100f)), 50, 100); set => Set("hintScale", Mathf.Clamp(value, 50, 100)); }
        /// <summary>Remake: the flight HUD's markings at 30..100 % opacity (the messages, the radio and the menus stay
        /// opaque; FlightHud.ApplyHudLook).</summary>
        public static int HudOpacityPercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("hudOpacity", 100f)), 30, 100); set => Set("hudOpacity", Mathf.Clamp(value, 30, 100)); }
        public static int FarShipMarkers { get => Mathf.Clamp(Mathf.RoundToInt(Get("farShipMarkers", FarMarkerOriginal)), FarMarkerOriginal, FarMarkerSmallDot); set => Set("farShipMarkers", Mathf.Clamp(value, FarMarkerOriginal, FarMarkerSmallDot)); }
        /// <summary>Remake: the distance under every far ship's on-screen marker, not only the locked one's (CombatView).</summary>
        public static bool MarkerDistance { get => GetBool("markerDistance", false); set => SetBool("markerDistance", value); }
        /// <summary>Remake: the systems' distances between the systems (Data.InterstellarSpace; UI.NavigationView), on by default.</summary>
        public static bool InterstellarDistance { get => GetBool("interstellarDistance", true); set => SetBool("interstellarDistance", value); }
        /// <summary>Remake: every primary weapon item sounds its own shots (the original: only the first primary gun).</summary>
        public static bool EachWeaponSound { get => GetBool("eachWeaponSound", false); set => SetBool("eachWeaponSound", value); }
        /// <summary>Remake (#165, a player's request): the Supernova Challenge's combo sounds (SV_Mode_01..10: the combo
        /// growing, its bonus paid; ChallengeOrbit.PlaySound) play, as in the original (default).</summary>
        public static bool ChallengeComboSounds { get => GetBool("challengeComboSounds", true); set => SetBool("challengeComboSounds", value); }
        /// <summary>Remake (the user's request, 2026-11-15): the Supernova Challenge's orbit also holds what the original's
        /// createMission 0xb7 makes besides the Specters: the burning platform, the Terran carrier and four Rhinos shuttling
        /// between them (World.ChallengeOrbit.SpawnScenery). Off by default: the original's round shows none of them (#179).
        /// The challenge's start dialog asks each time and keeps the answer here (MainMenu.ShowChallengeStart).</summary>
        public static bool ChallengeScenery { get => GetBool("challengeScenery", false); set => SetBool("challengeScenery", value); }
        public static int MedalSound { get => Mathf.Clamp(Mathf.RoundToInt(Get("medalSound", MedalSoundChime)), MedalSoundChime, MedalSoundOff); set => Set("medalSound", Mathf.Clamp(value, MedalSoundChime, MedalSoundOff)); }
        /// <summary>Remake (a player's request, 2026-11-04): a flight music track plays (default) or is skipped (MusicTracks:
        /// a battle track off leaves the calm track playing).</summary>
        public static bool MusicTrackOn(string track)
        {
            MigrateMusicTrackGroups();
            foreach (var member in MusicTracks.Group(track)) if (!GetBool(MusicTracks.Key(member), true)) return false;
            return true;
        }
        public static void SetMusicTrackOn(string track, bool on)
        {
            MigrateMusicTrackGroups();
            foreach (var member in MusicTracks.Group(track)) SetBool(MusicTracks.Key(member), on);
        }
        /// <summary>CLAUDE.md "Music tracks off": enable every group once on upgrade, then keep the player's choices.</summary>
        static void MigrateMusicTrackGroups()
        {
            if (defaultReads >= 0 || GetBool("musicTrackGroups.v1", false)) return;
            foreach (var member in MusicTracks.All) SetQuiet(MusicTracks.Key(member), 1f);
            SetQuiet("musicTrackGroups.v1", 1f);
            PlayerPrefs.Save();
        }
        /// <summary>Remake: the touch fire button's double-press autofire latch on the keyboard / mouse / controller fire
        /// binding (the PC version had none).</summary>
        public static bool KeyAutofire { get => GetBool("keyAutofire", false); set => SetBool("keyAutofire", value); }
        /// <summary>Remake (#37): Level out also brings the nose to the horizon (FlightModel.LevelPitch); off (the default since
        /// 2026-10-27, the user's request: it pulled the nose back as soon as pitch was let go) = the original's roll only,
        /// which steering doesn't end.</summary>
        public static bool LevelPitch { get => GetBool("levelPitch", false); set => SetBool("levelPitch", value); }
        /// <summary>Remake (2026-11-02): the headlights are on (Flight.Headlights; EVERSPACE 2's bHeadlightsEnabled, on by
        /// default). Switched by the Headlights key, not an options row.</summary>
        public static bool Headlights { get => GetBool("headlights", true); set => SetBool("headlights", value); }
        /// <summary>Remake (2026-11-02): free flight's boost key is a toggle, a press to start and one to stop (EVERSPACE 2's
        /// "boost as toggle" setting, per input device there; ShipController); off = held, the default.</summary>
        public static bool BoostToggle { get => GetBool("boostToggle", false); set => SetBool("boostToggle", value); }
        /// <summary>Remake (2026-11-02): running into a station, gate, freighter or asteroid costs hull by the speed of the
        /// impact, after EVERSPACE 2's collision damage (PlayerCollision); off = the original's rules (asteroids 20, the
        /// rest none).</summary>
        public static bool CollisionDamage { get => GetBool("collisionDamage", false); set => SetBool("collisionDamage", value); }
        /// <summary>Remake (desktop): no sound while the window isn't focused (Bootstrap; the volume, not AudioListener.pause,
        /// which the pause menu uses).</summary>
        public static bool MuteInBackground { get => GetBool("muteInBackground", false); set => SetBool("muteInBackground", value); }
        /// <summary>Remake: the frame rate on screen (FpsCounter, placed by FpsPosition).</summary>
        public static bool ShowFps { get => GetBool("showFps", false); set => SetBool("showFps", value); }
        public static int RecordResolution
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordResolution", Application.isMobilePlatform ? 4 : 3)), 0, RecordHeights.Length - 1);
            set => Set("recordResolution", Mathf.Clamp(value, 0, RecordHeights.Length - 1));
        }
        public static int RecordAspect
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordAspect", 0)), 0, RecordAspects.Length - 1);
            set => Set("recordAspect", Mathf.Clamp(value, 0, RecordAspects.Length - 1));
        }
        public static int RecordFrameRate
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordFrameRate", Application.isMobilePlatform ? 1 : 2)), 0, RecordFrameRates.Length - 1);
            set => Set("recordFrameRate", Mathf.Clamp(value, 0, RecordFrameRates.Length - 1));
        }
        public static int RecordQuality
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordQuality", 2)), 0, RecordBitsPerPixel.Length - 1);
            set => Set("recordQuality", Mathf.Clamp(value, 0, RecordBitsPerPixel.Length - 1));
        }
        /// <summary>The game's sound in the clip.</summary>
        public static bool RecordSound { get => GetBool("recordSound", true); set => SetBool("recordSound", value); }
        /// <summary>The HUD and menus in the clip (the user's request: "choose include the ui or not"); off: the 3D picture only.</summary>
        public static bool RecordInterface { get => GetBool("recordInterface", true); set => SetBool("recordInterface", value); }
        /// <summary>The red REC mark on screen: off, its first seconds only, or all along. Never in the clip (drawn after
        /// the frame is taken).</summary>
        public static int RecordIndicator
        {
            get => Mathf.Clamp(Mathf.RoundToInt(Get("recordIndicator", RecordIndicatorAlways)), 0, 2);
            set => Set("recordIndicator", Mathf.Clamp(value, 0, 2));
        }
        /// <summary>Modified: the mouse cursor drawn in the interface's style (GameCursor) instead of the system's.</summary>
        public static bool GameCursor { get => GetBool("gameCursor", true); set => SetBool("gameCursor", value); }
        /// <summary>Remake: the game mouse cursor's size in percent (Options > Accessibility "Cursor size", GameCursor).</summary>
        public static int CursorSizePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("cursorSize", 100f)), 50, 200); set => Set("cursorSize", Mathf.Clamp(value, 50, 200)); }
        public static int FpsPosition { get => Mathf.Clamp(Mathf.RoundToInt(Get("fpsPosition", FpsTop)), FpsTopLeft, FpsBottomRight); set => Set("fpsPosition", Mathf.Clamp(value, FpsTopLeft, FpsBottomRight)); }
        /// <summary>Remake: Options > Accessibility "Interface size", a percentage of the automatic UI scale (UiLayout: the device
        /// class and the pixel floor), 80..150, 100 by default.</summary>
        public static int UiScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("uiScale", 100f)), 80, 150); set => Set("uiScale", Mathf.Clamp(value, 80, 150)); }
        /// <summary>Remake: Options > Accessibility "Text size", a percentage of the type scale (UiLayout: the root's
        /// ui-text-N class redefines the --text-* sizes, code takes UiLayout.Type), 100..200 (XAG 101: text to 200 %).</summary>
        public static int UiTextScalePercent { get => Mathf.Clamp(Mathf.RoundToInt(Get("uiTextScale", 100f)), 100, 200); set => Set("uiTextScale", Mathf.Clamp(value, 100, 200)); }
        /// <summary>Remake: Options > Accessibility "High contrast": opaque panels, brighter secondary text and lines
        /// (GoF2Common.uss .ui-high-contrast).</summary>
        public static bool HighContrast { get => GetBool("highContrast", false); set => SetBool("highContrast", value); }
        /// <summary>Remake (players' wish): Options > Cosmetics > UI "Interface style" Original: the menus drawn with the original game's
        /// panels, buttons and colours (UiLayout's root class ui-style-original, GoF2Original.uss); the layouts and the remake's
        /// screens and features stay. Off (default) = the remake's look.</summary>
        public static bool OriginalUi { get => GetBool("originalUi", false); set => SetBool("originalUi", value); }
        /// <summary>Remake: Options > Accessibility "Reduce motion": no sliding / fading UI transitions (.ui-reduce-motion,
        /// the station menu's fly-out).</summary>
        public static bool ReduceMotion { get => GetBool("reduceMotion", false); set => SetBool("reduceMotion", value); }
        /// <summary>Remake (accessibility): the mining minigame's drill holds itself in the centre (MiningGame.Steady).</summary>
        public static bool SteadyMining { get => GetBool("steadyMining", false); set => SetBool("steadyMining", value); }
        /// <summary>Modified (a player's wish): Options > Accessibility "Dialogue highlights": the animated dialogue's names,
        /// places, ships, items and races in colour, with their icons (TextReveal). Off (default) = plain text.</summary>
        public static bool DialogueHighlights { get => GetBool("dialogueHighlights", false); set => SetBool("dialogueHighlights", value); }
        /// <summary>Remake: Options > Accessibility "Colour-blind markers": friendly markers blue instead of green, so they
        /// stand apart from the red hostile ones for red-green colour blindness (CombatView).</summary>
        public static bool ColorblindMarkers { get => GetBool("colorblindMarkers", false); set => SetBool("colorblindMarkers", value); }
        /// <summary>Options > Accessibility "Interface font" (UiFont): "" automatic Klavika / Calibri / Inter, "file:<name>" a font file
        /// imported into the Fonts folder, "system:<family> - <style>" an installed one.</summary>
        public static string UiFont
        {
            get => defaultReads >= 0 ? GetString("uiFont", "") : (uiFont ??= GetString("uiFont", ""));
            set
            {
                value ??= "";
                if (value == UiFont) return;
                uiFont = value;
                PlayerPrefs.SetString(Prefix + "uiFont", value);
                PlayerPrefs.Save();
                RaiseChanged();
            }
        }
        /// <summary>Remake (a players' request): cargo the automatic tractor beams (attr 23's modes, tractorTargets' extra
        /// beams) leave floating, by Session.ItemRef; a salvage lock still takes it. Switched on the pause menu's Jettison page.</summary>
        public static bool TractorSkips(int item) => TractorSkipSet.Count > 0 && TractorSkipSet.Contains(Session.ItemRef(item));   // per crate per frame: no string when empty
        public static void SetTractorSkip(int item, bool skip)
        {
            var set = TractorSkipSet;
            if (!(skip ? set.Add(Session.ItemRef(item)) : set.Remove(Session.ItemRef(item)))) return;
            PlayerPrefs.SetString(Prefix + "tractorSkip", string.Join(" ", set));
            PlayerPrefs.Save();
        }
        static HashSet<string> TractorSkipSet => tractorSkip ??= new HashSet<string>(
            PlayerPrefs.GetString(Prefix + "tractorSkip", "").Split(' ', StringSplitOptions.RemoveEmptyEntries));
        public static int UiWidth { get => Mathf.Clamp(Mathf.RoundToInt(Get("uiWidth", UiWidth21x9)), UiWidth16x9, UiWidthFull); set => Set("uiWidth", Mathf.Clamp(value, UiWidth16x9, UiWidthFull)); }
        /// <summary>Remake: Options > Graphics "Screen edge margin", a percentage of the screen kept clear on every side (a TV
        /// that cuts its edges off); -1 = automatic, 5 % on a TV and none elsewhere (UiLayout.OptionInsets).</summary>
        public static float UiMarginPercent { get => Mathf.Clamp(Get("uiMargin", -1f), -1f, 10f); set => Set("uiMargin", Mathf.Clamp(value, -1f, 10f)); }
        public static int ScreenCutout { get => Mathf.Clamp(Mathf.RoundToInt(Get("screenCutout", ScreenCutoutClear)), ScreenCutoutClear, ScreenCutoutFull); set => Set("screenCutout", Mathf.Clamp(value, ScreenCutoutClear, ScreenCutoutFull)); }
        /// <summary>Remake (#40): the story step at the bottom right (StoryStepLabel), for bug reports; off by default.</summary>
        public static bool ShowStoryStep { get => GetBool("showStoryStep", false); set => SetBool("showStoryStep", value); }
        public static int SystemMapAnimationSpeed
        {
            get { int speed = Mathf.RoundToInt(Get("systemMapAnimationSpeed", 1f)); return speed == 2 || speed == 4 ? speed : 1; }
            set => Set("systemMapAnimationSpeed", value == 2 || value == 4 ? value : 1);
        }
        /// <summary>Remake (players' request): the speedrun timer with splits (Speedrun, SpeedrunOverlay); a new game starts a run.</summary>
        public static bool SpeedrunTimer { get => GetBool("speedrunTimer", false); set => SetBool("speedrunTimer", value); }
        /// <summary>Remake: the speedrun splits at every story step instead of the chapters (SpeedrunRoute; from the next run).</summary>
        public static bool SpeedrunEverySplit { get => GetBool("speedrunSplits", false); set => SetBool("speedrunSplits", value); }
        /// <summary>Remake: a speedrun runs on through the add-ons to Supernova's end instead of ending with its campaign.</summary>
        public static bool SpeedrunAllCampaigns { get => GetBool("speedrunLength", false); set => SetBool("speedrunLength", value); }
        /// <summary>Remake: the speedrun's splits and personal best by the time without loading (LiveSplit's game time), not real time.</summary>
        public static bool SpeedrunGameTime { get => GetBool("speedrunTiming", false); set => SetBool("speedrunTiming", value); }
        /// <summary>Remake: what the speedrun's splits compare against (Speedrun.Comparisons' keys: "pb", "best", "last", "none",
        /// "attempt:&lt;id&gt;", "file:&lt;name&gt;.lss"). Read uncached: the overlay asks twice a second at most.</summary>
        public static string SpeedrunCompare
        {
            get => GetString("speedrunCompare", "pb");
            set
            {
                value = string.IsNullOrEmpty(value) ? "pb" : value;
                if (value == SpeedrunCompare) return;
                PlayerPrefs.SetString(Prefix + "speedrunCompare", value);
                PlayerPrefs.Save();
                RaiseChanged();
            }
        }
        /// <summary>Remake: where the speedrun timer sits (FpsPosition's places), the top left by default.</summary>
        public static int SpeedrunPosition { get => Mathf.Clamp(Mathf.RoundToInt(Get("speedrunPosition", FpsTopLeft)), FpsTopLeft, FpsBottomRight); set => Set("speedrunPosition", Mathf.Clamp(value, FpsTopLeft, FpsBottomRight)); }
        /// <summary>Remake (desktop): the speedrun's start, splits and resets also sent to LiveSplit's TCP server (LiveSplitLink).</summary>
        public static bool SpeedrunLiveSplit { get => GetBool("speedrunLiveSplit", false); set => SetBool("speedrunLiveSplit", value); }
        /// <summary>Language code of Localization/text_{code}.json.</summary>
        public static string Language
        {
            get => GetString("language", "en");
            set { PlayerPrefs.SetString(Prefix + "language", value); PlayerPrefs.Save(); RaiseChanged(); }
        }
        /// <summary>Remake: the voice language apart from the text: "auto" = German voices with the German text (the
        /// original's voice bank switch), else English; "en" / "de" fixed. Only English and German were recorded.</summary>
        public static string VoiceLanguage
        {
            get => GetString("voiceLanguage", "auto");
            set { PlayerPrefs.SetString(Prefix + "voiceLanguage", value); PlayerPrefs.Save(); RaiseChanged(); }
        }
        /// <summary>Whether the German voice lines play (VoiceLanguage, "auto" follows the text language).</summary>
        public static bool GermanVoices => VoiceLanguage switch { "de" => true, "en" => false, _ => Language == "de" };
        /// <summary>Reset one experience scope and explicitly select its current Remake preset.</summary>
        public static int CurrentPresentationPreset
        {
            get
            {
                bool launch = GetBool("launchCamera", true);
                if (!AutoAdvanceDialogue || !SeamlessPlanetJump) return -1;   // (on in both)
                if (!launch && !AnimatedDialogue && !HangarFlights && SystemMapAnimationSpeed == 4) return 0;
                if (launch && AnimatedDialogue && HangarFlights && SystemMapAnimationSpeed == 1) return 1;
                return -1;
            }
        }
        public static void ApplyPresentationPreset(int choice)
        {
            if (choice < 0 || choice > 1) return;
            bool fancy = choice == 1;
            LaunchCamera = AnimatedDialogue = HangarFlights = fancy;
            AutoAdvanceDialogue = true;
            SeamlessPlanetJump = true;   // (Fast and Fancy both: no loading screen between planets)
            SystemMapAnimationSpeed = fancy ? 1 : 4;
        }
        public static void ResetExperienceToRemake(bool cosmetics)
        {
            Reset(cosmetics ? CosmeticsKeys : GameplayKeys);
            ApplyScopedExperience(cosmetics, 1);
            if (cosmetics) ApplyPresentationPreset(1);
        }
        public static void ResetTools()
        {
            Reset(ToolsKeys);
            DisableDefaultTools();
        }

        static void DisableDefaultTools()
        {
            SetQuiet("showStoryStep", 0f);
            SetQuiet("speedrunTimer", 0f);
            SetQuiet("speedrunLiveSplit", 0f);
            Cheats.Unlocked = false;
            Speedrun.Reset();
        }
        public static void ResetToDefaults()
        {
            GameHooks.ResetControls?.Invoke();
            var all = new List<string>();
            foreach (var group in new[] { SoundKeys, GraphicsKeys, ControlsKeys, GameplayKeys, CosmeticsKeys, ToolsKeys, AccessibilityKeys, LanguageKeys }) all.AddRange(group);
            Reset(all);
            DisableDefaultTools();
            ApplyScopedExperience(true, 1);
            ApplyPresentationPreset(1);
            ApplyControlExperience(1);
            ApplyScopedExperience(false, 1);
            Modding.ModGameOptions.ResetSettings();   // the mods' gameplay settings (gameoptions.json "setting")
        }
        /// <summary>Remake (the options' per-row reset, OptionControl): what 'read' (an option's getter) gives with every
        /// option at its default, each Get answering its fallback. False when 'read' reads no option at all (a row not
        /// kept in Settings, e.g. the photo panel's).</summary>
        public static bool TryDefault<T>(Func<T> read, out T value)
        {
            value = default;
            if (read == null) return false;
            defaultReads = 0;
            try { value = read(); return defaultReads > 0; }
            catch (Exception) { return false; }
            finally { defaultReads = -1; }
        }
    }
}
