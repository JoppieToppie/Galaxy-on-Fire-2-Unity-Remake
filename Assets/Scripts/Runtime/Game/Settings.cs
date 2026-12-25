// Settings.cs
// Player options (original: Globals::init option defaults / the options menu: music, sound and voice volume,
// brightness, quality, steering sensitivity, invert, Reference/research/mainmenu_notes.md 2.6), stored in PlayerPrefs.
// Plain C# so menus and game code can share it; Bootstrap applies the process-wide ones. The rest are remake options.

using System;
using System.Collections.Generic;
using UnityEngine;

using R = GoF2Remake.Data.SessionRules;

namespace GoF2Remake.Data
{
    /// <summary>Frame rate option (remake only; the original ran at the device's fixed rate).
    /// The first five are stored by their number since the option exists; the limits added later (2026-11-20, the user's
    /// "add more FrameRate limit options") follow them, and Settings.FrameRateChoices has the order the option shows.</summary>
    public enum FrameRate
    {
        Fps30, Fps60, Fps120, Uncapped, VSync,
        Fps40, Fps45, Fps50, Fps72, Fps75, Fps90, Fps100, Fps144, Fps165, Fps180, Fps200, Fps240, Fps300, Fps360,
    }

    /// <summary>Window mode option (desktop only).</summary>
    public enum DisplayMode { Borderless, Fullscreen, Windowed }

    /// <summary>Settings.FlightStyle's values.</summary>
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class FlightStyles
    {
        /// <summary>ViewAim (remake): the original's flight with a view-aim circle (ShipController.ViewAimActive): the mouse
        /// moves a world direction, the ship turns its nose onto it; W / S move the throttle (0..100 %).</summary>
        public const int Original = 0, Free = 1, Chorus = 2, ViewAim = 3;
        public const int Count = 4;

        /// <summary>A style flown through the original's FlightModel.Step (Original, ViewAim).</summary>
        public static bool IsOriginal(int style) => !IsFree(style);

        /// <summary>A free-flight style: no throttle, the keys held (Free after EVERSPACE 2, Chorus after Chorus; both fly
        /// through FlightModel.StepFree and share free flight's tuning, mods' "free" bonuses included).</summary>
        public static bool IsFree(int style) => style == Free || style == Chorus;

        /// <summary>The style the game flies with now: what a mod or an event sets (Modding.ModFlight: an event, the ship
        /// flown, the mod campaign, a new-game option), else the player's option (Settings.FlightStyle).</summary>
        public static int Current { get { int f = Modding.ModFlight.ForcedStyle; return f >= 0 ? f : Settings.FlightStyle; } }

        /// <summary>A mod or an event decides the style (the option's choice doesn't apply now).</summary>
        public static bool Forced => Modding.ModFlight.ForcedStyle >= 0;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class Settings
    {
        const string Prefix = "gof2.";

        /// <summary>The original's vertical field of view (MGame::reset, 1.22 rad).</summary>
        public const float OriginalFov = 1.22f * Mathf.Rad2Deg;
        public const float DefaultDeadzone = 0.125f;   // the Input System's default stick dead zone

        public static event Action Changed;

        // ---- sound -------------------------------------------------------------------------------------------

        public static float MasterVolume { get => Get("masterVolume", 1f); set => Set("masterVolume", Mathf.Clamp01(value)); }
        public static float MusicVolume { get => Get("musicVolume", 0.8f); set => Set("musicVolume", Mathf.Clamp01(value)); }
        public static float SfxVolume { get => Get("sfxVolume", 1f); set => Set("sfxVolume", Mathf.Clamp01(value)); }
        public static float VoiceVolume { get => Get("voiceVolume", 1f); set => Set("voiceVolume", Mathf.Clamp01(value)); }

        // ---- graphics ----------------------------------------------------------------------------------------

        /// <summary>The frame rate option's choices in the order it shows them: the limits from low to high, then
        /// Uncapped and V-Sync.</summary>
        public static readonly FrameRate[] FrameRateChoices =
        {
            FrameRate.Fps30, FrameRate.Fps40, FrameRate.Fps45, FrameRate.Fps50, FrameRate.Fps60, FrameRate.Fps72, FrameRate.Fps75,
            FrameRate.Fps90, FrameRate.Fps100, FrameRate.Fps120, FrameRate.Fps144, FrameRate.Fps165, FrameRate.Fps180, FrameRate.Fps200,
            FrameRate.Fps240, FrameRate.Fps300, FrameRate.Fps360, FrameRate.Uncapped, FrameRate.VSync,
        };

        public const int UpscalerOff = 0, UpscalerFsr = 1, UpscalerStp = 2, UpscalerDlss = 3, UpscalerFsrTemporal = 4,
            UpscalerMetalFxSpatial = 5, UpscalerMetalFxTemporal = 6, UpscalerXess = 7;

        public const int FrameGenerationDynamic = 6;
        public const int FrameGenerationDlss = 0, FrameGenerationFsr = 1;

        public const int PostAaSmaa = 0, PostAaFxaa = 1, PostAaTaa = 2, PostAaOff = 3;

        public const int BloomOff = 0, BloomRemake = 1, BloomOriginal = 2, BloomBoth = 3;

        public const int SkyOriginal = 0, SkyEnhanced = 1, SkyEs2 = 2, SkyCombined = 3;

        public const int HangarShadowsOff = 0, HangarShadowsPlayer = 1, HangarShadowsAll = 2;

        // ---- graphics presets (remake, the user's request 2026-10-22) -----------------------------------------------

        /// <summary>Options > Graphics "Graphics preset": Low, Medium, High and Ultra set these options at once (ApplyPreset);
        /// the row shows the preset the options match, else Custom (OptionsCatalog). High is the desktop's defaults, so a fresh
        /// install there shows High; Low is Android's defaults (AndroidDefaults: every key here a player never set), for
        /// lower-end phones' frame rate and heat; Ultra (the user's request 2026-10-23) every option at its most. The frame
        /// rate isn't part of them (Android's default is 60 on its own).</summary>
        public const int PresetLow = 0, PresetMedium = 1, PresetHigh = 2, PresetUltra = 3, PresetCustom = 4;

        public static readonly string[] PresetKeys =
        {
            "renderScale", "upscaler", "msaa", "postAa", "bloomStyle", "hangarShadows", "hangarDof", "lensFlare", "npcPlayerEngines", "lods",
            "textureQuality", "fireSmoke", "fog", "detailDistance", "textureFiltering", "liveSkies",
        };

        // One row per preset, in PresetKeys' order. Low / Medium as the original's Quality Low / Medium (fire, smoke and fog
        // off, detail distance x0.35 / x0.6); render scale with FSR 1 sharpening it back up (only where the device runs FSR,
        // Bootstrap.ActiveUpscaler); MSAA 1 = off (the cameras' post anti-aliasing stays: FXAA on Low, the cheapest, else
        // SMAA); bloom off on Low (both blooms are full-screen passes). Ultra: 150 % render scale (200 % is in the row, but
        // four times the pixels of 100 % with MSAA 8x is past most GPUs), MSAA 8x, every hangar ship's shadow, depth of
        // field, no made levels of detail, detail distance x2, 16x filtering.
        static readonly float[][] Presets =
        {
            //      scale  upscaler     msaa post aa     bloom        hangar shadows       dof lens npcEng lods textures fire fog detail filter skies
            new[] { 0.67f, UpscalerFsr, 1f, PostAaFxaa, BloomOff,    HangarShadowsOff,    0f, 0f, 0f, 1f, 1f, 0f, 0f, 0f, 1f, 0f },
            new[] { 0.8f,  UpscalerFsr, 1f, PostAaSmaa, BloomRemake, HangarShadowsPlayer, 0f, 1f, 0f, 1f, 0f, 0f, 0f, 1f, 1f, 1f },
            new[] { 1f,    UpscalerOff, 1f, PostAaSmaa, BloomRemake, HangarShadowsPlayer, 0f, 1f, 1f, 1f, 0f, 1f, 1f, 2f, 2f, 1f },
            new[] { 1.5f,  UpscalerOff, 8f, PostAaSmaa, BloomRemake, HangarShadowsAll,    1f, 1f, 1f, 0f, 0f, 1f, 1f, 3f, 3f, 1f },
        };

        static bool? androidDefaultsOverride;

        static bool? iosDefaultsOverride;

        // ---- controls ----------------------------------------------------------------------------------------

        public const int PadGlyphsAuto = 0, PadGlyphsXbox = 1, PadGlyphsPlayStation = 2, PadGlyphsSwitch = 3;
        public const float DefaultMouseDeadzone = 0.08f;
        public const float MouseSensitivityMin = 0.1f, MouseSensitivityMax = 3f;

        // ---- game experience (remake, the user's request 2026-11-04) --------------------------------------------------

        /// <summary>Legacy combined experience IDs and historical values for migration. Active policies and scoped
        /// selectors use ExperiencePresets; manual changes retain Custom until a named policy is explicitly selected.</summary>
        public const int ExperienceOriginal = 0, ExperienceCosmetic = 1, ExperienceRemake = 2, ExperienceCustom = 3;

        // Historical columns for migration only. Active named policies live in ExperiencePresets.
        public static readonly string[] ExperienceKeys =
        {
            "launchCamera", "dyingCargoMarkers", "hangarFlights", "animatedDialogue", "pirateEvents", "capitalShips",
            "kaamoStacking", "kaamoKeepsEquipment", "kaamoVip", "cloakBay", "informerOriginalRule", "originalTargetLock", "keepEnemyLock",
            "cloakLosesPursuers", "empBreaksCloak", "smarterNpcTargeting", "shipCollision", "playOnInConversations", "fastForwardCruise",
            "khadorSlipstream", "markerDistance", "bombArming", "derelictWrecks",
            "rebuiltPlanets", "cameraShake", "remasteredEffects", "blueprintAutocomplete", "hostileAutopilotFastForward",
            "turretLeadAim", "remakeFreeLook",
            "kaamoSpecialUiFeatures",
        };

        // One row per preset, in ExperienceKeys' order. The first two are the original's own features (on everywhere; turned
        // off they make it Custom). shipCollision: SessionRules.Collision*; kaamoVip: KaamoVip*.
        static readonly float[][] Experiences =
        {
            //      launch cargo hangar anim pirate capital stack keep vip     bay informerO lockO keepLock cloakLoses emp smartNpc collision  conv cruise slip distance bombArming derelicts
            //      planets3D shake remasteredFx autocomplete hostileSpeedup turretLead freeLook kaamoUi
            new[] { 1f, 1f, 0f, 0f, 0f, 0f, 0f, 0f, KaamoVipOff,  0f, 1f, 1f, 1f, 0f, 0f, 0f, R.CollisionOriginal, 0f, 0f, 0f, 0f, 0f, 0f,
                    0f, 1f, 0f, 0f, 0f, 0f, 0f, 0f },
            new[] { 1f, 1f, 1f, 1f, 0f, 0f, 0f, 0f, KaamoVipOff,  0f, 1f, 1f, 1f, 0f, 0f, 0f, R.CollisionOriginal, 0f, 0f, 0f, 0f, 0f, 0f,
                    1f, 0.3f, 1f, 0f, 0f, 0f, 0f, 1f },
            new[] { 1f, 1f, 1f, 1f, 1f, 1f, 1f, 1f, KaamoVipCard, 1f, 0f, 0f, 1f, 1f, 1f, 1f, R.CollisionMixed,    1f, 1f, 1f, 1f, 1f, 1f,
                    1f, 0.3f, 1f, 1f, 1f, 1f, 1f, 1f },
        };

        /// <summary>The defaults before 2026-11-04 (the remake's, before the Original experience became the default), in
        /// ExperienceKeys' order: MigrateExperienceDefaults keeps them for a player who played before.</summary>
        static readonly float[] DefaultsBefore =
            { 1f, 1f, 1f, 1f, 1f, 0f, 1f, 1f, KaamoVipCard, 1f, 0f, 0f, 1f, 0f, 1f, 0f, R.CollisionMixed, 0f, 0f, 1f, 0f, 0f, 0f,
              0f, 1f, 0f, 1f, 0f, 0f, 0f, 1f };   // (blueprint autocomplete was always on then)
        const string ExperienceVersionKey = "experienceDefaults";
        /// <summary>The migration's version: 2 = the experience options added after the presets (AddedExperienceKeys), one
        /// more for each of them after the first.</summary>
        const float ExperienceVersion = 11f;
        /// <summary>Experience options added after 2026-11-04's presets, oldest first.</summary>
        static readonly string[] AddedExperienceKeys =
        {
            "bombArming", "derelictWrecks",
            "rebuiltPlanets", "cameraShake", "remasteredEffects", "blueprintAutocomplete", "hostileAutopilotFastForward",
            "turretLeadAim", "remakeFreeLook",
            "kaamoSpecialUiFeatures",
        };

        const string PlayedKey = "experienceDefaults.played";

        public const int KaamoVipCard = 0, KaamoVipOff = 2;

        // ---- Remake multiplayer voice chat (the user's request 2026-11-30; NetVoice, Options > Sound)
        public const int VoiceHold = 0, VoiceToggle = 1, VoiceOpenMic = 2;
        public const int VoiceFxFull = 0, VoiceFxLight = 1, VoiceFxOff = 2;
        /// <summary>Remake (immersion): how much of the flight HUD shows (FlightHud: `.hud-minimal` / `.hud-off`). 0 Full;
        /// 1 Minimal = the crosshair, lock ring, action prompt, missile warning, charge bar and HUD messages; 2 Off = only
        /// the HUD messages. Menus, conversations, the radio, the minigames and the touch controls always show.</summary>
        public const int HudFull = 0, HudMinimal = 1, HudOff = 2;
        /// <summary>Remake (Data.Crew, the user's wish): what a crew pilot's hold does when they die: every stack drops as
        /// crates, half of each (rounded up), or it is all destroyed.</summary>
        public const int CrewCargoAll = 0, CrewCargoHalf = 1, CrewCargoNone = 2;
        /// <summary>Remake (players' request, 2026-10-17: the far ship's dot hid the ship): a far ship's on-screen marker
        /// (CombatView, UI.FarShipMarkers). 0 Original: the filled dot over the ship, the ring when locked; 1 Ring: the lock
        /// ring's arcs without its centre around the ship; 2 Small dot: a small dot just above the ship. Locked, the remake's
        /// styles take the faction bracket around the ship. Per player.</summary>
        public const int FarMarkerOriginal = 0, FarMarkerRing = 1, FarMarkerSmallDot = 2;
        /// <summary>Remake (#165): a medal's toast sounds the remake's chime (default), the original's info blip (what the
        /// original played) or nothing (StationMenu.ShowMedalToast).</summary>
        public const int MedalSoundChime = 0, MedalSoundOriginal = 1, MedalSoundOff = 2;

        // Remake (2026-11-28, the user's request): the built-in screen recorder's settings (UI.ScreenRecorder, Options >
        // Graphics "Recording"; docs/notes/platforms.md "Screen recorder"). Phones start lighter (720p, 30 fps).
        /// <summary>The clip's height: RecordHeights[i] lines, 0 = the screen's own (never above the screen's).</summary>
        public static readonly int[] RecordHeights = { 0, 2160, 1440, 1080, 720, 480 };
        public static readonly int[] RecordFrameRates = { 24, 30, 60 };
        /// <summary>The clip's shape (2026-12-02, "add aspect ratio settings to the recording"): RecordAspects[i] width over
        /// height, 0 = the screen's own; another shape records the middle of the screen (UI.ClipLibrary.Crop).</summary>
        public static readonly float[] RecordAspects = { 0f, 16f / 9f, 21f / 9f, 4f / 3f, 1f, 9f / 16f };
        public static readonly string[] RecordAspectNames = { "", "16:9", "21:9", "4:3", "1:1", "9:16" };
        /// <summary>Low / Medium / High / Very high: the bits per pixel per frame of RecordBitsPerPixel.</summary>
        public static readonly float[] RecordBitsPerPixel = { 0.05f, 0.09f, 0.14f, 0.22f };
        public const int RecordIndicatorOff = 0, RecordIndicatorStart = 1, RecordIndicatorAlways = 2;

        /// <summary>Remake: where the FPS counter sits (Options > Graphics "FPS counter position", FpsCounter): the four corners
        /// and the middles of the four sides, top centre by default.</summary>
        public const int FpsTopLeft = 0, FpsTop = 1, FpsTopRight = 2, FpsLeft = 3, FpsRight = 4, FpsBottomLeft = 5, FpsBottom = 6, FpsBottomRight = 7;

        static string uiFont;

        static HashSet<string> tractorSkip;

        /// <summary>Remake: Options > Graphics "Interface width": the HUD and menus in a centred 16:9 or 21:9 band on a wider
        /// screen, or the full width (UiLayout.OptionInsets).</summary>
        public const int UiWidth16x9 = 0, UiWidth21x9 = 1, UiWidthFull = 2;

        /// <summary>Remake (2026-11-19, the user's request): Options > Graphics "Camera cutout", phones only: the device's
        /// own safe-area insets (the camera hole / notch / Dynamic Island, the home indicator) kept clear (the default,
        /// the behaviour since the iOS work), mirrored to the other side as well (Android insets only the cutout's side, so
        /// the HUD sat off centre), or ignored for the whole screen (SafeArea.Device). The edge margin and interface width
        /// options apply either way.</summary>
        public const int ScreenCutoutClear = 0, ScreenCutoutBothSides = 1, ScreenCutoutFull = 2;

        // "Default settings" (497) by Options tab (OptionsCatalog.ResetPage): the keys of every option on it. A new option's
        // key goes in its tab's list. Not reset: the text language and the tilt calibration (taken on the device, not an
        // option); the Key bindings tab resets the bindings (GameControls), the in-game Difficulty and Debug tools rows are
        // the game's / Cheats' state.
        public static readonly string[] SoundKeys = { "masterVolume", "musicVolume", "sfxVolume", "voiceVolume", "eachWeaponSound", "challengeComboSounds", "medalSound", "muteInBackground", "seamlessJumpVoice",
            "musicTrack.battleLow", "musicTrack.battleMedium", "musicTrack.battleFull", "musicTrack.voidBattle", "musicTrack.specters1",
            "musicTrack.specters2", "musicTrack.wanted",
            "voiceChat", "voiceMode", "voiceChatVolume", "voiceMicVolume", "voiceSensitivity", "voiceMic", "voiceEffects", "voiceKeySounds", "voiceTalkingLabel" };
        public static readonly string[] GraphicsKeys =
        {
            "displayMode", "resolutionWidth", "resolutionHeight", "frameRate", "quality", "fireSmoke", "playerDamageSmoke", "fog", "detailDistance", "textureFiltering", "renderScale", "upscaler", "upscalerQuality", "dlssPreset", "fsr4Lite", "frameGeneration", "frameGenerationProvider", "frameGenerationTarget", "reflex", "antiLag", "neuralRendering", "neuralRenderingIntensity", "neuralRenderingTone", "neuralRenderingStructure", "neuralRenderingSkin", "neuralRenderingQuality", "nisSharpness", "sharpening", "muzzleLights", "fxLights", "dynamicVibrance", "dynamicVibranceIntensity", "dynamicVibranceSaturation",
            "hdr", "hdrPaperWhite", "hdrDetectLimits", "hdrPeak", "hdrBlack", "hdrTonemapping", "hdrAcesPreset", "hdrRangeReduction", "hdrHueShift",
            "msaa", "postAa", "textureQuality", "brightness", "bloom", "bloomStyle", "bloomStrength", "shutterAngle", "motionBlurSamples", "hangarShadows", "lods", "hangarDof", "hangarRobots", "barRobots", "lensFlare", "liveSkies", "skyStyle", "nebulaClouds", "npcPlayerEngines", "rebuiltPlanets", "hdResources", "remasteredEffects", "fov",
            "cameraShake", "originalChaseCamera", "es2FreeFlightCamera", "uiWidth", "uiMargin", "screenCutout", "showFps", "fpsPosition", "gameCursor", "foldAwareLayout", "adaptToHeat",
            "recordResolution", "recordAspect", "recordFrameRate", "recordQuality", "recordSound", "recordInterface", "recordIndicator",
        };
        public static readonly string[] ControlsKeys =
        {
            "flightStyle", "remakeFreeLook", "tiltSteering", "tiltSensitivity", "sensitivity", "keyAutofire", "levelPitch", "autoRoll", "boostToggle", "invertPitch", "invertYaw", "invertDrillY", "invertDrillX", "invertTurretY", "invertTurretX", "invertOrbitY", "invertOrbitX", "cockpitInCycle", "gyroSteering", "gyroSensitivity", "mouseSteering", "mouseAim", "mouseDeadzone", "mouseSensitivity", "reticleSize", "reticleHighContrast", "reticleColor", "vrGrabControls", "vrGrabHintShown", "vrStickDeadzone", "vrStickExponent", "vrStickSeparateYawRoll", "vrCockpitHorizon", "vrAimReticle", "vrPointWith", "vrDwellTime", "vrTargetWithEyes", "vrAimWithEyes", "vrFoveation", "haptics", "stickDeadzone", "touchLeftHeight", "touchRightHeight", "floatingTouchStick", "touchOpacity", "padGlyphs", "nintendoLayout",
        };
        public static readonly string[] CosmeticsKeys =
        {
            "kaamoKeepsEquipment", "cosmeticExperienceCustom", "launchCamera", "hangarFlights", "shopByCategory", "kaamoSpecialUiFeatures", "originalUi", "dyingCargoMarkers", "autoAdvanceDialogue", "animatedDialogue", "inputHints", "hintScale", "hudMode", "hudScale", "hudOpacity", "farShipMarkers", "markerDistance", "interstellarDistance", "systemMapAnimationSpeed", "seamlessPlanetJump", "seamlessWormhole", "autoJumpgate", "showPlayerLevel", "chatOnRadio",
        };
        public static readonly string[] GameplayKeys =
        {
            "gameplayExperienceCustom", "informerOriginalRule", "stationScale", "collisionDamage", "originalTargetLock", "keepEnemyLock", "modShipTraffic", "cloakLosesPursuers", "empBreaksCloak", "autoShieldInjection", "bombArming", "ownBlastDamage", "spreadSecondaries", "targetLead", "smarterNpcTargeting", "npcMissiles", "npcShields", "systemScaling", "npcDogfight", "es2Aiming", "es2NpcFlight", "smepFighterAi", "shipCollision", "preciseShipCollision", "playOnInConversations", "fastForwardCruise", "hostileAutopilotFastForward", "turretLeadAim", "crewCargoDrop", "randomEncounters", "wantedRework",
        };
        public static readonly string[] ToolsKeys =
        {
            "showStoryStep", "speedrunTimer", "speedrunSplits", "speedrunLength", "speedrunTiming",
            "speedrunCompare", "speedrunPosition", "speedrunLiveSplit",
        };
        public static readonly string[] LanguageKeys = { "voiceLanguage" };
        public static readonly string[] AccessibilityKeys = { "discordPresence", "uiScale", "uiTextScale", "uiFont", "highContrast", "reduceMotion", "colorblindMarkers", "cursorSize", "dialogueHighlights", "steadyMining" };

        /// <summary>These options back to their defaults.</summary>
        public static void Reset(IEnumerable<string> keys)
        {
            bool hadStaged = false;
            foreach (var key in keys) hadStaged |= staged.Remove(key);   // a default restored is not waiting for Apply
            if (hadStaged) StagedChanged?.Invoke();
            foreach (var key in keys)
            {
                PlayerPrefs.DeleteKey(Prefix + key);
                cache.Remove(key);
                if (key == "uiFont") uiFont = null;
            }
            PlayerPrefs.Save();
            RaiseChanged();
        }

        // PlayerPrefs reads go through a cache: game code reads some options every frame.
        static readonly Dictionary<string, float> cache = new Dictionary<string, float>();

        static int defaultReads = -1;   // >= 0 while TryDefault reads: the options read meanwhile

        // ---- staged options (the Graphics tab's Apply) ---------------------------------------------------------------
        // Remake (2026-11-20, the user's request): the Graphics tab's options wait for Apply. While an options screen is
        // open (BeginStaging) its Graphics rows read and write through ViewStaged (OptionsCatalog wraps their delegates):
        // inside it a Set goes to 'staged' and a Get answers from it, so the rows show what was picked and follow each
        // other (the upscaler's quality row with the upscaler), while everything else, the game and Bootstrap's appliers,
        // keeps reading the applied values. ApplyStaged writes them at once (one Changed); DiscardStaged drops them.
        // Changed's listeners always see the applied values, also when it is raised inside the view.
        static readonly Dictionary<string, float> staged = new Dictionary<string, float>();
        static int stagedView, appliedView;

        /// <summary>An options screen is open: its Graphics rows stage their changes.</summary>
        public static bool Staging { get; private set; }
        /// <summary>The staged changes changed (a row, Apply, Discard).</summary>
        public static event Action StagedChanged;

        public readonly struct StagedScope : IDisposable
        {
            readonly bool on, applied;
            public StagedScope(bool on, bool applied)
            {
                this.on = on;
                this.applied = applied;
                if (!on) return;
                if (applied) appliedView++; else stagedView++;
            }
            public void Dispose()
            {
                if (!on) return;
                if (applied) appliedView = Mathf.Max(0, appliedView - 1); else stagedView = Mathf.Max(0, stagedView - 1);
            }
        }

        const string StartupKey = "startupPending";

    }
}
