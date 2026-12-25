// MainMenuNewGame.cs
// Part of MainMenu: the new game flow: the campaign cards and the mods' campaigns, difficulty, economy, the game options
// (hardcore, New Game+, Kaamo Club, tutorials, capital ships, the mods' option cards) and BeginGame.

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
        /// <summary>A mod's card, like the campaign cards (290 x 448 art, the hover art fading in while selected, scaled with
        /// them): its art cropped to the card, and unless the art has its own title, the name on a plate at the foot.</summary>
        static Button ModCard(Texture2D art, Texture2D hover, bool showTitle, string title, string subtitle)
        {
            var b = new Button();
            b.AddToClassList("campaign-card");
            b.AddToClassList("mod-card");
            var a = new VisualElement { pickingMode = PickingMode.Ignore };
            a.AddToClassList("card-art");
            a.AddToClassList("mod-card__art");
            if (art != null) a.style.backgroundImage = new StyleBackground(art);
            b.Add(a);
            if (hover != null)
            {
                var h = new VisualElement { pickingMode = PickingMode.Ignore };
                h.AddToClassList("card-art");
                h.AddToClassList("card-art-hover");
                h.AddToClassList("mod-card__art");
                h.style.backgroundImage = new StyleBackground(hover);
                b.Add(h);
            }
            if (showTitle || art == null)
            {
                var plate = new VisualElement { pickingMode = PickingMode.Ignore };
                plate.AddToClassList("mod-card__plate");
                var t = new Label(title.UiCaps()) { pickingMode = PickingMode.Ignore };
                t.AddToClassList("mod-card__title");
                t.AddToClassList("gof-semibold");
                plate.Add(t);
                if (!string.IsNullOrEmpty(subtitle))
                {
                    var st = new Label(subtitle) { pickingMode = PickingMode.Ignore };
                    st.AddToClassList("mod-card__sub");
                    plate.Add(st);
                }
                b.Add(plate);
            }
            return b;
        }

        /// <summary>The mods' campaigns (Modding.ModCampaigns) as cards after the three campaign cards, picked the same way;
        /// built anew each time the panel opens (the mods change in the menu). Four or five cards shrink to fit the row, more
        /// scroll sideways.</summary>
        void RefreshModCampaigns()
        {
            var panel = panels["campaignPanel"];
            var row = panel.Q(className: "card-row");
            if (row == null) return;
            if (campaignCardScroll == null || !panel.Contains(campaignCardScroll))   // made again after a UI reload
            {
                // The row goes into a sideways scroll view (it only scrolls with more than five cards).
                campaignCardScroll = new ScrollView(ScrollViewMode.Horizontal);
                campaignCardScroll.AddToClassList("card-scroll");
                campaignCardScroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                campaignCardScroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                row.parent.Insert(row.parent.IndexOf(row), campaignCardScroll);
                campaignCardScroll.Add(row);
                new DragScroll(campaignCardScroll);   // a drag scrolls the cards sideways
            }
            row.Query(className: "mod-card").ForEach(e => e.RemoveFromHierarchy());
            // The mods' DLCs first, right after Supernova, in their play order (ModDlcs: the Mods browser's DLC place).
            var dlcs = Modding.ModDlcs.All();
            for (int k = 0; k < dlcs.Count; k++)
            {
                var def = dlcs[k];
                var b = ModCard(Modding.ModDlcs.Image(def), Modding.ModDlcs.ImageHover(def), def.showTitle, def.Name,
                                string.Format(Localization.Extra("modDlcCard", "DLC {0}  ·  a mod: {1}"), k + 1, def.mod.Name));
                b.AddToClassList("dlc-card");
                b.tooltip = def.Description;
                b.RegisterCallback<PointerDownEvent>(_ => Play(buttonPush), TrickleDown.TrickleDown);
                b.clicked += () => { Play(buttonRelease); PickDlc(def); };
                b.RegisterCallback<FocusInEvent>(_ => campaignCardScroll.ScrollTo(b));
                HookFocusSound(b);
                row.Add(b);
            }
            var all = Modding.ModCampaigns.All();
            foreach (var c in all)
            {
                var def = c;
                var b = ModCard(Modding.ModCampaigns.Image(def), Modding.ModCampaigns.ImageHover(def), def.showTitle, def.Name,
                                string.Format(Localization.Extra("modCampaignBy", "a mod: {0}"), def.mod.Name));
                b.tooltip = def.Description;
                b.RegisterCallback<PointerDownEvent>(_ => Play(buttonPush), TrickleDown.TrickleDown);
                b.clicked += () => { Play(buttonRelease); PickModCampaign(def); };
                b.RegisterCallback<FocusInEvent>(_ => campaignCardScroll.ScrollTo(b));
                HookFocusSound(b);
                row.Add(b);
            }
            int n = 3 + dlcs.Count + all.Count;
            row.EnableInClassList("card-row--4", n == 4);
            row.EnableInClassList("card-row--many", n >= 5);
        }

        /// <summary>Remake mods: the mods' new-game options (Modding.ModGameOptions) as cards like the campaign cards, in a
        /// column beside the game options' toggles (the panel widens for them); a card toggles its option for this new game
        /// (remembered for the next one).</summary>
        void RefreshModOptions()
        {
            var panel = panels["gameOptionsPanel"];
            if (modOptionCards == null || !panel.Contains(modOptionCards))   // made again after a UI reload
            {
                // The toggles into a left column, the cards in a right one that scrolls sideways; Start under both.
                var body = new VisualElement();
                body.AddToClassList("game-options-body");
                var left = new ScrollView(ScrollViewMode.Vertical);
                left.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                new DragScroll(left);
                left.RegisterCallback<FocusInEvent>(ev => { if (ev.target is VisualElement row) left.ScrollTo(row); });
                left.name = "campaignOptionsScroll";
                left.AddToClassList("game-options-left");
                var anchor = panel.Q("gameOptionsStart");
                anchor.parent.Insert(anchor.parent.IndexOf(anchor), body);
                // Every toggle of this panel and of the old Remake options page, in the UXML's order: a name list here
                // left out the rules added after it (Station facilities).
                var rules = panel.Query<Button>(className: "choice-button--toggle").ToList();
                rules.AddRange(panels["remakeOptionsPanel"].Query<Button>(className: "choice-button--toggle").ToList());
                foreach (var e in rules) left.Add(e);
                // Remake (the user's wish 2026-12-01): every gameplay change of the remake too, the Gameplay tab's Experience
                // row and its Game Rules rows built from OptionsCatalog like that tab, so a rule added there shows here by
                // itself. They are this install's settings, not the save's: opening New game leaves them as they are.
                gameplayRulesHeading = new Label { pickingMode = PickingMode.Ignore };
                gameplayRulesHeading.AddToClassList("options-section-title");
                gameplayRulesHeading.AddToClassList("gof-semibold");
                left.Add(gameplayRulesHeading);
                gameplayRuleControls.Clear();
                foreach (var def in OptionsCatalog.All())
                {
                    if (def.inGameOnly || def.page != OptionPage.Gameplay
                        || (def.section != OptionSection.GameRules && def.id != "gameplayExperience")) continue;
                    var c = new OptionControl(def);
                    c.Field.AddToClassList("option-row");
                    HookFocusSound(c.Field);
                    if (def.kind == OptionKind.Choice || def.kind == OptionKind.Toggle) c.Changed += () => Play(buttonRelease);
                    c.Changed += () =>
                    {
                        // (rules depend on each other, and the Options tab shows the same settings)
                        foreach (var o in gameplayRuleControls) if (o != c) o.Refresh();
                        foreach (var o in optionControls) o.Refresh();
                        if (def.id == "gameplayExperience" && !Settings.CustomGameplayExperience)
                        {
                            remakeRulesNext = Settings.CaptureCampaignOptions(remakeRulesNext - Settings.CampaignOptionTags);
                            RefreshSavedRuleToggles();
                        }
                        else RefreshNewGamePage();
                    };
                    left.Add(c.Root);
                    gameplayRuleControls.Add(c);
                }
                body.Add(left);
                var right = new VisualElement();
                right.AddToClassList("mod-option-column");
                modOptionCards = new ScrollView(ScrollViewMode.Horizontal);
                modOptionCards.AddToClassList("mod-option-cards");
                modOptionCards.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
                modOptionCards.verticalScrollerVisibility = ScrollerVisibility.Hidden;
                modOptionCards.mouseWheelScrollSize = 120f;
                right.Add(modOptionCards);
                modOptionHint = new Label { pickingMode = PickingMode.Ignore };
                modOptionHint.AddToClassList("mod-option-hint");
                right.Add(modOptionHint);
                body.Add(right);
                new DragScroll(modOptionCards);   // a drag (mouse or finger) scrolls the cards sideways
            }
            RefreshSavedRuleToggles();
            gameplayRulesHeading.text = OptionsCatalog.PageTitle(OptionPage.Gameplay).UiCaps();
            foreach (var c in gameplayRuleControls) c.Refresh();   // (changed in Options since, or a new language)
            modOptionCards.Clear();
            var all = Modding.ModGameOptions.Cards();
            modOptionCards.parent.style.display = all.Count > 0 ? DisplayStyle.Flex : DisplayStyle.None;
            panel.EnableInClassList("panel--wide", all.Count > 0);
            // Two cards show at a time; more scroll sideways (a drag, the wheel, or the focus moving onto one).
            modOptionHint.style.display = all.Count > 2 ? DisplayStyle.Flex : DisplayStyle.None;
            modOptionHint.text = string.Format(Localization.Extra("modOptionsMore", "{0} options  ·  scroll for more"), all.Count);
            foreach (var o in all)
            {
                var def = o;
                var b = ModCard(Modding.ModGameOptions.Image(def), Modding.ModGameOptions.ImageHover(def), def.showTitle, def.Name,
                                string.Format(Localization.Extra("modCampaignBy", "a mod: {0}"), def.mod.Name));
                b.AddToClassList("mod-option-card");
                b.tooltip = def.Description;
                var badge = new Label { pickingMode = PickingMode.Ignore };
                badge.AddToClassList("mod-option-card__badge");
                badge.AddToClassList("gof-semibold");
                b.Add(badge);
                void Show()
                {
                    bool on = Modding.ModGameOptions.Chosen(def);
                    b.EnableInClassList("mod-option-card--on", on);
                    badge.text = (on ? Localization.Extra("modOptionOn", "On") : Localization.Extra("modOptionOff", "Off")).UiCaps();
                }
                Show();
                b.RegisterCallback<PointerDownEvent>(_ => Play(buttonPush), TrickleDown.TrickleDown);
                b.clicked += () => { Play(buttonRelease); Modding.ModGameOptions.SetChosen(def, !Modding.ModGameOptions.Chosen(def)); Show(); };
                b.RegisterCallback<FocusInEvent>(_ => modOptionCards.ScrollTo(b));
                HookFocusSound(b);
                modOptionCards.Add(b);
            }
        }

        /// <summary>A mod DLC's card: a game at the end of the whole story with the DLC's quest (ModDlcs.Start).</summary>
        void PickDlc(Modding.ModDlcs.Def d)
        {
            pendingDlc = d;
            pendingModCampaign = null;
            pendingCampaign = Campaign.Supernova;
            pendingStartIndex = -1;
            OpenDifficultyForNewGame();
        }

        void PickModCampaign(Modding.ModCampaigns.Def c)
        {
            pendingDlc = null;
            pendingModCampaign = c;
            pendingCampaign = Campaign.GalaxyOnFire2;
            pendingStartIndex = -1;
            OpenDifficultyForNewGame();
        }

        void PickCampaign(Campaign c)
        {
            pendingModCampaign = null;
            pendingDlc = null;
            pendingCampaign = c;
            pendingStartIndex = -1;
            OpenDifficultyForNewGame();
        }

        readonly List<OptionControl> gameplayRuleControls = new List<OptionControl>();
        Label gameplayRulesHeading;
        bool kaamoVipNext, tutorialsNext, autocompleteNext, cloakBayNext;
        int kaamoStackLimitNext = 1;
        RuleSet remakeRulesNext = RuleSet.Empty;

        void RefreshKaamoRules()
        {
            root.Q<Label>("kaamoStackingDesc").text = kaamoStackLimitNext switch
            {
                0 => Localization.Extra("kaamoUpgradeRulesOffHelp", "Ship upgrades are disabled and upgrade dealers do not appear."),
                1 => Localization.Extra("kaamoUpgradeRulesOriginalHelp", "Original rules. One upgrade of each type per ship."),
                _ => string.Format(Localization.Extra("kaamoStackingHelp",
                    "Kaamo Club upgrades can be fitted again, each level twice the price, up to level {0}."), kaamoStackLimitNext)
            };
            root.Q<Label>("kaamoVipDesc").text = Localization.Extra("kaamoVipOptionHelp",
                "The VIP Card gives 20% off ship upgrades by Kaamo mechanics. Buy at the club for 1 million credits.");
            root.Q<Button>("kaamoStackingToggle").EnableInClassList("choice-button--on", kaamoStackLimitNext != 1);
            root.Q<Label>("kaamoStackingLabel").text = (Localization.Extra("kaamoUpgradeRules", "Kaamo Club upgrades") + ": " +
                (kaamoStackLimitNext == 0 ? Localization.Extra("kaamoVipOff", "Off") : kaamoStackLimitNext.ToString())).UiCaps();
            if (kaamoStackLimitNext == 0) kaamoVipNext = false;
            var vip = root.Q<Button>("kaamoVipToggle");
            vip.SetEnabled(kaamoStackLimitNext != 0);
            vip.EnableInClassList("choice-button--unavailable", kaamoStackLimitNext == 0);
            vip.EnableInClassList("choice-button--on", kaamoVipNext);
            root.Q<Label>("kaamoVipLabel").text = (Localization.Extra("kaamoVip", "Kaamo Club VIP Card") + ": " +
                (kaamoVipNext ? Localization.Extra("kaamoVipCard", "Buy at the club") : Localization.Extra("kaamoVipOff", "Off"))).UiCaps();
        }

        /// <summary>The New game page with the original's rules and Normal picked: every choice starts as the original's.</summary>
        void OpenDifficultyForNewGame()
        {
            hardcoreNext = tutorialsNext = false;
            RefreshHardcoreToggle();
            RefreshTutorialToggle();
            ResetGameRules();
            pendingDifficulty = Session.DifficultyNormal;
            OpenPanel("difficultyPanel");
        }

        /// <summary>Remake (the new game's rework): picking a difficulty marks it (Start begins the game); it used to go on to
        /// the next page and reset the rules there.</summary>
        void PickDifficulty(float difficulty)
        {
            pendingDifficulty = difficulty;
            RefreshNewGamePage();
        }

        void ResetGameRules()
        {
            remakeRulesNext = Settings.CaptureCampaignOptions(SavedGameRules.None);
            autocompleteNext = cloakBayNext = false;
            kaamoStackLimitNext = 1;
            kaamoVipNext = false;
            noMedalsNext = false;   // likewise
            RefreshMedalsToggle();
            pendingEconomy = pendingModCampaign?.economy ?? Economy.Default;
            RefreshEconomyToggle();
            RefreshSavedRuleToggles();
            RefreshKaamoRules();
            RefreshModOptions();   // remake mods: their new-game options
        }

        /// <summary>The New game page: the picked difficulty marked with its text under the row, the quick choices, how many
        /// of the other rules differ from the original game's, and Start's line.</summary>
        void RefreshNewGamePage()
        {
            var page = panels.TryGetValue("difficultyPanel", out var p) ? p : null;
            if (page == null) return;
            string X(string key, string fallback) => Localization.Extra(key, fallback);
            var picks = new (string id, float d)[] { ("easy", Session.DifficultyEasy), ("normal", Session.DifficultyNormal), ("hard", Session.DifficultyHard), ("extreme", Session.DifficultyExtreme) };
            foreach (var (id, d) in picks)
            {
                bool on = Mathf.Approximately(d, pendingDifficulty);
                page.Q<Button>(id + "Button")?.EnableInClassList("choice-button--on", on);
                if (on && page.Q<Label>("difficultyDesc") is Label desc) desc.text = page.Q<Label>(id + "Desc")?.text ?? "";
            }
            bool allRemake = remakeRulesNext.HasAll(SavedGameRules.RemakeContent);
            int remakeOn = (remakeRulesNext & SavedGameRules.RemakeContent).Count, remakeAll = SavedGameRules.RemakeContent.Count;
            string remakeValue = remakeOn == 0 ? X("off", "Off") : allRemake ? X("on", "On") : string.Format(X("newGameSome", "{0} of {1}"), remakeOn, remakeAll);
            page.Q<Button>("remakeQuickToggle")?.EnableInClassList("choice-button--on", remakeOn > 0);
            if (page.Q<Label>("remakeQuickLabel") is Label rl) rl.text = (X("newGameRemakeExtras", "Remake extras") + ": " + remakeValue).UiCaps();
            if (page.Q<Label>("remakeQuickDesc") is Label rd) rd.text = X("newGameRemakeExtrasHelp", "Pirate outposts, capital ships, derelicts and more.");
            // the user's wish (2026-11-29): one short line each here; the All rules page keeps the long ones
            if (page.Q<Label>("hardcoreDesc") is Label hd) hd.text = X("newGameHardcoreShort", "One life: losing your ship ends the game.");
            if (page.Q<Label>("tutorialDesc") is Label td) td.text = X("newGameTutorialShort", "Help popups the first time.");
            bool crew = remakeRulesNext.HasAny(SavedGameRules.Crew);
            page.Q<Button>("crewQuickToggle")?.EnableInClassList("choice-button--on", crew);
            if (page.Q<Label>("crewQuickLabel") is Label cl) cl.text = (X("crew", "Crew") + ": " + (crew ? X("on", "On") : X("off", "Off"))).UiCaps();
            if (page.Q<Label>("crewQuickDesc") is Label cd) cd.text = X("crewShortHelp", "Pilots who stay, grow and can die.");
            int changed = (remakeRulesNext - SavedGameRules.Tutorials - Settings.CampaignOptionTags).Count + Settings.CampaignOptionsChanged(remakeRulesNext);
            if (autocompleteNext) changed++;
            if (cloakBayNext) changed++;
            if (!KaamoFromStart) changed++;   // owned from the start is the original's (resetGame with the expansion bought)
            if (kaamoStackLimitNext != 1) changed++;
            if (kaamoVipNext) changed++;
            if (noMedalsNext) changed++;
            if (pendingEconomy != (pendingModCampaign?.economy ?? Economy.Default)) changed++;
            foreach (var o in Modding.ModGameOptions.Cards()) if (Modding.ModGameOptions.Chosen(o)) changed++;
            changed += Settings.GameplayRulesChanged();
            if (page.Q<Label>("moreRulesLabel") is Label ml) ml.text = X("newGameAllRules", "All rules").UiCaps();
            if (page.Q<Label>("moreRulesDesc") is Label md)
                md.text = changed == 0 ? X("newGameAllRulesNone", "Everything as in the original.")
                                       : string.Format(X("newGameAllRulesSome", "{0} changed from the original."), changed);
            if (page.Q<Label>("newGameStartLabel") is Label sl) sl.text = X("gameOptionsStart", "Start game").UiCaps();
            if (page.Q<Label>("newGameStartDesc") is Label sd)
                sd.text = Session.DifficultyName(pendingDifficulty) + (hardcoreNext ? " / " + X("hardcoreTitle", "Hardcore") : "");
        }

        void RefreshEconomyToggle()
        {
            bool android = pendingEconomy == Economy.Android;
            var button = root.Q<Button>("economyToggle");
            button.SetEnabled(pendingModCampaign?.economy == null);
            button.EnableInClassList("choice-button--on", android);
            string type = android ? "Android" : Localization.Extra("economyClassicType", "Classic");
            root.Q<Label>("economyTypeLabel").text = (Localization.Extra("economyType", "Economy") + ": " + type).UiCaps();
            root.Q<Label>("economyTypeDesc").text = android
                ? Localization.Extra("economyAndroidDesc", "Android prices: dearer goods and gear, bigger blueprints, cheaper ships.")
                : Localization.Extra("economyDefaultDesc", "PC / Mac / iPhone prices: cheaper goods and blueprints, dearer ships.");
            root.Q<Label>("remakeOptionsStartDesc").text = Session.DifficultyName(pendingDifficulty)
                + (hardcoreNext ? " / " + Localization.Extra("hardcoreTitle", "Hardcore") : "");
        }

        void RefreshHardcoreToggle()
        {
            var b = root.Q<Button>("hardcoreToggle");
            if (b == null) return;
            b.EnableInClassList("choice-button--on", hardcoreNext);
            var label = root.Q<Label>("hardcoreLabel");
            if (label != null)
                label.text = $"{Localization.Extra("hardcoreTitle", "Hardcore")}: {(hardcoreNext ? Localization.Extra("hardcoreOn", "Permadeath") : Localization.Extra("hardcoreOff", "Off"))}".UiCaps();
            var desc = root.Q<Label>("hardcoreDesc");
            if (desc != null)
                desc.text = Localization.Extra("hardcoreDesc",
                    "One life: saves only on docking; if your ship is destroyed, this game's saves are deleted.");
        }

        /// <summary>Remake (a player's request 2026-11-04): medals on (the original) or none in this game (Session.NoMedals):
        /// no medals, toasts or Medals tab, the VoidX with the main story won and the Specter / fireworks with the Supernova
        /// story finished (Achievements.VoidXUnlocked / SupernovaUnlocked).</summary>
        void RefreshMedalsToggle()
        {
            var b = root.Q<Button>("medalsToggle");
            if (b == null) return;
            b.EnableInClassList("choice-button--on", noMedalsNext);
            var label = root.Q<Label>("medalsLabel");
            if (label != null)
                label.text = $"{Localization.Extra("medalsTitle", "Medals")}: {(noMedalsNext ? Localization.Extra("off", "Off") : Localization.Extra("on", "On"))}".UiCaps();
            var desc = root.Q<Label>("medalsDesc");
            if (desc != null)
                desc.text = Localization.Extra("medalsDesc",
                    "Off: no medals in this game. The VoidX and wingmen who pay you to hire them become available after winning the main story; the Specter and fireworks after finishing Supernova.");
        }

        /// <summary>The Supernova Challenge's entry under the campaign cards (the remake's: the original offered it nowhere,
        /// supernova_challenge.md 1): its name (293) and the highscore (294) with the best kills (176), else the
        /// description's first paragraph (298).</summary>
        void RefreshChallenge()
        {
            var label = root.Q<Label>("challengeLabel");
            if (label != null) label.text = Localization.Get(293).UiCaps();
            var desc = root.Q<Label>("challengeDesc");
            if (desc == null) return;
            int best = SupernovaChallenge.Highscore;
            string intro = Localization.Get(298).Replace("\r\n", "\n");
            int cut = intro.IndexOf("\n\n", System.StringComparison.Ordinal);
            desc.text = best > 0
                ? $"{Localization.Get(294)}: {SupernovaChallenge.Digits(best)}  ·  {Localization.Get(176)}: {SupernovaChallenge.BestKills}"
                : cut > 0 ? intro.Substring(0, cut) : intro;
        }

        void RefreshNgPlus(bool rescan)
        {
            var b = root.Q<Button>("ngPlusToggle");
            if (b == null) return;
            if (rescan) { ngPlusSave = NewGamePlus.FindFinished(out _); newGamePlus = false; }
            b.style.display = ngPlusSave != null ? DisplayStyle.Flex : DisplayStyle.None;
            b.EnableInClassList("choice-button--on", newGamePlus);
            var label = root.Q<Label>("ngPlusLabel");
            if (label != null)
                label.text = $"{Localization.Extra("ngPlus", "New Game+")}: {(newGamePlus ? Localization.Extra("on", "On") : Localization.Extra("off", "Off"))}".UiCaps();
            var desc = root.Q<Label>("ngPlusDesc");
            if (desc != null && ngPlusSave != null)
                desc.text = string.Format(Localization.Extra("ngPlusDesc",
                    "Start again with your finished game's ({0}, {1}) credits, blueprints, medals and Kaamo Club."),
                    (Campaign)ngPlusSave.campaign switch { Campaign.Valkyrie => "Valkyrie", Campaign.Supernova => "Supernova", _ => "Galaxy on Fire 2" }, ItemInfo.Credits(ngPlusSave.credits));
        }

        void RefreshKaamoToggle()
        {
            var b = root.Q<Button>("kaamoToggle");
            if (b == null) return;
            bool on = KaamoFromStart;
            b.EnableInClassList("choice-button--on", !on);
            var label = root.Q<Label>("kaamoLabel");
            if (label != null)
                label.text = $"{Localization.Get(78)}: {(on ? Localization.Extra("kaamoOwned", "Owned from the start") : Localization.Extra("kaamoNotOwned", "Buy it in-game"))}".UiCaps();
            var desc = root.Q<Label>("kaamoDesc");
            if (desc != null)
                desc.text = on
                    ? Localization.Extra("kaamoDesc", "Own the Kaamo Club in Shima from the start.")
                    : string.Format(Localization.Extra("kaamoUnlockDesc",
                        "Break the siege at Kaamo, then buy the club for 30 million credits and 50 t of {0}."), GameNames.Item(KaamoClub.BuskatItem));
        }

        /// <summary>Remake: the tutorial popups (Settings.TutorialHints, also in Options > Gameplay) as a game option before the
        /// start (it was a question after the economy).</summary>
        void RefreshTutorialToggle()
        {
            var b = root.Q<Button>("tutorialToggle");
            if (b == null) return;
            bool on = tutorialsNext;
            b.EnableInClassList("choice-button--on", on);
            var label = root.Q<Label>("tutorialLabel");
            if (label != null)
                label.text = $"{Localization.Extra("tutorialTitle", "Tutorials")}: {(on ? Localization.Extra("tutorialOn", "On") : Localization.Extra("tutorialOff", "Off"))}".UiCaps();
            var desc = root.Q<Label>("tutorialDesc");
            if (desc != null)
                desc.text = Localization.Extra("tutorialDesc",
                    "Popups explain the controls, hangar, map and missions the first time.");
        }

        /// <summary>Remake (players' suggestion): the capital ship enhancements (Settings.CapitalShips, also in Options >
        /// Gameplay) as a game option before the start.</summary>
        void RefreshSavedRuleToggles()
        {
            string X(string key, string fallback) => Localization.Extra(key, fallback);
            void Refresh(string id, string title, string value, string description, bool enabled)
            {
                root.Q<Button>(id + "Toggle").EnableInClassList("choice-button--on", enabled);
                root.Q<Label>(id + "Label").text = (title + ": " + value).UiCaps();
                root.Q<Label>(id + "Desc").text = description;
            }
            string ToggleValue(bool on) => on ? X("on", "On") : X("off", "Off");
            RefreshRemakeRule(SavedGameRules.MountedAmmoCargo, "mountedAmmoCargo", "Mounted ammunition reserves cargo space", "Every 100 mounted secondary rounds reserve one tonne, rounded up. This choice belongs to this save.");
            RefreshRemakeRule(SavedGameRules.HullEmpResistance, "hullEmpResistance", "Hull-based EMP resistance", "NPC EMP capacity scales with hull and armor. Stronger ships recover faster. This choice belongs to this save.");
            RefreshRemakeRule(SavedGameRules.RandomEvents, "randomEvents", "Random events", "Now and then an orbit holds a pirate outpost or boss with a bounty, or a rare large event out beyond the station: fleet battles, raids, convoys, Void rifts. Join one by flying into it.");
            RefreshRandomEventParts();
            RefreshRemakeRule(SavedGameRules.CapitalShips, "capitalShips", "Capital ship enhancements", "Capital ships get escorts and stronger turrets. Carriers and Vossk battleships can be destroyed and docked at.");
            RefreshRemakeRule(SavedGameRules.ConflictZones, "conflictZones", "Conflict zones", "With capital ship enhancements: Terran and Vossk fleets fight in known systems, most often on their border, marked on the star map. Off: a battle now and then in any orbit.");
            RefreshRemakeRule(SavedGameRules.DerelictWrecks, "derelictWrecks", "Derelict freighters", "Dock with derelict freighters and hack them for cargo.");
            RefreshRemakeRule(SavedGameRules.KhadorSlipstream, "khadorSlipstream", "Khador Slipstream", "Khador offers the Slipstream blueprint on Thynome.");
            RefreshRemakeRule(SavedGameRules.StasisCradle, "stasisCradle", "Ka'ruuk stasis cradle", "Vossk shops sell the Ka'ruuk, which steadies volatile goods in the hold.");
            RefreshRemakeRule(SavedGameRules.GateTraffic, "gateTraffic", "Traffic through jumpgates", "Now and then ships come out of the orbit's jumpgate or leave through it, sometimes a freighter convoy with escorts. In multiplayer the setting of the player running the orbit counts.");
            RefreshRemakeRule(SavedGameRules.CargoSpoofer, "cargoSpoofer", "Cargo spoofers", "Shops in dangerous systems sell the Masquerade, which shows customs scans and other pilots a harmless cargo.");
            RefreshRemakeRule(SavedGameRules.Facilities, "facilities", "Station facilities", "Unlock slots and build facilities at stations that make goods, gear or credits; they wear down and need repairs. Off: the original game.");
            RefreshRemakeRule(SavedGameRules.Recapture, "recaptureMissions", "Recapture missions", "Bar visitors ask you to free capital ships pirates have hijacked by shooting down their turrets. Needs the capital ship enhancements.");
            RefreshRemakeRule(SavedGameRules.Crew, "crew", "Crew", "Keep bar pilots as your crew (three at most, hired guns included): buy and equip their ships, pay them by flight time; they level up, learn skills and can die for good. Off: the original's bar wingmen only.");
            Refresh("blueprintAutocomplete", X("blueprintAutocomplete", "Blueprint autocomplete"), ToggleValue(autocompleteNext),
                X("blueprintAutocompleteHelp", "Pay credits to supply missing blueprint ingredients where autocomplete is allowed."), autocompleteNext);
            Refresh("cloakBay", X("cloakBay", "Cloak bay"), ToggleValue(cloakBayNext),
                X("cloakBayHelp", "On the Specter and Scimitar a mounted cloak takes no equipment slot."), cloakBayNext);
            RefreshCampaignRuleCards();
            RefreshNewGamePage();
        }

        void RefreshRandomEventParts()
        {
            bool master = remakeRulesNext.HasAny(SavedGameRules.RandomEvents);
            void Refresh(string id, string title, string description, bool enabled)
            {
                var b = root.Q<Button>(id + "Toggle");
                if (b == null) return;
                b.SetEnabled(master);
                b.EnableInClassList("choice-button--on", enabled);
                root.Q<Label>(id + "Label").text = (title + ": " + (enabled ? Localization.Extra("on", "On") : Localization.Extra("off", "Off"))).UiCaps();
                root.Q<Label>(id + "Desc").text = description;
            }
            Refresh("pirateOutposts", Localization.Extra("pirateOutposts", "Pirate outposts and bosses"), Localization.Extra("pirateOutpostsHelp", "Pirate outposts and named pirate bosses can appear in dangerous or risky orbits."), SavedGameRules.RandomEventPart(remakeRulesNext, SavedGameRules.NoPirateOutposts, master));
            Refresh("pirateActivityBoard", Localization.Extra("pirateActivityBoard", "Pirate activity board"), Localization.Extra("pirateActivityBoardHelp", "The Missions window reports pirate sightings and bounties."), SavedGameRules.RandomEventPart(remakeRulesNext, SavedGameRules.NoPirateActivityBoard, master));
            Refresh("largeEvents", Localization.Extra("largeEvents", "Large random events"), Localization.Extra("largeEventsHelp", "Rare large events appear beyond stations: fleet battles, raids, convoys and Void rifts."), SavedGameRules.RandomEventPart(remakeRulesNext, SavedGameRules.NoLargeEvents, master));
        }

        void RefreshCampaignRuleCards()
        {
            var scroll = root.Q<ScrollView>("campaignOptionsScroll");
            if (scroll == null) return;
            var cards = scroll.Q("campaignGameplayChoices");
            if (cards == null)
            {
                cards = new VisualElement { name = "campaignGameplayChoices" };
                scroll.Insert(scroll.IndexOf(gameplayRulesHeading), cards);
            }
            cards.Clear();
            foreach (var def in OptionsCatalog.CampaignRuleOptions())
            {
                if (def.id == "crewCargoDrop" && !remakeRulesNext.HasAny(SavedGameRules.Crew)) continue;
                var values = def.choices?.Invoke() ?? new[] { Localization.Extra("off", "Off"), Localization.Extra("on", "On") };
                var card = new Button { name = def.id };
                card.AddToClassList("choice-button");
                card.AddToClassList("choice-button--toggle");
                var title = new Label { pickingMode = PickingMode.Ignore };
                title.AddToClassList("choice-title");
                title.AddToClassList("gof-semibold");
                var description = new Label(def.description?.Invoke()) { pickingMode = PickingMode.Ignore };
                description.AddToClassList("choice-desc");
                card.Add(title);
                card.Add(description);
                void Refresh()
                {
                    int selected = Settings.CampaignOption(remakeRulesNext, def.id);
                    title.text = (def.label() + ": " + values[selected]).UiCaps();
                    card.EnableInClassList("choice-button--on", selected != 0);
                }
                card.clicked += () =>
                {
                    int next = (Settings.CampaignOption(remakeRulesNext, def.id) + 1) % values.Length;
                    remakeRulesNext = Settings.WithCampaignOption(remakeRulesNext, def.id, next);
                    Play(buttonRelease);
                    Refresh();
                    RefreshNewGamePage();
                };
                HookFocusSound(card);
                Refresh();
                cards.Add(card);
            }
        }


        void RefreshRemakeRule(RuleSet rule, string id, string title, string help)
        {
            bool on = remakeRulesNext.HasAny(rule);
            root.Q<Button>(id + "Toggle").EnableInClassList("choice-button--on", on);
            root.Q<Label>(id + "Label").text = (Localization.Extra(id, title) + ": " +
                (on ? Localization.Extra("on", "On") : Localization.Extra("off", "Off"))).UiCaps();
            root.Q<Label>(id + "Desc").text = Localization.Extra(id + "Help", help);
        }

        void BeginGame(Economy economy)
        {
            if (!GoF2Remake.Multiplayer.NetGame.Active && Modding.ModPlayerInfrastructure.Current.PlayerIdentityEnabled)
            {
                singlePlayerIdentity = (race, portrait) =>
                {
                    var db = InitializeGame(economy);
                    Session.PlayerIdentityRace = race;
                    Session.PlayerIdentityPortrait = portrait;
                    StartSelectedGame(db);
                };
                BuildIdentitySetup();
                return;
            }
            StartSelectedGame(InitializeGame(economy));
        }

        Database InitializeGame(Economy economy)
        {
            Session.ResetNewGame();   // Status::resetGame: Phantom at Var Hastra (Mido)
            Session.GameRules = remakeRulesNext;
            Settings.TutorialHints = tutorialsNext;
            Settings.BlueprintAutocomplete = autocompleteNext;
            Settings.CloakBay = cloakBayNext;
            Session.Hardcore = hardcoreNext;   // remake: permadeath (a new RunId came with ResetNewGame)
            Session.NoMedals = noMedalsNext;   // remake: a game without medals (before the campaign start's add-on medals)
            Session.Campaign = pendingCampaign;
            Session.Difficulty = pendingDifficulty;
            Session.StackKaamoUpgrades = kaamoStackLimitNext > 1;
            Session.KaamoUpgradeLimit = kaamoStackLimitNext;
            Settings.KaamoVipMode = kaamoVipNext ? Settings.KaamoVipCard : Settings.KaamoVipOff;
            Session.Economy = economy;   // before the Database: it loads that economy's tables
            if (KaamoFromStart) Session.KaamoState = 3;   // resetGame with the expansion bought: the club owned, its storage empty
            Modding.ModGameOptions.ApplyChoices();   // remake mods: the options picked in the Game options panel
            // Remake mods (#313): the campaign is known before its database loads, so a script's "database" handler can tell.
            if (pendingModCampaign != null) Session.ModCampaign = pendingModCampaign.Id;
            return Database.Load();
        }

        void StartSelectedGame(Database db)
        {
            // Remake mods: a mod's campaign (Modding.ModCampaigns): its start, docked at its station; no GoF2 story.
            // Remake mods: a DLC (Modding.ModDlcs): the end of the whole story, then its quest.
            if (pendingDlc != null)
            {
                string dlcScene = Modding.ModDlcs.Start(db, pendingDlc, out string dlcError);
                if (dlcScene == null) { ShowNotice(pendingDlc.Name, dlcError); return; }
                StartCoroutine(Leave(dlcScene));
                return;
            }
            if (pendingModCampaign != null)
            {
                string modScene = Modding.ModCampaigns.Start(db, pendingModCampaign, out string error);
                if (modScene == null) { ShowNotice(pendingModCampaign.Name, error); return; }
                StartCoroutine(Leave(modScene));
                return;
            }
            // Remake: the mission select starts a new game at the chosen story step (Story.StartAtMission).
            if (pendingStartIndex >= 0) { StartCoroutine(Leave(Story.StartAtMission(db, pendingStartIndex))); return; }
            // MenuTouchWindow::startGOF2 / startValkyrie / startSupernova: the story's first step (Story).
            string scene = Story.StartCampaign(db, pendingCampaign);
            if (newGamePlus && ngPlusSave != null) NewGamePlus.Apply(ngPlusSave);   // remake: New Game+ carries over
            Speedrun.NewGame(pendingCampaign, pendingDifficulty, newGamePlus && ngPlusSave != null);   // remake: the speedrun timer's run
            StartCoroutine(Leave(scene));
        }
    }
}
