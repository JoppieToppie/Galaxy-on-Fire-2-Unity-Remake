// MainMenuOptions.cs
// Part of MainMenu: the Options panel: its rows, tabs and their keys (NavigateOptions, LB / RB), Default settings,
// the language and RefreshTexts.

using System;
using System.Collections;
using System.Collections.Generic;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Utilities;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace GoF2Remake.UI
{
    public partial class MainMenu
    {
        /// <summary>Default settings (497), remake (players' request): the dialog asks whether to reset only the open tab or
        /// every tab (a third button), Cancel = nothing; a stray press reset everything before.</summary>
        void ShowResetChoice()
        {
            var page = CurrentOptionPage();
            ShowDialog(Localization.Get(497), OptionsCatalog.ResetQuestion, () => { OptionsCatalog.ResetPage(page); RefreshTexts(); });
            dialogAlt = () => { Settings.ResetToDefaults(); RefreshTexts(); };
            var yes = root.Q<Button>("dialogYes");
            InputGlyph.SetText(yes, OptionsCatalog.ResetTabLabel(page).UiCaps());
            var alt = root.Q<Button>("dialogAlt");
            InputGlyph.SetText(alt, OptionsCatalog.ResetAllLabel.UiCaps());
            alt.style.display = DisplayStyle.Flex;
            InputGlyph.SetText(root.Q<Button>("dialogNo"), Localization.Get(425).UiCaps());   // Cancel
            Select(yes);
        }

        // ---- Apply (remake, 2026-11-20, the user's request) --------------------------------------------------------------
        // The Graphics tab's changes wait for Apply while the Options panel is open (Settings' staged options, as in the
        // in-game OptionsView): the button, on that tab and lit while something waits, applies them and the panel stays
        // open; Back with changes not applied asks to apply or discard them.

        void UpdateOptionsApply()
        {
            var apply = root?.Q<Button>("optionsApply");
            if (apply == null) return;
            apply.style.display = currentOptionsPage == "graphicsPage" ? DisplayStyle.Flex : DisplayStyle.None;
            apply.SetEnabled(Settings.HasStaged);
        }

        void ApplyOptions()
        {
            if (!Settings.HasStaged) return;
            OptionsCatalog.ApplyStaged(optionControls);
            foreach (var c in optionControls) c.Refresh();
            foreach (var section in optionSections) section.Refresh();
            UpdateOptionsApply();
            Select(root.Q<Button>("optionsBack"));   // Apply is greyed out again
        }

        /// <summary>Back from the Options panel with Graphics changes not applied: apply, discard, or stay (Cancel).</summary>
        void AskApplyOptions()
        {
            ShowChoice(Localization.Get(31), OptionsCatalog.ApplyQuestion,
                OptionsCatalog.ApplyLabel, () => { OptionsCatalog.ApplyStaged(optionControls); Back(); },
                OptionsCatalog.DiscardLabel, () => { Settings.DiscardStaged(); foreach (var c in optionControls) c.Refresh(); Back(); });
        }

        /// <summary>The Options tab on show (SelectTab).</summary>
        OptionPage CurrentOptionPage()
        {
            foreach (OptionPage p in Enum.GetValues(typeof(OptionPage)))
                if (PageName(p) == currentOptionsPage) return p;
            return OptionPage.Sound;
        }

        /// <summary>One row per OptionsCatalog entry on its tab, then the language buttons.</summary>
        void SetupOptions()
        {
            optionControls.Clear();
            optionSections.Clear();
            foreach (var def in OptionsCatalog.All())
            {
                if (def.inGameOnly) continue;
                var c = new OptionControl(def);
                c.Field.AddToClassList("option-row");
                HookFocusSound(c.Field);
                if (def.kind == OptionKind.Choice || def.kind == OptionKind.Toggle) c.Changed += () => Play(buttonRelease);
                // Options depend on each other (STP turns MSAA off): every row follows a change.
                c.Changed += () =>
                {
                    foreach (var o in optionControls) if (o != c) o.Refresh();
                    foreach (var section in optionSections) section.Refresh();
                    UpdateDebugButton();
                };
                // Original: the FX volume plays a sample on release; remake: the voice volume a voice line.
                if (def.id == "sfx") c.Field.RegisterCallback<PointerCaptureOutEvent>(_ => Play(infoSound));
                if (def.id == "voice") c.Field.RegisterCallback<PointerCaptureOutEvent>(_ => PlayVoicePreview());
                if (def.page == OptionPage.Language) c.Root.AddToClassList("language-voice-row");
                var parent = root.Q(PageName(def.page));
                if (def.section != OptionSection.None)
                {
                    var section = optionSections.Find(block => block.Section == def.section);
                    if (section == null)
                    {
                        section = new OptionSectionBlock(parent, def.section, RequestRulesAccess, true, RequestDebugAccess);
                        optionSections.Add(section);
                    }
                    section.Add(def, c.Root);
                }
                else parent.Add(c.Root);
                optionControls.Add(c);
            }

            var langList = root.Q("languageList");
            for (int i = 0; i < languageCodes.Length && i < languageNames.Length; i++)
            {
                string code = languageCodes[i];
                var b = new Button { text = languageNames[i], name = "lang_" + code };
                b.AddToClassList("menu-button");
                b.AddToClassList("language-button");
                b.clicked += () => { Play(buttonRelease); Settings.Language = code; LoadLanguage(code); RefreshTexts(); };
                HookFocusSound(b);
                langList.Add(b);
            }
        }

        void SelectTab(string page)
        {
            currentOptionsPage = page;
            foreach (var (tab, p) in OptionPages)
            {
                root.Q(tab).EnableInClassList("tab-button--active", p == page);
                root.Q(p).EnableInClassList("tab-page--active", p == page);
            }
            UpdateOptionsApply();
        }

        readonly List<OptionSectionBlock> optionSections = new List<OptionSectionBlock>();
        void RequestRulesAccess(Action accepted)
        {
            if (GameRulesAccess.Confirmed) { accepted?.Invoke(); return; }
            ShowDialog(GameRulesAccess.Title, GameRulesAccess.Warning, () =>
            {
                GameRulesAccess.Accept();
                accepted?.Invoke();
                foreach (var section in optionSections) section.Refresh();
            });
            InputGlyph.SetText(root.Q<Button>("dialogYes"), GameRulesAccess.Enable.UiCaps());
            InputGlyph.SetText(root.Q<Button>("dialogNo"), Localization.Get(425).UiCaps());
            dialogRelabelled = true;
        }

        void RequestDebugAccess(Action accepted)
        {
            ShowDialog(Localization.Extra("debugTools", "Debug tools"), Localization.Extra("debugToolsHelp", "Enable the Debug tools?"), () =>
            {
                accepted?.Invoke();
                OptionControl.RefreshShown();
            });
            InputGlyph.SetText(root.Q<Button>("dialogYes"), GameRulesAccess.DebugEnable.UiCaps());
            InputGlyph.SetText(root.Q<Button>("dialogNo"), Localization.Get(425).UiCaps());
            dialogRelabelled = true;
        }

        void ApplySettings()
        {
            if (musicSource != null && screen != MenuState.Leaving && !fadingMusic) musicSource.volume = Settings.MusicVolume;
            if (sfxSource != null) sfxSource.volume = Settings.SfxVolume;
            if (voiceSource != null) voiceSource.volume = Settings.VoiceVolume;
        }

        void LoadLanguage(string code)
        {
            int i = Array.IndexOf(languageCodes, code);
            if (i < 0 || languageTables == null || i >= languageTables.Length || languageTables[i] == null) i = 0;
            if (languageTables != null && languageTables.Length > 0) Localization.Load(languageCodes[i], languageTables[i]);
        }

        void RefreshTexts()
        {
            string T(int id) => Localization.Get(id).UiCaps();
            void Set(string name, string text)
            {
                var e = root.Q<TextElement>(name);
                if (e is Button b) InputGlyph.SetText(b, text);   // its text may be in a label beside a glyph (PadPrompt)
                else if (e != null) e.text = text;
            }

            Set("resumeButton", T(41));
            Set("newGameButton", T(28));
            Set("loadButton", T(29));
            Set("optionsButton", T(31));
            Set("extrasButton", Localization.Extra("extrasButton", "Extras").UiCaps());
            if (modBrowser != null && modPanelsLanguage != Settings.Language) BuildModPanels();   // Modified: the mod panels in the new language
            Set("exitButton", T(33));
            Set("debugButton", Localization.Extra("debugButton", "Debug").UiCaps());
            foreach (var n in new[] { "campaignBack", "difficultyBack", "gameOptionsBack", "remakeOptionsBack", "loadBack", "optionsBack", "aboutBack", "multiplayerBack", "mpSettingsBack" }) Set(n, (Settings.OriginalUi ? "" : "‹  ") + T(170));   // Original: the arrow is the button's own pointed end
            string mp = Localization.Extra("multiplayer", "Multiplayer").UiCaps();
            Set("multiplayerButton", mp);
            Set("coopButton", Localization.Extra("coopTitle", "Co-op campaign").UiCaps());
            Set("multiplayerTitle", mp);
            Set("mpBadge", Localization.Extra("mpExperimental", "Experimental").UiCaps());
            Set("mpIntro", Localization.Extra("mpIntroShort", "Meet other pilots, form squads and fly missions together."));
            Set("mpNameLabel", Localization.Extra("mpNameLabel", "Pilot name").UiCaps());
            if (mpName != null) mpName.textEdition.placeholder = Localization.Extra("mpNamePlaceholder", "Your pilot name");
            Set("mpHostTitle", Localization.Extra("mpHostTitle", "Host a game").UiCaps());
            Set("mpModePublic", Localization.Extra("mpModePublic", "Public").UiCaps());
            Set("mpModePrivate", Localization.Extra("mpModePrivate", "Invite only").UiCaps());
            Set("mpModeLocal", Localization.Extra("mpModeLocal", "Local network").UiCaps());
            ApplyHostMode();
            var hostPw = root.Q<TextField>("mpHostPassword");
            if (hostPw != null) hostPw.textEdition.placeholder = Localization.Extra("mpHostPasswordNone", "No password");   // empty: anyone joins
            Set("mpMaxPlayersLabel", Localization.Extra("mpMaxPlayers", "Max players").UiCaps());
            Set("mpDebugLabel", Localization.Extra("mpDebugMenu", "Debug menu").UiCaps());
            Set("mpDebugOff", Localization.Extra("mpDebugOff", "Off").UiCaps());
            Set("mpDebugOn", Localization.Extra("mpDebugAllowed", "Allowed").UiCaps());
            Set("mpPvpLabel", Localization.Extra("mpCombat", "Combat").UiCaps());
            Set("mpPvpOff", Localization.Extra("mpPve", "PvE").UiCaps());
            Set("mpPvpOn", Localization.Extra("mpPvp", "PvP").UiCaps());
            Set("mpWorldLabel", Localization.Extra("mpWorld", "World").UiCaps());
            Set("mpWorldFresh", Localization.Extra("mpWorldFresh", "Fresh").UiCaps());
            Set("mpWorldPersistent", Localization.Extra("mpWorldPersistent", "Persistent").UiCaps());
            Set("mpCoopStrengthLabel", Localization.Extra("mpCoopStrength", "Enemy strength per player").UiCaps());
            Set("mpCoopStrength0", Localization.Extra("mpDebugOff", "Off").UiCaps());
            foreach (int pct in GoF2Remake.Data.CoopCampaign.StrengthChoices)
                if (pct > 0) Set("mpCoopStrength" + pct, "+" + pct + "%");
            Set("mpCoopSpawnsLabel", Localization.Extra("mpCoopSpawns", "Enemy ships per player").UiCaps());
            Set("mpCoopSpawns0", Localization.Extra("mpDebugOff", "Off").UiCaps());
            foreach (int pct in GoF2Remake.Data.CoopCampaign.SpawnChoices)
                if (pct > 0) Set("mpCoopSpawns" + pct, "+" + pct + "%");
            Set("mpCoopRewardsLabel", Localization.Extra("mpCoopRewards", "Story credits").UiCaps());
            Set("mpCoopRewardsShared", Localization.Extra("mpCoopRewardsShared", "Shared").UiCaps());
            Set("mpCoopRewardsFull", Localization.Extra("mpCoopRewardsFull", "Each in full").UiCaps());
            Set("mpCoopKaamoLabel", Localization.Get(78).UiCaps());   // the new game's Kaamo Club texts, already in every language
            Set("mpCoopKaamoOwned", Localization.Extra("kaamoOwned", "Owned from the start").UiCaps());
            Set("mpCoopKaamoBuy", Localization.Extra("kaamoNotOwned", "Buy it in-game").UiCaps());
            Set("mpModsOff", Localization.Extra("mpDebugOff", "Off").UiCaps());
            Set("mpModsOn", Localization.Extra("mpDebugAllowed", "Allowed").UiCaps());
            ApplyHostMods();
            if (mpJoinPassword != null) mpJoinPassword.textEdition.placeholder = Localization.Extra("mpJoinPasswordHint", "Password");
            Set("mpPortLabel", Localization.Extra("mpPortLabel", "Port").UiCaps());
            Set("mpHost", Localization.Extra("mpHost", "Host").UiCaps());
            Set("mpJoinTitle", Localization.Extra("mpBrowserTitle", "Server browser").UiCaps());
            Set("mpJoinText", Localization.Extra("mpJoinCodeLabel", "Or join with a code or an address").UiCaps());
            if (mpAddress != null) mpAddress.textEdition.placeholder = "ABC123  /  192.168.1.20";
            Set("mpJoin", Localization.Extra("mpJoin", "Join").UiCaps());
            ApplyPanelMode();   // the Co-op campaign screen's own title and texts
            ApplySessionTexts();   // the Session settings button and window

            Set("campaignTitle", T(103));
            Set("debugTitle", Localization.Extra("debugTitle", "Debug").UiCaps());
            Set("debugBack", "‹  " + T(170));
            Set("debugCheatsTitle", Localization.Extra("debugCheats", "Cheats").UiCaps());
            Set("debugNote", Localization.Extra("debugNote", "Credits, repairs, ammo and more: the Debug page of the pause and station menus."));
            foreach (var c in debugControls) c.Refresh();
            Set("debugMissionsTitle", Localization.Extra("missionSelect", "Start at mission").UiCaps());
            if (missionFilter != null) missionFilter.textEdition.placeholder = Localization.Extra("missionSearch", "Search: a step number, a station, a word...");
            Set("difficultyTitle", Localization.Extra("newGameTitle", "New game").UiCaps());   // remake: the New game page (was 517)
            Set("difficultyAdditional", Localization.Extra("newGameQuick", "Main choices"));
            Set("easyLabel", T(518));
            Set("easyDesc", Localization.Extra("easyDesc", "Weaker enemies in smaller groups."));
            Set("normalLabel", T(519));
            Set("normalDesc", Localization.Extra("normalDesc", "The classic Galaxy on Fire 2 experience."));
            Set("hardLabel", T(520));
            Set("hardDesc", Localization.Extra("hardDesc", "Tougher enemies in bigger groups; the economy as on Normal."));
            Set("gameOptionsTitle", Localization.Extra("newGameAllRules", "All rules").UiCaps());
            Set("gameOptionsStartLabel", Localization.Extra("newGameDone", "Done").UiCaps());
            Set("remakeOptionsTitle", Localization.Extra("remakeOptionsTitle", "Remake options").UiCaps());
            Set("remakeOptionsStartLabel", Localization.Extra("gameOptionsStart", "Start game").UiCaps());
            RefreshEconomyToggle();
            RefreshKaamoToggle();
            RefreshHardcoreToggle();
            RefreshMedalsToggle();
            RefreshTutorialToggle();
            RefreshSavedRuleToggles();
            Set("extremeLabel", T(25));
            Set("extremeDesc", Localization.Extra("extremeDesc", "For veterans: tougher enemies and a harsher economy."));
            Set("loadTitle", T(29));
            Set("exportSavesButton", Localization.Extra("exportSaves", "Export saves").UiCaps());
            Set("importSavesButton", Localization.Extra("importSaves", "Import saves").UiCaps());
            Set("importOriginalButton", Localization.Extra("importOriginalSave", "Import original save").UiCaps());
            Set("exportOriginalButton", Localization.Extra("exportOriginalSaves", "Export for original game").UiCaps());
            // Without a file dialog or picker (Linux) the files go to and come from the Transfer folder: shown under the buttons.
            var transferNote = root.Q<Label>("saveTransferNote");
            if (transferNote != null)
                transferNote.text = SaveTransfer.HasFileDialog || SavesPicker ? ""
                    : Localization.Extra("saveTransferFolder", "Exported saves go to, and are imported from:") + " " + SaveTransfer.TransferFolder;
            ApplyLoadPanelMode();   // the title and the rows of the Load panel or the co-op save picker
            Set("optionsTitle", T(31));
            Set("tabSound", OptionsCatalog.PageTitle(OptionPage.Sound).UiCaps());
            Set("tabGraphics", OptionsCatalog.PageTitle(OptionPage.Graphics).UiCaps());
            Set("tabControls", OptionsCatalog.PageTitle(OptionPage.Controls).UiCaps());
            Set("tabBindings", OptionsCatalog.PageTitle(OptionPage.Bindings).UiCaps());
            Set("tabTools", OptionsCatalog.PageTitle(OptionPage.Tools).UiCaps());
            Set("tabGameplay", OptionsCatalog.PageTitle(OptionPage.Gameplay).UiCaps());
            Set("tabCosmetics", OptionsCatalog.PageTitle(OptionPage.Cosmetics).UiCaps());
            Set("tabAccessibility", OptionsCatalog.PageTitle(OptionPage.Accessibility).UiCaps());
            Set("tabLanguage", T(0));
            Set("optionsDefaults", T(497));
            Set("optionsApply", OptionsCatalog.ApplyLabel.UiCaps());
            Set("aboutTitle", T(43));
            Set("dialogYes", T(134));
            Set("dialogNo", T(135));

            foreach (var c in optionControls) c.Refresh();
            foreach (var section in optionSections) section.Refresh();
            foreach (var b in root.Q("languageList").Query<Button>().ToList())
                b.EnableInClassList("language-button--active", b.name == "lang_" + Localization.Language);

            UpdatePressAnyKey();
            versionLabel.text = VersionText;
            RefreshUpdateButton();
            hintLabel.text = Localization.Extra("hint", "↑ ↓  NAVIGATE     ENTER  SELECT     ESC  " + T(170));
            var aboutText = root.Q<Label>("aboutText");
            aboutText.text = $"{VersionText}\n\n{AboutText.Get()}\n\n{Localization.Get(48)}";
            AboutText.Hook(aboutText);
        }

        /// <summary>The Options panel (a player's report; the in-game Options' rules, OptionsView): up / down walk the active
        /// tab, the active page's items and the footer (Back and Default settings as one row), stopping at the ends; left /
        /// right switch tabs on the tab row, flip a toggle (sliders, choices and bindings step themselves, above), move
        /// between the language buttons and between the footer's buttons, and leave the other rows alone. Before, the whole
        /// panel was one list: down stepped through the tabs, right ran on to the next row. LB / RB (Q / E) switch tabs
        /// anywhere (UpdateOptionTabs), A on a tab goes into it. False: not this panel, or a dialog is open.</summary>
        bool NavigateOptions(NavigationMoveEvent e, VisualElement focused)
        {
            if (dialog.ClassListContains("dialog-backdrop--shown")) return false;
            if (!panels.TryGetValue("optionsPanel", out var panel) || openPanel != panel) return false;
            var activeTab = ActiveOptionsTab();
            var items = OptionPageItems();
            var footer = Focusables(panel.Q(className: "options-footer"));
            bool onTab = focused is Button fb && OptionsTabPage(fb) != null;
            bool inFooter = focused != null && footer.Contains(focused);
            int i = focused != null ? items.IndexOf(focused) : -1;
            bool languagePage = currentOptionsPage == "languagePage";
            VisualElement to = focused;
            switch (e.direction)
            {
                case NavigationMoveEvent.Direction.Down:
                    if (onTab) to = items.Count > 0 ? items[0] : footer.Count > 0 ? footer[0] : focused;
                    else if (i >= 0)
                    {
                        var below = languagePage ? SpatialNav.Next(items, focused, 0, 1) : i + 1 < items.Count ? items[i + 1] : null;
                        to = below ?? (footer.Count > 0 ? footer[0] : focused);
                    }
                    else if (!inFooter) to = activeTab;   // nothing of this page had the focus
                    break;
                case NavigationMoveEvent.Direction.Up:
                    if (inFooter) to = items.Count > 0 ? items[items.Count - 1] : activeTab;
                    else if (i >= 0)
                    {
                        var above = languagePage ? SpatialNav.Next(items, focused, 0, -1) : i > 0 ? items[i - 1] : null;
                        to = above ?? activeTab;
                    }
                    else if (!onTab) to = activeTab;
                    break;
                case NavigationMoveEvent.Direction.Left:
                case NavigationMoveEvent.Direction.Right:
                {
                    int dir = e.direction == NavigationMoveEvent.Direction.Left ? -1 : 1;
                    if (onTab) { StepOptionsTab(dir, false); return Swallow(e); }
                    if (inFooter) to = footer[Mathf.Clamp(footer.IndexOf(focused) + dir, 0, footer.Count - 1)];
                    else if (focused is Toggle) optionControls.Find(c => c.Field == focused)?.Step(dir);
                    else if (languagePage && focused is Button && i >= 0) to = SpatialNav.Next(items, focused, dir, 0) ?? focused;
                    break;
                }
                default:
                    return false;
            }
            if (to != null && to != focused) Select(to);
            return Swallow(e);
        }

        /// <summary>The page an Options tab button shows (null: not a tab).</summary>
        static string OptionsTabPage(Button b)
        {
            if (b == null) return null;
            foreach (var (tab, page) in OptionPages) if (b.name == tab) return page;
            return null;
        }

        Button ActiveOptionsTab()
        {
            foreach (var (tab, page) in OptionPages) if (page == currentOptionsPage) return root.Q<Button>(tab);
            return null;
        }

        /// <summary>What the keys walk on the active Options page, top to bottom (a greyed-out row not).</summary>
        List<VisualElement> OptionPageItems()
        {
            var page = root.Q(currentOptionsPage);
            return page != null ? Focusables(page, scopeShown: true) : new List<VisualElement>();
        }

        /// <summary>The Options tab beside the active one, wrapping round (LB / RB, Q / E, left / right on the tab row). The focus
        /// goes with it: to the new tab from the tab row, else to the new page's first item.</summary>
        void StepOptionsTab(int dir, bool intoPage)
        {
            int at = 0;
            for (int k = 0; k < OptionPages.Length; k++) if (OptionPages[k].page == currentOptionsPage) at = k;
            var (tab, page) = OptionPages[((at + dir) % OptionPages.Length + OptionPages.Length) % OptionPages.Length];
            SelectTab(page);
            var tabButton = root.Q<Button>(tab);
            Select(tabButton);
            if (intoPage) FocusPageStart(tabButton);
        }

        /// <summary>The active page's first item takes the focus once the page is laid out (a page just shown has no layout
        /// in this frame, so its items don't count as shown yet); the tab keeps it meanwhile, and when the page has none.</summary>
        void FocusPageStart(Button tab)
        {
            string page = currentOptionsPage;
            root.schedule.Execute(() =>
            {
                if (currentOptionsPage != page || !panels.TryGetValue("optionsPanel", out var panel) || openPanel != panel) return;
                var first = OptionPageItems().Find(v => true);
                if (first != null && root.focusController?.focusedElement == tab) Select(first);
            }).ExecuteLater(1);
        }

        /// <summary>LB / RB (Q / E) on the Options panel switch tabs, like the in-game Options and the hangar's (they did
        /// nothing here). Not with both shoulders held (the Debug panel's LB + RB).</summary>
        void UpdateOptionTabs(Gamepad pad)
        {
            if (screen != MenuState.Menu || dialog.ClassListContains("dialog-backdrop--shown")) return;
            if (!panels.TryGetValue("optionsPanel", out var panel) || openPanel != panel) return;
            var kb = Keyboard.current;
            int dir = 0;
            if (pad != null && pad.leftShoulder.wasPressedThisFrame && !pad.rightShoulder.isPressed) dir = -1;
            else if (pad != null && pad.rightShoulder.wasPressedThisFrame && !pad.leftShoulder.isPressed) dir = 1;
            else if (kb != null && kb.qKey.wasPressedThisFrame) dir = -1;
            else if (kb != null && kb.eKey.wasPressedThisFrame) dir = 1;
            if (dir == 0) return;
            var focused = root.focusController?.focusedElement as VisualElement;
            StepOptionsTab(dir, !(focused is Button b && OptionsTabPage(b) != null));
        }
    }
}
