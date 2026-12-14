// MainMenuCoopLobby.cs
// MainMenu: the co-op campaign: campaign / economy questions, save slots, the lobby with its crew slots, the start picker, hosting it (part of the partial MainMenu; its fields are in MainMenuMultiplayer.cs).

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
        static string CoopTitle => Localization.Extra("coopTitle", "Co-op campaign");
        static string CampaignName(int campaign) => campaign switch { 1 => "Valkyrie", 2 => "Supernova", _ => "Galaxy on Fire 2" };
        /// <summary>Hosting a co-op campaign: one of the player's own saves (picked from the save slots, OpenCoopSlots) or a
        /// new game. The host's game saves into the slots as in single player (SaveGame.HostSaves).</summary>
        void AskCoopCampaign()
        {
            bool any = false;
            for (int i = 0; i < SaveGame.SlotCount && !any; i++) any = CoopCampaign.CanHost(SaveGame.Preview(i));
            if (!any) { AskNewCoopCampaign(); return; }
            ShowChoice(CoopTitle, Localization.Extra("coopHostText", "Play one of your saves with the crew, or start a new game?"),
                Localization.Extra("coopFromSave", "Continue a save"), OpenCoopSlots,
                Localization.Extra("coopNewGame", "New game"), AskNewCoopCampaign);
        }
        void AskNewCoopCampaign()
        {
            string text = Localization.Extra("coopNewText", "Which campaign does the crew play? Your new game saves over the auto-save when you dock, as in single player.");
            ShowChoice(CoopTitle, text, CampaignName(0), () => AskCoopEconomy(0), Localization.Extra("coopAddons", "Add-ons"),
                () => ShowChoice(CoopTitle, text, CampaignName(1), () => AskCoopEconomy(1), CampaignName(2), () => AskCoopEconomy(2)));
        }
        /// <summary>A new co-op campaign's economy, as single player's new game asks it (a continued save keeps its own): every
        /// crew member's game loads the same tables (NetSession.Economy, sent with NetState).</summary>
        void AskCoopEconomy(int campaign)
        {
            string text = Localization.Extra("coopEconomyText", "Which economy does the crew play? Every crew member's game uses its prices.")
                + "\n\n" + Session.EconomyName(Economy.Default) + ": " + Localization.Extra("economyDefaultDesc", "PC / Mac / iPhone prices: cheaper goods and blueprints, dearer ships.")
                + "\n" + Session.EconomyName(Economy.Android) + ": " + Localization.Extra("economyAndroidDesc", "Android prices: dearer goods and gear, bigger blueprints, cheaper ships.");
            void Host(Economy economy)
            {
                GoF2Remake.Multiplayer.NetGame.CoopEconomy = economy;
                HostCoop(campaign);
            }
            ShowChoice(CoopTitle, text, Session.EconomyName(Economy.Default), () => Host(Economy.Default),
                       Session.EconomyName(Economy.Android), () => Host(Economy.Android));
        }
        /// <summary>The Load panel as the co-op host's save picker (coopSlotPick): a slot hosts the campaign from it.</summary>
        void OpenCoopSlots()
        {
            coopSlotPick = true;
            SyncSaveFolder(true);
            BuildSlots();
            ApplyLoadPanelMode();
            OpenPanel("loadPanel");
        }
        /// <summary>A slot picked for the co-op campaign: refused when it can't be one (hardcore, a mod's campaign), else the
        /// co-op screen again (its status line shows a failed start) and hosting, after the Load's warning on missing mods.</summary>
        void PickCoopSlot(int slot)
        {
            var save = SaveGame.Preview(slot);
            if (save == null) return;
            if (!CoopCampaign.CanHost(save))
            {
                ShowNotice(CoopTitle, save.hardcore ? Localization.Extra("coopNoHardcore", "A hardcore game can't be played as a co-op campaign.")
                                                    : Localization.Extra("coopNoModCampaign", "A mod's campaign can't be played as a co-op campaign."));
                return;
            }
            void Host()
            {
                CloseCoopSlots();
                GoF2Remake.Multiplayer.NetGame.CoopSlot = slot;
                HostCoop(-1);
            }
            string warning = Modding.ModSaves.StationWarning(save);
            var missing = Modding.ModSaves.MissingMods(save);
            if (!GoF2Remake.Multiplayer.NetMods.HostAllowsMods && save.mods != null)
                foreach (var m in save.mods) if (!missing.Contains(m.name) && !missing.Contains(m.id)) missing.Add(string.IsNullOrEmpty(m.name) ? m.id : m.name);
            if (missing.Count > 0 || warning.Length > 0)
            {
                ShowDialog(missing.Count == 0 ? Localization.Extra("stationMissingTitle", "Station unavailable") : Localization.Extra("modsMissingTitle", "Mods missing"), warning + (missing.Count == 0 ? "" :
                    (warning.Length == 0 ? "" : "\n\n") + string.Format(Localization.Extra("coopModsMissingText",
                    "This game was saved with mods the session won't run: {0}.\nTheir items will be removed and refunded. Turn the mods on (and the Host card's Mods) to keep them.\n\nHost anyway?"),
                    string.Join(", ", missing))), Host);
                return;
            }
            Host();
        }
        /// <summary>From the co-op save picker back to the co-op screen.</summary>
        void CloseCoopSlots()
        {
            CancelSlotPick();
            coopSlotPick = false;
            ApplyLoadPanelMode();
            OpenPanel("multiplayerPanel");
        }
        /// <summary>A new co-op campaign's lobby (NetGame.InLobby): the menu's dialog lists the crew in slots (the user's
        /// request 2026-11-30: a list, not a line of names); the host's Start takes everyone into the campaign at once (the
        /// main game's prologue in flight), Leave ends the session for this player (the host's: for everyone).</summary>
        IEnumerator CoopLobby()
        {
            fade.RemoveFromClassList("fade--on");
            screen = MenuState.Menu;
            StartCoroutine(FadeMusic(Settings.MusicVolume, 1f));
            bool host = GoF2Remake.Multiplayer.NetGame.IsServer;
            ShowDialog(CoopTitle, LobbyText(host), host ? () => StartCoopFromLobby() : (System.Action)null);
            dialogNo = LeaveLobby;
            var yes = root.Q<Button>("dialogYes");
            var no = root.Q<Button>("dialogNo");
            if (host) InputGlyph.SetText(yes, Localization.Extra("coopStart", "Start").UiCaps());
            else yes.style.display = DisplayStyle.None;
            InputGlyph.SetText(no, Localization.Extra("coopLeave", "Leave").UiCaps());
            Select(host ? yes : no);
            lobbySlotsKey = null;
            // Kept up to date while the crew comes and goes, until the host starts or the session ends.
            float next = 0f;
            while (GoF2Remake.Multiplayer.NetGame.Active && GoF2Remake.Multiplayer.NetGame.InLobby)
            {
                if (Time.realtimeSinceStartup >= next && dialog.ClassListContains("dialog-backdrop--shown"))
                {
                    next = Time.realtimeSinceStartup + 0.5f;
                    root.Q<Label>("dialogText").text = LobbyText(host);
                    UpdateLobbySlots();
                }
                yield return null;
            }
            EndLobbySlots();
            yes.style.display = StyleKeyword.Null;
            if (dialog.ClassListContains("dialog-backdrop--shown")) CloseDialog();
            if (GoF2Remake.Multiplayer.NetGame.Active)
            {
                // Into the world: the fade as for any start.
                screen = MenuState.Leaving;
                fade.AddToClassList("fade--on");
                StartCoroutine(FadeMusic(0f, 1.2f));
            }
        }
        /// <summary>Remake (the user's request 2026-11-30): a new pilot picks how they start (StartKits) on five cards in the
        /// menu's dialog (so a controller stays in it): each race's logo, ship, home and favour, and Freelancer (the four
        /// ships, any Secure system, neutral). Back closes nothing: the cards come up again. Every start is worth the same.</summary>
        IEnumerator StartPicker()
        {
            fade.RemoveFromClassList("fade--on");
            screen = MenuState.Menu;
            StartCoroutine(FadeMusic(Settings.MusicVolume, 1f));
            void Choose(int race)
            {
                EndStartPicker();
                CloseDialog();
                GoF2Remake.Multiplayer.NetGame.ChooseStart(race);
            }
            while (GoF2Remake.Multiplayer.NetGame.Active && GoF2Remake.Multiplayer.NetGame.ChoosingStart)
            {
                if (!dialog.ClassListContains("dialog-backdrop--shown")) ShowStartPicker(Choose);   // the first time, or after Back
                yield return null;
            }
            EndStartPicker();
            if (dialog.ClassListContains("dialog-backdrop--shown")) CloseDialog();
            if (GoF2Remake.Multiplayer.NetGame.Active)
            {
                screen = MenuState.Leaving;
                fade.AddToClassList("fade--on");
                StartCoroutine(FadeMusic(0f, 1.2f));
            }
        }
        void ShowStartPicker(Action<int> choose)
        {
            EndStartPicker();
            ShowDialog(Localization.Extra("mpStartTitle", "Choose your start"), "", null);
            var text = root.Q<Label>("dialogText");
            var box = text.parent;
            box.AddToClassList("dialog--start");
            text.style.display = DisplayStyle.None;
            box.Q(className: "dialog-buttons").style.display = DisplayStyle.None;
            var cards = new VisualElement { name = "startCards" };
            cards.AddToClassList("start-cards");
            for (int r = 0; r < 4; r++) cards.Add(StartCard(r, choose));
            cards.Add(StartCard(StartKits.Freelancer, choose));
            box.Insert(box.IndexOf(text), cards);
            var note = new Label(Localization.Extra("mpStartSame", "Every start is worth the same.")) { name = "startNote" };
            note.AddToClassList("start-note");
            box.Insert(box.IndexOf(cards) + 1, note);
            Select(cards[0]);
        }
        /// <summary>The dialog back to a plain one (its text and buttons, its width).</summary>
        void EndStartPicker()
        {
            root.Q("startCards")?.RemoveFromHierarchy();
            root.Q("startNote")?.RemoveFromHierarchy();
            var text = root.Q<Label>("dialogText");
            text.style.display = StyleKeyword.Null;
            text.parent.RemoveFromClassList("dialog--start");
            text.parent.Q(className: "dialog-buttons").style.display = StyleKeyword.Null;
        }
        /// <summary>One start's card: the race's logo (a "?" for Freelancer), name, ship picture and name, home and favour.
        /// Without the original's images the pictures stay empty (OriginalTextures).</summary>
        Button StartCard(int race, Action<int> choose)
        {
            bool free = race == StartKits.Freelancer;
            string raceName = free ? "" : GameNames.Race(race);
            var card = new Button(() => { Play(buttonRelease); choose(race); });
            card.AddToClassList("start-card");
            void Add(VisualElement e, string cls) { e.AddToClassList(cls); e.pickingMode = PickingMode.Ignore; card.Add(e); }
            var logo = free ? null : OriginalTextures.Image($"GoF2Hud/logo_{race}");
            if (logo != null) Add(new VisualElement { style = { backgroundImage = new StyleBackground(logo) } }, "start-card__logo");
            else Add(new Label(free ? "?" : ""), "start-card__mark");
            Add(new Label((free ? Localization.Extra("mpStartFreelancer", "Freelancer") : raceName).UiCaps()), "start-card__name");
            var ship = new VisualElement();
            if (free)
            {
                // Any of the four races' ships: the four pictures at half size.
                ship.style.flexDirection = FlexDirection.Row;
                ship.style.flexWrap = Wrap.Wrap;
                for (int r = 0; r < 4; r++)
                    ship.Add(new VisualElement { pickingMode = PickingMode.Ignore, style = { width = 90, height = 44,
                        backgroundImage = new StyleBackground(ItemInfo.ShipIcon(StartKits.ShipOf(r))),
                        backgroundSize = new BackgroundSize(BackgroundSizeType.Contain) } });
            }
            else ship.style.backgroundImage = new StyleBackground(ItemInfo.ShipIcon(StartKits.ShipOf(race)));
            Add(ship, "start-card__ship");
            Add(new Label(free ? Localization.Extra("mpStartCardRandomShip", "A random ship")
                               : GameNames.Ship(StartKits.ShipOf(race))), "start-card__ship-name");
            Add(new Label(free ? Localization.Extra("mpStartCardSecure", "Docked in a Secure system")
                               : string.Format(Localization.Extra("mpStartCardHome", "Docked at a safe {0} station"), raceName)), "start-card__line");
            Add(new Label(free ? Localization.Extra("mpStartCardNeutral", "Neutral with everyone")
                               : string.Format(Localization.Extra("mpStartCardFavour", "A little {0} favour"), raceName)), "start-card__line");
            return card;
        }
        /// <summary>The lobby's lines under the slots: the economy, the join code (host), who starts.</summary>
        static string LobbyText(bool host)
        {
            var leader = GoF2Remake.Multiplayer.NetCoop.LeaderPlayer;
            string list = Session.EconomyName(NetSession.Economy);   // the session's prices (the host's pick)
            string code = GoF2Remake.Multiplayer.NetGame.JoinCode;
            if (host && !string.IsNullOrEmpty(code)) list += "\n" + string.Format(Localization.Extra("coopLobbyCode", "Join code: {0}"), code);
            string wait = host ? Localization.Extra("coopLobbyHost", "Start once the crew is here: everyone begins the campaign together.")
                               : string.Format(Localization.Extra("coopLobbyWait", "Waiting for {0} to start the campaign."), leader != null ? leader.DisplayName : "");
            return list + "\n\n" + wait;
        }
        /// <summary>The lobby's slot list above the dialog's text: one row per place in the crew (CoopCampaign.CrewLimit),
        /// the host first, then the guests, the rest open. Rebuilt only when the crew changes.</summary>
        void UpdateLobbySlots()
        {
            var text = root.Q<Label>("dialogText");
            var box = text.parent;
            var list = box.Q("coopSlots");
            if (list == null)
            {
                box.AddToClassList("dialog--lobby");
                var head = new Label { name = "coopSlotsHead" };
                head.AddToClassList("coop-slots__head");
                box.Insert(box.IndexOf(text), head);
                list = new VisualElement { name = "coopSlots" };
                list.AddToClassList("coop-slots");
                box.Insert(box.IndexOf(text), list);
                lobbySlotsKey = null;
            }
            var crew = GoF2Remake.Multiplayer.NetCoop.Crew();
            var leader = GoF2Remake.Multiplayer.NetCoop.LeaderPlayer;
            var local = GoF2Remake.Multiplayer.NetPlayer.Local;
            int limit = CoopCampaign.CrewLimit;
            string key = $"{limit}|{crew.IndexOf(leader)}|{crew.IndexOf(local)}|" + string.Join("|", crew.ConvertAll(p => p.DisplayName));
            key += "|" + GoF2Remake.Multiplayer.NetAdmission.Revision;
            if (key == lobbySlotsKey) return;
            lobbySlotsKey = key;
            box.Q<Label>("coopSlotsHead").text = string.Format(Localization.Extra("coopLobbySlots", "Crew ({0}/{1})"), crew.Count, limit).UiCaps();
            // Two columns past 8 places; open places only up to 16 rows (the head has the count). shortcut: a crew past 16
            // grows the dialog past the screen; page or scroll it if such crews get common.
            box.Q("coopJoinRequests")?.RemoveFromHierarchy();
            if (GoF2Remake.Multiplayer.NetGame.IsServer && GoF2Remake.Multiplayer.NetAdmission.Waiting > 0)
            {
                var approvals = new VisualElement { name = "coopJoinRequests" };
                JoinApprovalView.Build(approvals, false); box.Insert(box.IndexOf(text), approvals);
            }
            list.EnableInClassList("coop-slots--wide", limit > 8);
            list.Clear();
            Label Add(VisualElement row, string s, string cls) { var l = new Label(s); l.AddToClassList(cls); row.Add(l); return l; }
            for (int i = 0; i < Mathf.Max(Mathf.Min(limit, 16), crew.Count); i++)
            {
                var p = i < crew.Count ? crew[i] : null;
                var row = new VisualElement();
                row.AddToClassList("coop-slot");
                row.EnableInClassList("coop-slot--open", p == null);
                Add(row, (i + 1).ToString(), "coop-slot__number");
                Add(row, p != null ? p.DisplayName : Localization.Extra("coopLobbyOpen", "Open slot"), "coop-slot__name");
                if (p != null && p == leader) Add(row, Localization.Extra("coopLobbyHostTag", "Host").UiCaps(), "coop-slot__tag");
                if (p != null && p == local) Add(row, Localization.Extra("coopLobbyYou", "You").UiCaps(), "coop-slot__tag");
                list.Add(row);
            }
        }
        /// <summary>The dialog back to a plain one (EndStartPicker's counterpart).</summary>
        void EndLobbySlots()
        {
            root.Q("coopJoinRequests")?.RemoveFromHierarchy();
            root.Q("coopSlotsHead")?.RemoveFromHierarchy();
            root.Q("coopSlots")?.RemoveFromHierarchy();
            root.Q<Label>("dialogText").parent.RemoveFromClassList("dialog--lobby");
        }
        void StartCoopFromLobby()
        {
            if (GoF2Remake.Multiplayer.NetGame.Active && GoF2Remake.Multiplayer.NetGame.InLobby) GoF2Remake.Multiplayer.NetCoop.StartCampaign();
        }
        void LeaveLobby()
        {
            root.Q<Button>("dialogYes").style.display = StyleKeyword.Null;
            GoF2Remake.Multiplayer.NetGame.Shutdown();
        }
        void HostCoop(int newCampaign)
        {
            GoF2Remake.Multiplayer.NetGame.CoopNewCampaign = newCampaign;
            StartCoroutine(LeaveForMultiplayer(null));
        }
    }
}
