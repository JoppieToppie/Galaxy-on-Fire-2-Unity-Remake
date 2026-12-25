// OptionsCatalog.cs
// Every player option as data (label, kind, range, get / set on Settings), in the order the menus show them. The main
// menu's Options panel (one tab per page) and the in-flight pause menu build their rows from it (OptionControl).
// Original options (Reference/research/mainmenu_notes.md 2.3 / 2.6): Music 34, FX 35, Voice 36, Brightness 503
// (513-515), Quality 504 (507-509, descriptions 510-512), Sensitivity 499, Invert controls 500, Default settings 497.
// The rest are remake options (Localization.Extra texts). Not here: touch / accelerometer steering and its
// calibration (490-494; tilt isn't built), the text language (the Language tab's buttons, with the voice language row under them).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.UIElements;

namespace GoF2Remake.UI
{
    public enum OptionPage { Sound, Graphics, Controls, Gameplay, Language, Bindings, Accessibility, Cosmetics, Tools }
    public enum OptionSection
    {
        None, SpecialFeatures, Interface, Convenience, GameRules, Hud, Tools, Storage, Mods,
        // The Graphics tab's categories (OptionsCatalog.OrganizeGraphics), in the order shown
        GraphicsDisplay, GraphicsUpscaling, GraphicsFrames, GraphicsQuality, GraphicsEffects, GraphicsStations, GraphicsWorld, GraphicsCamera,
        GraphicsInterface, GraphicsPacks,
        // The other tabs' categories (OptionsCatalog.PageLayouts), each tab's in the order shown. A section belongs to
        // one tab: the main menu finds a section's block by its value alone.
        SoundVolume, SoundEffects, SoundMusic,
        ControlsFlight, ControlsInvert, ControlsMouse, ControlsController, ControlsTouch, ControlsVr,
        AccessSize, AccessVisibility, AccessPrivacy,
        BindFlight, BindWeapons, BindNavigation, BindEquipment, BindCamera, BindMultiplayer,
        // (added later, kept at the end: the Graphics tab's screen recorder rows)
        GraphicsRecording,
        // (the Sound tab's voice chat rows, NetVoice)
        SoundVoice,
    }
    public enum OptionGroup { None, Debug, World, Progression, Combat, Flight, Custom, Mods, Missions }

    /// <summary>UI-only consent for this app session; accepting enables no cheat and changes no setting.</summary>
    public static class GameRulesAccess
    {
        public static bool Confirmed { get; private set; }
        public static void Accept() => Confirmed = true;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Reset() => Confirmed = false;
        public static string Title => Localization.Extra("sectionGameRules", "Game Rules");
        public static string Warning => Localization.Extra("gameRulesAccessWarning",
            "Rules can change progression and balance. Most settings apply across saves; Difficulty belongs to the current playthrough. Open this section?");
        public static string Enable => Localization.Extra("gameRulesAccessEnable", "Open Game Rules");
        public static string DebugEnable => Localization.Extra("debugToolsEnable", "Enable");
    }

    /// <summary>The same subsection geometry in the main, station and pause menus. The Game Rules section had an
    /// "Expand" button with a consent prompt before its rows showed (#311); removed 2026-11-20 at the owner's word
    /// ("remove expand and just show all settings with their categories"): the rows always show under their group
    /// headings, and picking Custom on the Gameplay Experience row no longer asks. Enabling the Debug tools still
    /// does (requestDebugAccess), and the Debug pages keep GameRulesAccess's prompt.</summary>
    public sealed class OptionSectionBlock
    {
        readonly OptionSection section;
        public OptionSection Section => section;
        readonly TextElement heading;
        readonly Action<Action> requestAccess;
        readonly Action<Action> requestDebugAccess;
        readonly Dictionary<OptionGroup, VisualElement> groups = new Dictionary<OptionGroup, VisualElement>();
        readonly Dictionary<OptionGroup, Label> groupHeadings = new Dictionary<OptionGroup, Label>();
        readonly Dictionary<OptionGroup, List<OptionDef>> groupOptions = new Dictionary<OptionGroup, List<OptionDef>>();
        readonly List<OptionDef> rows = new List<OptionDef>();   // every row of the section: its heading hides with them
        public readonly VisualElement Body;

        public OptionSectionBlock(VisualElement parent, OptionSection section, Action<Action> requestAccess, bool focusable, Action<Action> requestDebugAccess = null)
        {
            this.section = section;
            this.requestAccess = requestAccess;
            this.requestDebugAccess = requestDebugAccess ?? requestAccess;
            heading = new Label { pickingMode = PickingMode.Ignore };


            heading.AddToClassList("options-section-title");
            heading.AddToClassList("gof-semibold");
            Body = new VisualElement();
            Body.AddToClassList("options-section-body");
            if (section != OptionSection.GameRules) parent.Add(heading);

            parent.Add(Body);
            Refresh();
        }
        /// <summary>All menus use the same group headers, inside the existing Game Rules consent boundary.</summary>
        public void Add(OptionDef def, VisualElement row)
        {
            if (def.id == "debugTools")
            {
                var set = def.setBool;
                def.setBool = value =>
                {
                    if (!value) { set(false); return; }
                    requestDebugAccess?.Invoke(() => { set(true); OptionControl.RefreshShown(); });
                    OptionControl.RefreshShown();
                };
            }
            rows.Add(def);
            if (section == OptionSection.GameRules || def.group == OptionGroup.None) { Body.Add(row); RefreshGroups(); return; }
            if (!groups.TryGetValue(def.group, out var body))
            {
                var label = new Label(OptionsCatalog.GroupTitle(def.group).UiCaps()) { pickingMode = PickingMode.Ignore };
                label.AddToClassList("options-section-title");
                label.AddToClassList("options-group-title");
                label.AddToClassList("gof-semibold");
                body = new VisualElement();
                body.AddToClassList("options-rule-group");
                Body.Add(label);
                Body.Add(body);
                groups.Add(def.group, body);
                groupHeadings.Add(def.group, label);
                groupOptions.Add(def.group, new List<OptionDef>());
            }
            body.Add(row);
            groupOptions[def.group].Add(def);
            RefreshGroups();
        }
        void RefreshGroups()
        {
            foreach (var pair in groupOptions)
            {
                bool shown = pair.Value.Any(option => option.visible == null || option.visible());
                groups[pair.Key].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
                groupHeadings[pair.Key].style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
            }
            // A section none of whose rows shows here (frame generation without an NVIDIA card) has no heading either. The
            // Game Rules section keeps its own (its gate).
            if (section != OptionSection.GameRules && rows.Count > 0)
                heading.style.display = rows.Any(option => option.visible == null || option.visible()) ? DisplayStyle.Flex : DisplayStyle.None;
        }
        /// <summary>Custom picked on the Gameplay Experience row: the experience reads Custom (no rule changes).</summary>
        public void Open()
        {
            Settings.SelectCustomGameplayExperience();
            Refresh();
            OptionControl.RefreshShown();
        }
        public void Refresh()
        {
            heading.text = OptionsCatalog.SectionTitle(section).UiCaps();
            foreach (var pair in groupHeadings) pair.Value.text = OptionsCatalog.GroupTitle(pair.Key).UiCaps();
            RefreshGroups();
        }
    }
    public enum OptionKind { Slider, Toggle, Choice, Button, Binding }

    public sealed class OptionDef
    {
        public string id;
        public OptionPage page;
        public OptionSection section;
        public OptionGroup group;
        public OptionKind kind;
        /// <summary>A volume slider: a speaker before its value mutes it. Its own flag, not the page: a row built by hand
        /// (the photo panel, the Debug page) leaves the page at its default, Sound, and every slider there had the
        /// speaker.</summary>
        public bool volume;
        public Func<string> label;
        public Func<string> description;   // optional line under the row
        public Func<UnityEngine.UIElements.VisualElement> extra;   // optional element under the row (not focusable)
        public bool inGameOnly;            // only in a running game's menus (pause / station), not the main menu
        public bool menuOnly;              // only in the main menu (no game loaded), not the pause / station menus
        public Func<bool> visible;         // optional: the row shows only while true (OptionControl.Refresh)
        public Func<bool> enabled;         // optional: the row is greyed out and skipped by the keys / controller while false
        /// <summary>The row's changes wait for the options screen's Apply (the Graphics tab's rows: OptionsCatalog.Stage).</summary>
        public bool staged;

        // Slider
        public float min, max;
        public Func<float> get;
        public Action<float> set;
        public Func<float, string> format;
        public Func<string, bool> setTyped;   // exact typed value for numbers beyond slider precision
        /// <summary>Optional: a number the player typed into the value box (as the box shows it: degrees, kelvin, metres,
        /// percent...) to the slider's value. Without it the box's numbers map in a straight line onto the range, from what
        /// 'format' shows at its two ends (OptionControl.FromShown).</summary>
        public Func<float, float> fromShown;
        public Func<string> editText;
        /// <summary>Optional: the row's default (a slider's value, a choice's index, a toggle as 1 / 0) for its own reset.
        /// Without it a row kept in Settings takes Settings' (Settings.TryDefault); any other has none.</summary>
        public Func<float> defaultValue;

        // Toggle
        public Func<bool> getBool;
        public Action<bool> setBool;

        // Choice
        public Func<string[]> choices;
        public Func<int> getIndex;
        public Action<int> setIndex;
        /// <summary>Gameplay Custom opens the same consent gate as Expand, without applying settings.</summary>
        public Action customRulesRequested;
        public bool segmented;
        /// <summary>A change asks "Keep these settings?" with a countdown that puts the old value back (SettingsConfirm):
        /// the display mode, the resolution and the interface / text size, which can leave a screen unreadable.</summary>
        public bool confirm;

        // Button
        public Action action;

        // Binding (a key bindings row, BindingRow)
        public Flight.ControlRow control;
    }

    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class OptionsCatalog
    {
        static string X(string key, string english) => Localization.Extra(key, english);

        /// <summary>The save folder row's press: the main menu asks and runs the folder picker (MainMenu.ChooseSaveFolder).</summary>
        public static Action SaveFolderPressed;
        /// <summary>The Graphics tab's Benchmark row's press: the main menu leaves for the run (MainMenu.StartBenchmark).</summary>
        public static Action BenchmarkPressed;
        static string Percent(float v) => $"{Mathf.RoundToInt(v * 100f)} %";

        /// <summary>Remake (Modding.ModFlight): who sets the flight style now instead of the Free flight toggle.</summary>
        static string FlightStyleForcedNote()
        {
            string who = Modding.ModFlight.ForcedBy switch
            {
                "event" => X("flightForcedEvent", "an event"),
                "session" => X("flightForcedSession", "the multiplayer session"),
                "ship" => X("flightForcedShip", "the ship you fly"),
                "campaign" => X("flightForcedCampaign", "this mod campaign"),
                _ => X("flightForcedOption", "a game option of a mod"),
            };
            return string.Format(X("flightForcedNote", "Now set by {0}: {1}."), who, StyleName(FlightStyles.Current));
        }

        /// <summary>A flight style's name (FlightStyles) for the options.</summary>
        static string StyleName(int style) => style == FlightStyles.Free ? X("flightStyleFree", "Free flight (EVERSPACE 2 style)")
                                            : style == FlightStyles.Chorus ? X("flightStyleChorus", "Chorus style")
                                            : style == FlightStyles.ViewAim ? X("flightStyleViewAim", "View aim")
                                            : X("flightStyleOriginal", "Original");

        public static string PageTitle(OptionPage page) => page switch
        {
            OptionPage.Tools => X("tabTools", "Tools"),
            OptionPage.Sound => X("tabSound", "Sound"),
            OptionPage.Graphics => Localization.Get(502),
            OptionPage.Controls => Localization.Get(498),
            OptionPage.Bindings => X("tabBindings", "Key bindings"),
            OptionPage.Language => Localization.Get(0),
            OptionPage.Accessibility => X("tabAccessibility", "Accessibility"),
            OptionPage.Cosmetics => X("tabCosmetics", "Cosmetics"),
            _ => X("tabGameplay", "Gameplay"),
        };

        public static string SectionTitle(OptionSection section) => section switch
        {
            OptionSection.SpecialFeatures => X("sectionPresentation", "Presentation"),
            OptionSection.Interface => X("sectionInterface", "UI"),
            OptionSection.Hud => X("sectionHud", "HUD and markers"),
            OptionSection.Tools => X("sectionTools", "Tools"),
            OptionSection.Mods => X("groupMods", "Mods"),
            OptionSection.Storage => X("sectionStorage", "Saves and storage"),
            OptionSection.Convenience => X("sectionConvenience", "QoL"),
            OptionSection.GameRules => GameRulesAccess.Title,
            OptionSection.GraphicsDisplay => X("sectionGraphicsDisplay", "Display"),
            OptionSection.GraphicsUpscaling => X("sectionGraphicsUpscale", "Upscaling"),
            OptionSection.GraphicsFrames => X("sectionGraphicsFrames", "Frame generation and latency"),
            OptionSection.GraphicsStations => X("sectionGraphicsStations", "Hangar and bar"),
            OptionSection.GraphicsPacks => X("sectionGraphicsPacks", "Asset packs"),
            OptionSection.GraphicsQuality => X("sectionGraphicsQuality", "Image quality"),
            OptionSection.GraphicsEffects => X("sectionGraphicsEffects", "Effects"),
            OptionSection.GraphicsWorld => X("sectionGraphicsWorld", "Skies and planets"),
            OptionSection.GraphicsCamera => X("sectionGraphicsCamera", "Camera"),
            OptionSection.GraphicsInterface => X("sectionInterface", "UI"),
            OptionSection.GraphicsRecording => X("sectionGraphicsRecording", "Recording"),
            OptionSection.SoundVolume => X("sectionSoundVolume", "Volume"),
            OptionSection.SoundEffects => X("sectionSoundEffects", "Sound effects"),
            OptionSection.SoundMusic => X("sectionSoundMusic", "Battle music"),
            OptionSection.SoundVoice => X("sectionSoundVoice", "Voice chat"),
            OptionSection.ControlsFlight => X("sectionControlsFlight", "Steering and flight"),
            OptionSection.ControlsInvert => X("sectionControlsInvert", "Inverted axes"),
            OptionSection.ControlsMouse => X("sectionControlsMouse", "Mouse"),
            OptionSection.ControlsController => X("sectionControlsController", "Controller"),
            OptionSection.ControlsTouch => X("sectionControlsTouch", "Touch controls"),
            OptionSection.ControlsVr => X("sectionControlsVr", "VR"),
            OptionSection.AccessSize => X("sectionAccessSize", "Size and text"),
            OptionSection.AccessVisibility => X("sectionAccessVisibility", "Visibility"),
            OptionSection.AccessPrivacy => X("sectionAccessPrivacy", "Privacy"),
            OptionSection.BindFlight => X("sectionBindFlight", "Flying"),
            OptionSection.BindWeapons => X("sectionBindWeapons", "Weapons and targeting"),
            OptionSection.BindNavigation => X("sectionBindNavigation", "Navigation and mining"),
            OptionSection.BindEquipment => X("sectionBindEquipment", "Equipment"),
            OptionSection.BindCamera => X("sectionBindCamera", "Camera and view"),
            OptionSection.BindMultiplayer => X("sectionBindMultiplayer", "Multiplayer"),
            _ => "",
        };

        public static string GroupTitle(OptionGroup group) => group switch
        {
            OptionGroup.Debug => X("groupDebug", "Debug tools"),
            OptionGroup.World => X("groupWorld", "World and encounters"),
            OptionGroup.Progression => X("groupShipsEconomy", "Progression and economy"),
            OptionGroup.Missions => X("groupMissions", "Missions and simulation"),
            OptionGroup.Combat => X("groupCombat", "Combat and NPC behavior"),
            OptionGroup.Flight => X("groupFlight", "Traversal"),
            OptionGroup.Custom => X("groupCustom", "Custom rules and experiments"),
            OptionGroup.Mods => X("groupMods", "Mods"),
            _ => "",
        };

        /// <summary>Remake (players' request): "Default settings" for one tab only, the choice the menus offer next to every
        /// tab (Settings' key groups; the Key bindings tab resets the bindings).</summary>
        public static void ResetPage(OptionPage page)
        {
            switch (page)
            {
                case OptionPage.Tools: Settings.ResetTools(); break;
                case OptionPage.Sound: Settings.Reset(Settings.SoundKeys); break;
                case OptionPage.Graphics: Settings.Reset(Settings.GraphicsKeys); break;
                case OptionPage.Controls: Settings.ResetControlPreferences(); break;
                case OptionPage.Gameplay: Settings.ResetExperienceToRemake(false); Modding.ModGameOptions.ResetSettings(); break;
                case OptionPage.Cosmetics: Settings.ResetExperienceToRemake(true); break;
                case OptionPage.Language: Settings.Reset(Settings.LanguageKeys); break;
                case OptionPage.Accessibility: Settings.Reset(Settings.AccessibilityKeys); break;
                case OptionPage.Bindings: Flight.GameControls.ResetToDefaults(); break;
            }
        }

        /// <summary>The defaults prompt's question and its two reset buttons' texts.</summary>
        public static string ResetQuestion => X("resetQuestion", "Reset to the default settings:");
        public static string ResetTabLabel(OptionPage page) => string.Format(X("resetTab", "Only {0}"), PageTitle(page));
        public static string ResetAllLabel => X("resetAll", "All tabs");

        static readonly string[] VoiceCodes = { "auto", "en", "de" };
        static readonly float[] RenderScales = { 0.5f, 0.67f, 0.75f, 0.8f, 0.9f, 1f, 1.25f, 1.5f, 2f };
        static readonly int[] MsaaSamples = { 1, 2, 4, 8 };
        /// <summary>Options > Graphics "Interface size" and "Screen edge margin" (UiLayout).</summary>
        // Modified (#237): 5 % steps (the first 80 / 90 / 100 / 110 / 125 / 150 and 100 / 115 / 130 / 150 / 175 / 200 were too
        // coarse on a TV); the old values are all among them, the range and the 100 % default unchanged.
        static readonly int[] UiScaleSteps = { 80, 85, 90, 95, 100, 105, 110, 115, 120, 125, 130, 135, 140, 145, 150 };
        /// <summary>Options > Accessibility "Text size": 100 % and UiLayout.TextSteps (each a ui-text-N class in GoF2Common.uss).</summary>
        /// <summary>Options > Accessibility "Cursor size" (GameCursor).</summary>
        static readonly int[] CursorSizeSteps = { 50, 60, 70, 80, 90, 100, 115, 130, 150, 175, 200 };
        static readonly int[] UiTextSteps = { 100, 105, 110, 115, 120, 125, 130, 135, 140, 145, 150, 160, 175, 190, 200 };
        static readonly float[] UiMarginSteps = { -1f, 0f, 2.5f, 5f, 7.5f, 10f };

        /// <summary>Options > Sound's music track rows: track, Localization.Extra key, English label.</summary>
        static readonly (string track, string key, string english)[] MusicTrackRows =
        {
            (MusicTracks.BattleLow, "musicBattleLow", "Battle music: Standard"),
            (MusicTracks.VoidBattle, "musicVoidBattle", "Battle music: The Voids"),
            (MusicTracks.Specters1, "musicSpecters1", "Battle music: Stealth Fighters"),
            (MusicTracks.Wanted, "musicWanted", "Battle music: Most Wanted"),
        };

        /// <summary>The options of this platform, page by page.</summary>
        public static List<OptionDef> All()
        {
            var list = BuildAll();
            list.RemoveAll(option => Settings.IsCampaignOption(option.id));
            return list;
        }

        internal static List<OptionDef> CampaignRuleOptions()
        {
            var list = new List<OptionDef>();
            AddGameplay(list);
            list.RemoveAll(option => !Settings.IsCampaignOption(option.id));
            return list;
        }

        static List<OptionDef> BuildAll()
        {
            var list = new List<OptionDef>
            {
                // ---- sound
                Slider("master", OptionPage.Sound, () => X("masterVolume", "Master"), 0f, 1f, () => Settings.MasterVolume, v => Settings.MasterVolume = v, Percent),
                Slider("music", OptionPage.Sound, () => Localization.Get(34), 0f, 1f, () => Settings.MusicVolume, v => Settings.MusicVolume = v, Percent),
                Slider("sfx", OptionPage.Sound, () => Localization.Get(35), 0f, 1f, () => Settings.SfxVolume, v => Settings.SfxVolume = v, Percent),
                Slider("voice", OptionPage.Sound, () => Localization.Get(36), 0f, 1f, () => Settings.VoiceVolume, v => Settings.VoiceVolume = v, Percent),
                // Remake multiplayer voice chat (the user's request 2026-11-30; NetVoice).
                Described(Toggle("voiceChat", OptionPage.Sound, () => X("voiceChat", "Voice chat"), () => Settings.VoiceChat, v => Settings.VoiceChat = v),
                    () => X("voiceChatHelp", "Talk to the other pilots in multiplayer and co-op. Pilots nearby come in over your ship's comms, clearer the closer they are; your squad over the long-range radio; pilots docked with you as if in the same room.")),
                Choice("voiceMode", OptionPage.Sound, () => X("voiceMode", "Voice mode"), false,
                    () => new[] { X("voiceModeHold", "Push to talk (hold)"), X("voiceModeToggle", "Push to talk (toggle)"), X("voiceModeOpen", "Open mic") },
                    () => Settings.VoiceMode, i => Settings.VoiceMode = i,
                    () => X("voiceModeHelp", "Hold the talk key to talk, press it once to start and again to stop, or keep the microphone open (it sends when you speak). The squad radio key always talks to your squad.")),
                Slider("voiceChatVolume", OptionPage.Sound, () => X("voiceChatVolume", "Voice chat volume"), 0f, 1f, () => Settings.VoiceChatVolume, v => Settings.VoiceChatVolume = v, Percent),
                Slider("voiceMicVolume", OptionPage.Sound, () => X("voiceMicVolume", "Microphone volume"), 0f, 1f, () => Settings.VoiceMicVolume, v => Settings.VoiceMicVolume = v, Percent),
                Described(OpenMicOnly(Slider("voiceSensitivity", OptionPage.Sound, () => X("voiceSensitivity", "Open mic sensitivity"), 0f, 1f, () => Settings.VoiceSensitivity, v => Settings.VoiceSensitivity = v, Percent)),
                    () => X("voiceSensitivityHelp", "How readily the open microphone starts sending: higher picks up quieter speech, lower ignores more background noise.")),
                Choice("voiceMic", OptionPage.Sound, () => X("voiceMic", "Microphone"), false,
                    () => { var list = new List<string> { X("voiceMicDefault", "System default") }; list.AddRange(Multiplayer.NetVoice.Microphones); return list.ToArray(); },
                    () => Mathf.Max(0, Multiplayer.NetVoice.Microphones.IndexOf(Settings.VoiceMic) + 1),
                    i => Settings.VoiceMic = i <= 0 || i > Multiplayer.NetVoice.Microphones.Count ? "" : Multiplayer.NetVoice.Microphones[i - 1],
                    () => X("voiceMicHelp", "The microphones show once voice chat has connected in a multiplayer game.")),
                Choice("voiceEffects", OptionPage.Sound, () => X("voiceEffects", "Comms effects"), false,
                    () => new[] { X("voiceFxFull", "Full"), X("voiceFxLight", "Light"), X("voiceFxOff", "Off") },
                    () => Settings.VoiceEffects, i => Settings.VoiceEffects = i,
                    () => X("voiceEffectsHelp", "Full: voices sound like your ship's comms, with static and a weaker signal at a distance, under EMP or with a damaged hull. Light: the comms sound with a clean signal. Off: voices as recorded.")),
                Toggle("voiceKeySounds", OptionPage.Sound, () => X("voiceKeySounds", "Mic click sounds"), () => Settings.VoiceKeySounds, v => Settings.VoiceKeySounds = v),
                Toggle("voiceTalkingLabel", OptionPage.Sound, () => X("voiceTalkingLabel", "Show who is talking"), () => Settings.VoiceTalkingLabel, v => Settings.VoiceTalkingLabel = v),
                // Remake: the original sounds only the first primary gun (Player::calcWeaponSounds).
                Described(Toggle("eachWeaponSound", OptionPage.Sound, () => X("eachWeaponSound", "Every weapon's own shot sound"),
                    () => Settings.EachWeaponSound, v => Settings.EachWeaponSound = v),
                    () => X("eachWeaponSoundHelp", "With different primary weapons mounted, the original plays only the first one's shot sound for all of them. On: every weapon plays its own.")),
                // Remake (#165, a player's request): the Supernova Challenge's combo sounds and the medal sound can be left out.
                Described(Toggle("challengeComboSounds", OptionPage.Sound, () => X("challengeComboSounds", "Challenge combo sounds"),
                    () => Settings.ChallengeComboSounds, v => Settings.ChallengeComboSounds = v),
                    () => X("challengeComboSoundsHelp", "The sounds of a combo growing and paying out in the Supernova Challenge.")),
                Choice("medalSound", OptionPage.Sound, () => X("medalSound", "Medal sound"), true,
                    () => new[] { X("medalSoundChime", "Chime"), X("medalSoundOriginal", "Original"), X("off", "Off") },
                    () => Settings.MedalSound, i => Settings.MedalSound = i,
                    () => X("medalSoundHelp", "When you earn a medal. Chime: the remake's own sound. Original: the original game's info sound.")),
                // Remake: the voices apart from the text language (only English and German were recorded); on the Language tab.
                Choice("voiceLanguage", OptionPage.Language, () => X("voiceLanguage", "Voice language"), true,
                    () => new[] { X("voiceAuto", "As text"), "English", "Deutsch" },
                    () => Array.IndexOf(VoiceCodes, Settings.VoiceLanguage) is var i && i >= 0 ? i : 0,
                    i => Settings.VoiceLanguage = VoiceCodes[i]),
            };

            // Remake (desktop; phones pause in the background): silent while the window isn't focused.
            if (!Application.isMobilePlatform)
                list.Add(Toggle("muteInBackground", OptionPage.Sound, () => X("muteInBackground", "Mute in background"),
                    () => Settings.MuteInBackground, v => Settings.MuteInBackground = v));

            // Remake (a player's request, 2026-11-04): single flight music tracks off (MusicTracks); a battle track off
            // leaves the calm track playing.
            foreach (var (track, key, english) in MusicTrackRows)
            {
                string t = track;
                list.Add(Described(Toggle("musicTrack_" + t, OptionPage.Sound, () => X(key, english),
                    () => Settings.MusicTrackOn(t), v => Settings.SetMusicTrackOn(t, v)),
                    () => MusicTrackHelp(t)));
            }

            AddGraphics(list);
            AddControls(list);
            AddGameplay(list);
            SplitGameplay(list);
            OrganizeGraphics(list);
            OrganizePages(list);

            foreach (var d in list)
                if (d.description == null && Help.TryGetValue(d.id, out var help)) d.description = () => X(help.key, help.english);
            foreach (var d in list)
                if (d.page == OptionPage.Graphics && d.kind != OptionKind.Button && d.kind != OptionKind.Binding) Stage(d);
            return list;
        }

        // ---- the Graphics tab's Apply ---------------------------------------------------------------------------------
        // Remake (2026-11-20, the user's request): the Graphics tab's rows wait for Apply while an options screen is open
        // (Settings.BeginStaging; the screens' Apply button and their question on leaving). Every delegate of such a row
        // runs inside Settings.ViewStaged, so the row writes to and reads from the staged values, and the rows that
        // depend on it (shown, greyed out, their help) follow what was picked. Without an open screen (the tests, the
        // photo panel) the view does nothing and they apply at once as before.

        static void Stage(OptionDef d)
        {
            d.staged = true;
            d.get = Staged(d.get);
            d.set = Staged(d.set);
            d.getBool = Staged(d.getBool);
            d.setBool = Staged(d.setBool);
            d.getIndex = Staged(d.getIndex);
            d.setIndex = Staged(d.setIndex);
            d.choices = Staged(d.choices);
            d.description = Staged(d.description);
            d.visible = Staged(d.visible);
            d.enabled = Staged(d.enabled);
            d.defaultValue = Staged(d.defaultValue);
        }

        static Func<T> Staged<T>(Func<T> read) => read == null ? null : () => { using (Settings.ViewStaged()) return read(); };
        static Action<T> Staged<T>(Action<T> write) => write == null ? null : v => { using (Settings.ViewStaged()) write(v); };

        public static string ApplyLabel => X("optionsApply", "Apply");
        public static string DiscardLabel => X("optionsDiscard", "Discard");
        public static string ApplyQuestion => X("optionsApplyQuestion", "Apply the changed graphics settings?");

        /// <summary>The Apply button: the staged changes take effect. A display mode or resolution among them asks to be
        /// kept afterwards, like a change made directly (SettingsConfirm), with the applied value to go back to.</summary>
        public static void ApplyStaged(IEnumerable<OptionControl> rows)
        {
            if (!Settings.HasStaged) return;
            var confirm = new List<(OptionControl row, int before)>();
            if (rows != null) foreach (var row in rows)
            {
                var d = row.def;
                if (!d.staged || !d.confirm || d.getIndex == null) continue;
                int before;
                using (Settings.ViewApplied()) before = d.getIndex();
                if (before != d.getIndex()) confirm.Add((row, before));
            }
            Settings.ApplyStaged();
            Vr.SteamFrameRuntime.ApplyRefreshRate();
            foreach (var (row, before) in confirm) SettingsConfirm.Changed(row, before);
        }

        static string MusicTrackHelp(string track) => (track switch
        {
            MusicTracks.BattleLow => X("musicStandardHelp", "The three standard battle themes, selected according to combat intensity and hostile ship count. Off: the orbit's calm music continues instead."),
            MusicTracks.VoidBattle => X("musicVoidsHelp", "The Voids battle theme, used during Void encounters and battles at stations attacked by the Voids. Off: the orbit's calm music continues instead."),
            MusicTracks.Specters1 => X("musicStealthHelp", "Both Stealth Fighters battle themes, used when hostile Specters are present. Off: standard battle music plays instead, or calm music if Standard is disabled."),
            _ => X("musicWantedHelp", "The battle theme used when a Most Wanted criminal is uncovered. Off: standard battle music plays instead, or calm music if Standard is disabled."),
        }) + " " + X("musicScriptedHelp", "Scripted story music is not affected.");

        /// <summary>The descriptions of the rows built without one (their "?" and, with a controller, the line under them):
        /// option id -> its Localization.Extra key and English text.</summary>
        static readonly Dictionary<string, (string key, string english)> Help = new Dictionary<string, (string key, string english)>
        {
            ["master"] = ("masterVolumeHelp", "The volume of every sound at once."),
            ["music"] = ("musicVolumeHelp", "The volume of the music."),
            ["sfx"] = ("sfxVolumeHelp", "The volume of weapons, engines, explosions and menu sounds."),
            ["voice"] = ("voiceVolumeHelp", "The volume of spoken dialogue and radio calls."),
            ["voiceLanguage"] = ("voiceLanguageHelp", "The language the characters speak. Only English and German were recorded; As text picks German with German text, else English."),
            ["muteInBackground"] = ("muteInBackgroundHelp", "Silences the game while its window isn't in front."),
            ["displayMode"] = ("displayModeHelp", "Borderless: a window filling the screen. Fullscreen: the game takes over the display. Windowed: a window you can move."),
            ["resolution"] = ("resolutionHelp", "The size of the game's picture. Display's own uses the screen's full resolution."),
            ["frameRate"] = ("frameRateHelp", "The most frames per second the game draws. V-Sync matches the screen's refresh rate."),
            ["renderScale"] = ("renderScaleHelp", "How sharp the 3D view renders compared to the screen. Lower runs faster but looks softer."),
            ["brightness"] = ("brightnessHelp", "Makes the whole picture darker or brighter."),
            ["bloom"] = ("bloomHelp", "The glow around bright things. Remake: lights and effects glow. Original: the original game's glow on everything bright. Both: the two together."),
            ["hangarShadows"] = ("hangarShadowsHelp", "Soft shadows under the ships in the hangar."),
            ["lensFlare"] = ("lensFlareHelp", "Rings and glare across the screen when you look toward the sun."),
            ["npcPlayerEngines"] = ("npcPlayerEnginesHelp", "Other ships get engine glows and exhaust flames like yours instead of the original's plainer ones."),
            ["fov"] = ("fovHelp", "How wide the flight camera sees. Wider shows more around your ship."),
            ["cameraShake"] = ("cameraShakeHelp", "How much the camera shakes from hits, explosions and boosts."),
            ["showFps"] = ("showFpsHelp", "Shows the frames per second on screen."),
            ["steering"] = ("steeringHelp", "Steer with the touch stick, or by tilting the device."),
            ["tiltSensitivity"] = ("tiltSensitivityHelp", "How strongly tilting the device turns the ship."),
            ["sensitivity"] = ("sensitivityHelp", "How quickly the ship turns when you steer."),
            ["keyAutofire"] = ("keyAutofireHelp", "Press fire twice quickly and the guns keep firing until you press it again, like the touch fire button."),
            ["levelPitch"] = ("levelPitchHelp", "Level out also brings the nose to the horizon, not only the wings."),
            ["boostToggle"] = ("boostToggleHelp", "In free flight one press of the boost key starts the boost and another stops it, instead of holding the key, as EVERSPACE 2's boost-as-toggle setting does. A press on an empty booster does nothing."),
            ["collisionDamage"] = ("collisionDamageHelp", "Running into a station, a gate, a freighter or an asteroid costs hull by the speed of the impact, as in EVERSPACE 2: nothing below 5 m/s, 3 % of the hull at 50 m/s, a quarter at 200 m/s, all of it at 500 m/s, half a second's grace after each hit. Off: the original's rules (an asteroid costs 20, the rest nothing)."),
            ["autoRoll"] = ("autoRollHelp", "In free flight the ship rolls itself level with the horizon, gently and only once it leans past 15 degrees, as EVERSPACE 2 does with a controller. Paused for two seconds after a steep climb or dive."),
            ["invert"] = ("invertYHelp", "Pushing up points the nose down, like a flight stick."),
            ["invertYaw"] = ("invertXHelp", "Pushing left turns the ship right."),
            ["invertDrillY"] = ("invertDrillHelp", "Reverses the drill's movement in the mining game."),
            ["invertDrillX"] = ("invertDrillHelp", "Reverses the drill's movement in the mining game."),
            ["invertTurretY"] = ("invertTurretHelp", "Reverses the aim of a turret you steer yourself. Until you change it, it follows the flight's invert option."),
            ["invertTurretX"] = ("invertTurretHelp", "Reverses the aim of a turret you steer yourself. Until you change it, it follows the flight's invert option."),
            ["gyroSteering"] = ("gyroSteeringHelp", "Tilt the controller to steer: forward and back to pitch, sideways like a wheel to turn. Level out re-centres it."),
            ["gyroSensitivity"] = ("gyroSensitivityHelp", "How strongly tilting the controller turns the ship."),
            ["mouseControl"] = ("mouseControlHelp", "Steer: the ship keeps turning while the crosshair is off the centre. Aim: the ship turns to the reticle and stops there. In Aim, and in free flight, the main guns fire at the crosshair, up to 22.5° off the nose. Off: the cursor clicks the on-screen buttons. M or the middle mouse button switches it off and on in flight."),
            ["vrGrabControls"] = ("vrGrabControlsHelp", "Grab the cockpit's stick and throttle with the controllers' grips. Off: the controllers work like a gamepad."),
            ["vrStickDeadzone"] = ("vrStickDeadzoneHelp", "A small centre zone stops an unsteady thumbstick from turning the ship."),
            ["vrStickExponent"] = ("vrStickExponentHelp", "Higher values soften small movements while keeping full deflection at the edge."),
            ["vrStickSeparateYawRoll"] = ("vrStickSeparateYawRollHelp", "Left stick steers yaw and pitch; right stick left and right rolls the ship."),
            ["vrCockpitHorizon"] = ("vrCockpitHorizonHelp", "Shows a level line fixed to the cockpit for a steadier reference while turning."),
            ["vrAimReticle"] = ("vrAimReticleHelp", "Keeps a reticle on the ship's forward axis and shows lock, scanner and travel status beside it."),
            ["vrPointWith"] = ("vrPointWithHelp", "Eyes move the panel pointer; the controller trigger or A button clicks. Eye data stays on this machine."),
            ["vrDwellTime"] = ("vrDwellTimeHelp", "How long to look at a control before Eyes + dwell clicks it. Eye data stays on this machine."),
            ["vrTargetWithEyes"] = ("vrTargetWithEyesHelp", "Select target picks the ship nearest your gaze within 4°. With no gaze or no ship there, the usual choice is used. Eye data stays on this machine."),
            ["vrAimWithEyes"] = ("vrAimWithEyesHelp", "Converges the guns on your gaze point within a 4° cone. Missiles are unchanged; eye data stays on this machine."),
            ["vrFoveation"] = ("vrFoveationHelp", "Reduces the game's own VR rendering cost where the runtime supports it. SteamVR's Frame streaming foveation is separate. Eye data stays on this machine."),
            ["deadzone"] = ("deadzoneHelp", "How far a controller stick moves before it counts, so a worn stick doesn't drift."),
            ["launchCamera"] = ("launchCameraHelp", "A camera watches your ship fly past as you launch or arrive. Off: straight to the chase camera."),
            ["hangarFlights"] = ("hangarFlightsHelp", "Your ship flies into the hangar when you dock and out when you launch, and other ships come and go."),
            ["tutorialHints"] = ("tutorialHintsHelp", "Popups that explain the controls and menus the first time you need them."),
            ["autoAdvance"] = ("autoPlayDialogueHelp", "Conversations turn the page by themselves once a line has been spoken or read. AUTO in a conversation switches it too."),
            ["animatedDialogue"] = ("animatedDialogueHelp", "Dialogue types in letter by letter. Off: each page appears at once."),
            ["playOnInConversations"] = ("playOnInConversationsHelp", "In flight, the world keeps moving while a conversation is open. Your controls wait, nothing fires and story missions hold until it closes. Off: the game pauses."),
            ["khadorSlipstream"] = ("khadorSlipstreamHelp", "Khador's drive that cruises through an orbit and flies between the systems, and his offer of its blueprint at Thynome. Off: Khador doesn't offer it, and a mounted one does nothing."),
            ["voiceChatVolume"] = ("voiceChatVolumeHelp", "How loud the other pilots' voices are."),
            ["voiceMicVolume"] = ("voiceMicVolumeHelp", "How loud your own voice reaches the other pilots."),
            ["voiceKeySounds"] = ("voiceKeySoundsHelp", "A click and a burst of static when you start and stop talking, like keying a radio."),
            ["voiceTalkingLabel"] = ("voiceTalkingLabelHelp", "The names of the pilots talking, and yours, above the chat. Each fades a second after they fall silent."),
            ["discordPresence"] = ("discordPresenceHelp", "Shows your ship, location and mission on your Discord profile."),
            ["language"] = ("languageHelp", "The language of every text in the game."),
        };

        /// <summary>510-512 "Low quality:\n- Smoke off\n- Fog off\n- Detail low" as one line: "Smoke off · Fog off · Detail low".</summary>
        static int Nearest(float[] values, float v)
        {
            int best = 0;
            for (int i = 1; i < values.Length; i++) if (Mathf.Abs(values[i] - v) < Mathf.Abs(values[best] - v)) best = i;
            return best;
        }

        static OptionDef Slider(string id, OptionPage page, Func<string> label, float min, float max, Func<float> get, Action<float> set,
                                Func<float, string> format) =>
            new OptionDef { id = id, page = page, kind = OptionKind.Slider, label = label, min = min, max = max, get = get, set = set, format = format,
                            volume = page == OptionPage.Sound };   // the Sound page's sliders are the volumes

        /// <summary>Voice chat's open mic sensitivity: no speaker (not a volume), shown with the open mic only.</summary>
        static OptionDef OpenMicOnly(OptionDef d)
        {
            d.volume = false;
            d.visible = () => Settings.VoiceMode == Settings.VoiceOpenMic;
            return d;
        }

        /// <summary>A Gameplay option that is the session's rule in multiplayer (NetRules): its row hides for a player in
        /// someone else's session (the host or the server decides; a player host changes it for everyone).</summary>
        static OptionDef SessionRule(OptionDef d)
        {
            var shown = d.visible;
            d.visible = () => !Multiplayer.NetRules.ClientLocked && (shown == null || shown());
            return d;
        }

        /// <summary>The flight HUD's size and opacity steps (Settings.HudScalePercent / HudOpacityPercent).</summary>
        static readonly int[] HudScaleSteps = { 70, 80, 90, 100, 115, 130, 150 };
        static readonly int[] HudOpacitySteps = { 30, 40, 50, 60, 70, 80, 90, 100 };
        /// <summary>The hint rows' size steps (Settings.HintScalePercent).</summary>
        static readonly int[] HintScaleSteps = { 50, 60, 70, 80, 90, 100 };

        /// <summary>The row's description: its "?" (OptionInfo), the line under it with a controller.</summary>
        static OptionDef Described(OptionDef d, Func<string> text)
        {
            d.description = text;
            return d;
        }

        /// <summary>A change of this row asks to be kept (OptionDef.confirm, SettingsConfirm).</summary>
        static OptionDef Confirmed(OptionDef d)
        {
            d.confirm = true;
            return d;
        }

        static OptionDef Toggle(string id, OptionPage page, Func<string> label, Func<bool> get, Action<bool> set) =>
            new OptionDef { id = id, page = page, kind = OptionKind.Toggle, label = label, getBool = get, setBool = set };

        /// <summary>Modified: the language of the running game: the setting, then the table (Localization.Load raises
        /// Changed, and loads the remake's own texts with it). The main menu does the same in its own buttons.</summary>
        static void SetLanguage(string code)
        {
            if (code == Settings.Language && Localization.Language == code) return;
            Settings.Language = code;
            var table = LanguageTables.TableFor(code);
            if (table != null) Localization.Load(code, table);
        }

        /// <summary>The graphics preset the options match (Settings.PresetKeys, the render scale and MSAA as they apply: 0 = the
        /// platform's asset), else Settings.PresetCustom.</summary>
        public static int CurrentPreset()
        {
            float Now(string key) => key switch
            {
                "fireSmoke" => Settings.FireSmoke ? 1f : 0f,
                "fog" => Settings.Fog ? 1f : 0f,
                "detailDistance" => Settings.DetailDistance,
                "textureFiltering" => Settings.TextureFiltering,
                "renderScale" => Settings.RenderScale > 0f ? Settings.RenderScale : Bootstrap.DefaultRenderScale,
                "upscaler" => Settings.Upscaler,
                "msaa" => Settings.Msaa > 0 ? Settings.Msaa : Bootstrap.DefaultMsaa,
                "postAa" => Settings.PostAntialiasing,
                "bloomStyle" => Settings.BloomStyle,
                "hangarShadows" => Settings.HangarShadows,
                "hangarDof" => Settings.HangarDepthOfField ? 1f : 0f,
                "lensFlare" => Settings.LensFlare ? 1f : 0f,
                "liveSkies" => Settings.LiveSkies ? 1f : 0f,
                "npcPlayerEngines" => Settings.NpcPlayerEngines ? 1f : 0f,
                "lods" => Settings.Lods ? 1f : 0f,
                "textureQuality" => Settings.TextureQuality,
                _ => float.NaN,
            };
            for (int p = Settings.PresetLow; p <= Settings.PresetUltra; p++)
                if (Settings.PresetKeys.All(k => Mathf.Abs(Now(k) - Settings.PresetValue(p, k)) < 0.01f)) return p;
            return Settings.PresetCustom;
        }

        internal static string[] MouseControlNames() => new[] { X("off", "Off"), X("mouseSteer", "Steer"), X("mouseAimMode", "Aim") };
        static OptionDef Choice(string id, OptionPage page, Func<string> label, bool segmented, Func<string[]> choices, Func<int> get,
                                Action<int> set, Func<string> description = null) =>
            new OptionDef
            {
                id = id, page = page, kind = OptionKind.Choice, label = label, segmented = segmented, choices = choices, getIndex = get,
                setIndex = set, description = description,
                defaultValue = id == "gameplayExperience" || id == "presentationPreset" ? () => 1f : null,
            };
    }
}
