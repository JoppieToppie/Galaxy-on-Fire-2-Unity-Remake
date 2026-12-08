// MainMenuMultiplayer.cs
// Part of MainMenu: the Multiplayer panel: the server browser, the host card (mode, password, player limit, Combat /
// World switches, addresses, the Session settings window's button: MainMenuSessionSettings), the pilot name prompt and the
// fade into hosting or joining.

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
        /// <summary>The name a public game is listed under: the Game name field, else "<pilot>'s universe".</summary>
        string SessionName()
        {
            string n = mpSessionName != null ? mpSessionName.value.Replace("<", "").Replace(">", "").Trim() : "";
            return n.Length > 0 ? n : GoF2Remake.Multiplayer.NetGame.DefaultSessionName();
        }

        bool legacyTrustPrompt;

        void SetupMultiplayerPanel()
        {
            mpAddress = root.Q<TextField>("mpAddress");
            mpStatus = root.Q<Label>("mpStatus");
            if (mpAddress != null) mpAddress.value = PlayerPrefs.GetString("mp_address", "127.0.0.1");
            mpName = root.Q<TextField>("mpName");
            if (mpName != null)
            {
                mpName.maxLength = GoF2Remake.Multiplayer.NetGame.MaxNameLength;
                mpName.value = GoF2Remake.Multiplayer.NetGame.PlayerName;
                mpName.RegisterValueChangedCallback(e => { GoF2Remake.Multiplayer.NetGame.PlayerName = e.newValue; ApplyHostMode(); });
            }
            var mpFace = root.Q<Button>("mpFace");
            if (mpFace != null)
            {
                mpFace.tooltip = Localization.Extra("mpPilotTitle", "Your pilot");
                mpFace.clicked += () => { if (dialogField != null) AskPilot(null); };
                ShowMpFace();
            }
            mpAddressList = root.Q("mpAddressList");
            mpPort = root.Q<TextField>("mpPort");
            if (mpPort != null)
            {
                mpPort.maxLength = 5;
                mpPort.keyboardType = TouchScreenKeyboardType.NumberPad;   // the on-screen keyboard's number pad
                mpPort.value = GoF2Remake.Multiplayer.NetGame.HostPort.ToString();
                mpPort.RegisterValueChangedCallback(e =>
                {
                    if (ushort.TryParse(e.newValue, out ushort p) && p >= 1024) GoF2Remake.Multiplayer.NetGame.HostPort = p;
                    RefreshAddresses();
                });
            }
            mpLocalBox = root.Q("mpLocalBox");
            SetupHostMore();
            mpSessionName = root.Q<TextField>("mpSessionName");
            if (mpSessionName != null)
            {
                mpSessionName.maxLength = 48;
                mpSessionName.value = PlayerPrefs.GetString("mp_session_name", "");
                mpSessionName.RegisterValueChangedCallback(e => PlayerPrefs.SetString("mp_session_name", e.newValue.Trim()));
            }
            var hostPassword = root.Q<TextField>("mpHostPassword");
            if (hostPassword != null)
            {
                hostPassword.maxLength = GoF2Remake.Multiplayer.NetGame.MaxPasswordLength;
                hostPassword.isPasswordField = true;
                hostPassword.value = GoF2Remake.Multiplayer.NetHostPassword.ForMenu(GoF2Remake.Multiplayer.NetGame.HostPassword);
                if (GoF2Remake.Multiplayer.NetHostPassword.Unavailable)
                {
                    SetMpStatus(Localization.Extra("mpPasswordLoadFailed", "The remembered password could not be read. Enter a password or clear the field before hosting."));
                    var clearPassword = new Button(() =>
                    {
                        GoF2Remake.Multiplayer.NetGame.HostPassword = "";
                        bool saved = GoF2Remake.Multiplayer.NetHostPassword.Remember("");
                        hostPassword.SetValueWithoutNotify("");
                        SetMpStatus(saved ? "" : Localization.Extra("mpPasswordSaveFailed", "Password changed for this session, but could not be saved."));
                    }) { text = Localization.Extra("mpClearHostPassword", "Clear remembered password") };
                    hostPassword.parent.Add(clearPassword);
                }
                GoF2Remake.Multiplayer.NetGame.HostPassword = hostPassword.value;
                hostPassword.RegisterValueChangedCallback(e =>
                {
                    GoF2Remake.Multiplayer.NetGame.HostPassword = e.newValue;
                    if (!GoF2Remake.Multiplayer.NetHostPassword.Remember(e.newValue))
                        SetMpStatus(Localization.Extra("mpPasswordSaveFailed", "Password changed for this session, but could not be saved."));
                });
            }
            var maxPlayers = root.Q<TextField>("mpMaxPlayers");
            if (maxPlayers != null)
            {
                // The session's size, the host included (2..100, PlayerPrefs "mp_max_players"); shown clamped once left.
                maxPlayers.maxLength = 3;
                maxPlayers.keyboardType = TouchScreenKeyboardType.NumberPad;
                GoF2Remake.Multiplayer.NetGame.MaxPlayers = PlayerPrefs.GetInt("mp_max_players", GoF2Remake.Multiplayer.NetGame.DefaultMaxPlayers);
                maxPlayers.value = GoF2Remake.Multiplayer.NetGame.MaxPlayers.ToString();
                maxPlayers.RegisterValueChangedCallback(e =>
                {
                    if (!int.TryParse(e.newValue, out int n)) return;
                    // The Co-op campaign screen keeps its own (4 by default, "mp_coop_max_players").
                    if (coopPanelMode) { GoF2Remake.Multiplayer.NetGame.CoopMaxPlayers = n; return; }
                    GoF2Remake.Multiplayer.NetGame.MaxPlayers = n;
                    PlayerPrefs.SetInt("mp_max_players", GoF2Remake.Multiplayer.NetGame.MaxPlayers);
                });
                maxPlayers.RegisterCallback<FocusOutEvent>(_ => maxPlayers.SetValueWithoutNotify(GoF2Remake.Multiplayer.NetGame.MaxPlayers.ToString()));
            }
            // The Debug menu in the hosted session (PlayerPrefs "mp_allow_debug", off by default; NetGame.HostAllowsDebug).
            GoF2Remake.Multiplayer.NetGame.HostAllowsDebug = PlayerPrefs.GetInt("mp_allow_debug", 0) != 0;
            Bind("mpDebugOff", () => SetHostDebug(false));
            Bind("mpDebugOn", () => SetHostDebug(true));
            ApplyHostDebug();
            // Combat in the hosted session (PlayerPrefs "mp_pvp", PvE by default; NetGame.FreePvp): PvE = players fight only in
            // arena matches and faction sieges, PvP = anywhere. The server browser shows it as a chip.
            GoF2Remake.Multiplayer.NetGame.FreePvp = PlayerPrefs.GetInt("mp_pvp", 0) != 0;
            Bind("mpPvpOff", () => SetHostPvp(false));
            Bind("mpPvpOn", () => SetHostPvp(true));
            ApplyHostPvp();
            // The hosted world (PlayerPrefs "mp_persistent": 0 fresh by default, 1 persistent): persistent keeps every player's
            // progress, the factions, bans and news on this device (NetGame.HostWantsPersistent; the host is its master admin).
            // A co-op campaign is the main menu's own entry (the panel's co-op mode, SetPanelMode; NetGame.HostWantsCoop).
            GoF2Remake.Multiplayer.NetGame.HostWantsPersistent = PlayerPrefs.GetInt("mp_persistent", 0) == 1;
            GoF2Remake.Multiplayer.NetGame.HostWantsCoop = false;
            Bind("mpWorldFresh", () => SetHostWorld(0));
            Bind("mpWorldPersistent", () => SetHostWorld(1));
            // A co-op campaign's settings (shown with Co-op): the enemies' strength per player past the first
            // (PlayerPrefs "mp_coop_strength", +50 % by default), how many more enemy ships per player past the first
            // ("mp_coop_spawns", Off by default) and the story credits shared out or paid in full ("mp_coop_split").
            foreach (int pct in GoF2Remake.Data.CoopCampaign.StrengthChoices)
            {
                int choice = pct;
                Bind("mpCoopStrength" + pct, () => { GoF2Remake.Multiplayer.NetGame.CoopStrength = choice; ApplyHostWorld(); });
            }
            foreach (int pct in GoF2Remake.Data.CoopCampaign.SpawnChoices)
            {
                int choice = pct;
                Bind("mpCoopSpawns" + pct, () => { GoF2Remake.Multiplayer.NetGame.CoopSpawns = choice; ApplyHostWorld(); });
            }
            Bind("mpCoopRewardsShared", () => { GoF2Remake.Multiplayer.NetGame.CoopSplitRewards = true; ApplyHostWorld(); });
            Bind("mpCoopRewardsFull", () => { GoF2Remake.Multiplayer.NetGame.CoopSplitRewards = false; ApplyHostWorld(); });
            Bind("mpCoopKaamoOwned", () => { GoF2Remake.Multiplayer.NetGame.CoopKaamo = true; ApplyHostWorld(); });
            Bind("mpCoopKaamoBuy", () => { GoF2Remake.Multiplayer.NetGame.CoopKaamo = false; ApplyHostWorld(); });
            ApplyHostWorld();
            // Modded content in the hosted session (PlayerPrefs "mp_allow_mods", off by default; NetMods.HostAllowsMods).
            GoF2Remake.Multiplayer.NetMods.HostAllowsMods = PlayerPrefs.GetInt("mp_allow_mods", 0) != 0;
            Bind("mpModsOff", () => SetHostMods(false));
            Bind("mpModsOn", () => SetHostMods(true));
            ApplyHostMods();
            mpJoinPassword = root.Q<TextField>("mpJoinPassword");
            if (mpJoinPassword != null)
            {
                mpJoinPassword.maxLength = GoF2Remake.Multiplayer.NetGame.MaxPasswordLength;
                mpJoinPassword.isPasswordField = true;
                mpJoinPassword.value = GoF2Remake.Multiplayer.NetGame.JoinPassword;   // this run's only (not saved)
                mpJoinPassword.RegisterValueChangedCallback(e => GoF2Remake.Multiplayer.NetGame.JoinPassword = e.newValue);
            }
            mpServerList = root.Q<ScrollView>("mpServerList");
            Bind("mpModePublic", () => SetHostMode(HostMode.Public));
            Bind("mpModePrivate", () => SetHostMode(HostMode.Private));
            Bind("mpModeLocal", () => SetHostMode(HostMode.Local));
            ApplyHostMode();
            SetupHostHelp();
            SetupSessionSettings();   // the Session settings window (MainMenuSessionSettings)
            Bind("mpHost", () => WithName(() =>
            {
                if (GoF2Remake.Multiplayer.NetGame.HostWantsCoop) AskCoopCampaign();   // which campaign the crew plays
                else StartCoroutine(LeaveForMultiplayer(null));
            }));
            Bind("mpJoin", () =>
            {
                string address = mpAddress != null ? mpAddress.value.Trim() : "";
                if (address.Length == 0) return;
                PlayerPrefs.SetString("mp_address", address);
                WithName(() => StartCoroutine(LeaveForMultiplayer(address)));
            });
        }

        // ---- Host help and host settings ----
        /// <summary>Players' wish (2026-11-13): a "?" at the top right of each host setting's row with what its choices do
        /// (OptionInfo, as in Options: hover or tap). A controller hides those icons (.input-gamepad .option-info), so a
        /// focused setting's text goes to the status line under the cards instead.</summary>
        void SetupHostHelp()
        {
            void Help(string label, string key, string english)
            {
                if (!(root.Q<Label>(label) is Label l)) return;
                var icon = OptionInfo.Icon(() => Localization.Extra(key, english));
                icon.style.right = 0f;
                icon.style.top = -3f;   // the 22 px icon centred on the caption line
                l.parent.Add(icon);   // on the row: a Label with a child loses its text measure (height 0)
                l.parent.RegisterCallback<FocusInEvent>(_ =>
                {
                    if (InputMode.Current == InputKind.Gamepad) SetMpStatus(Localization.Extra(key, english));
                });
            }
            Help("mpDebugLabel", "mpTipDebug", "Allowed: every player gets the Debug pages with the cheats, items and spawns. Off: nobody does, and cheats switched on in single player do not count here.");
            Help("mpPvpLabel", "mpTipCombat", "PvE: players can only fight each other in arena matches and faction sieges. PvP: players can attack each other anywhere.");
            Help("mpWorldLabel", "mpTipWorld", "Fresh: nothing is kept on this device when the session ends, and there are no factions. Persistent: this device keeps every player's progress, the factions, bans and news for the next time you host, and you are the admin.");
            Help("mpModsLabel", "mpTipMods", "Allowed: the session runs with the mods you have switched on, and only players who have the same mods installed can join. Off: the session runs without mods.");
            Help("mpCoopStrengthLabel", "mpTipCoopStrength", "Makes the enemies tougher for every player after the first: this much more hull, and half of it as extra gun damage.");
            Help("mpCoopSpawnsLabel", "mpTipCoopSpawns", "Adds this many more enemy ships to the story's fights for every player after the first.");
            Help("mpCoopRewardsLabel", "mpTipCoopRewards", "Shared: the story's rewards are divided between the players. Each in full: every player gets the whole reward.");
            Help("mpCoopKaamoLabel", "kaamoDesc", "Own the Kaamo Club in Shima from the start.");
        }

        /// <summary>-mphost: hosts once the menu is up (the panel has listed the addresses).</summary>
        IEnumerator TestHostSoon()
        {
            yield return new WaitForSeconds(2f);
            while (screen != MenuState.Menu) yield return null;
            yield return LeaveForMultiplayer(null);
        }

        /// <summary>-mpjoin: joins that address, again every 2 s until a host answers (and after a session ends).</summary>
        IEnumerator AutoJoin(string address)
        {
            while (true)
            {
                while (screen != MenuState.Menu) yield return null;
                yield return LeaveForMultiplayer(address);   // returns only when the connection failed
                yield return new WaitForSeconds(2f);
            }
        }

        void SetHostDebug(bool allowed)
        {
            GoF2Remake.Multiplayer.NetGame.HostAllowsDebug = allowed;
            PlayerPrefs.SetInt("mp_allow_debug", allowed ? 1 : 0);
            ApplyHostDebug();
        }

        void ApplyHostDebug()
        {
            bool allowed = GoF2Remake.Multiplayer.NetGame.HostAllowsDebug;
            root.Q<Button>("mpDebugOff")?.EnableInClassList("choice-segment--active", !allowed);
            root.Q<Button>("mpDebugOn")?.EnableInClassList("choice-segment--active", allowed);
        }

        void SetHostPvp(bool pvp)
        {
            GoF2Remake.Multiplayer.NetGame.FreePvp = pvp;
            PlayerPrefs.SetInt("mp_pvp", pvp ? 1 : 0);
            ApplyHostPvp();
        }

        void ApplyHostPvp()
        {
            bool pvp = GoF2Remake.Multiplayer.NetGame.FreePvp;
            root.Q<Button>("mpPvpOff")?.EnableInClassList("choice-segment--active", !pvp);
            root.Q<Button>("mpPvpOn")?.EnableInClassList("choice-segment--active", pvp);
        }

        /// <summary>0 fresh, 1 persistent (the Multiplayer screen's World switch).</summary>
        void SetHostWorld(int world)
        {
            GoF2Remake.Multiplayer.NetGame.HostWantsPersistent = world == 1;
            PlayerPrefs.SetInt("mp_persistent", world);
            ApplyHostWorld();
        }

        /// <summary>The main menu's Co-op campaign: the multiplayer panel as the co-op screen.</summary>
        void OpenCoop()
        {
            SetPanelMode(true);
            OpenMultiplayerPanel();
        }

        /// <summary>The panel as the Co-op campaign screen or the Multiplayer one: hosting a co-op campaign or a shared world,
        /// the browser's games (co-op ones only, or all), the title, texts and the host card's rows.</summary>
        void SetPanelMode(bool coop)
        {
            if (coop != coopPanelMode) { serverListKey = null; mpServerList?.Clear(); }   // the other screen's games
            coopPanelMode = coop;
            GoF2Remake.Multiplayer.NetGame.HostWantsCoop = coop;
            ApplyPanelMode();
            ApplyHostWorld();
            // A co-op campaign has its own size (4 by default): the field shows the screen's.
            root.Q<TextField>("mpMaxPlayers")?.SetValueWithoutNotify(GoF2Remake.Multiplayer.NetGame.MaxPlayers.ToString());
        }

        /// <summary>The co-op screen's own texts, or the Multiplayer screen's (and the rows only one of them has).</summary>
        void ApplyPanelMode()
        {
            if (root == null) return;
            void Text(string name, string text) { if (root.Q(name) is TextElement e) { if (e is Button b) InputGlyph.SetText(b, text); else e.text = text; } }
            bool coop = coopPanelMode;
            Text("multiplayerTitle", coop ? CoopTitle.UiCaps() : Localization.Extra("multiplayer", "Multiplayer").UiCaps());
            Text("mpIntro", coop ? Localization.Extra("coopIntro", "Play the whole story together: one campaign for the whole crew.")
                                 : Localization.Extra("mpIntroShort", "Meet other pilots, form squads and fly missions together."));
            Text("mpJoinTitle", (coop ? Localization.Extra("coopBrowserTitle", "Open campaigns") : Localization.Extra("mpBrowserTitle", "Server browser")).UiCaps());
            Text("mpHostTitle", (coop ? Localization.Extra("coopHostTitle", "Host a campaign") : Localization.Extra("mpHostTitle", "Host a game")).UiCaps());
            Text("mpHost", (coop ? Localization.Extra("coopHostButton", "Host campaign") : Localization.Extra("mpHost", "Host")).UiCaps());
            // The co-op screen: no World or Combat switch (the crew is one squad), where the host's game comes from under the title.
            foreach (var row in new[] { "mpWorldRow", "mpPvpRow" })
                if (root.Q(row) is VisualElement r) r.style.display = coop ? DisplayStyle.None : DisplayStyle.Flex;
            if (root.Q<Label>("mpCoopSaved") is Label saved)
            {
                saved.style.display = coop ? DisplayStyle.Flex : DisplayStyle.None;
                if (coop) saved.text = Localization.Extra("coopSavesNote", "You host one of your saves or a new game, and it saves into your save slots as in single player.");
            }
        }

        void ApplyHostWorld()
        {
            bool persistent = GoF2Remake.Multiplayer.NetGame.HostWantsPersistent, coop = GoF2Remake.Multiplayer.NetGame.HostWantsCoop;
            root.Q<Button>("mpWorldFresh")?.EnableInClassList("choice-segment--active", !persistent && !coop);
            root.Q<Button>("mpWorldPersistent")?.EnableInClassList("choice-segment--active", persistent);
            int strength = GoF2Remake.Multiplayer.NetGame.CoopStrength;
            foreach (int pct in GoF2Remake.Data.CoopCampaign.StrengthChoices)
                root.Q<Button>("mpCoopStrength" + pct)?.EnableInClassList("choice-segment--active", strength == pct);
            int spawns = GoF2Remake.Multiplayer.NetGame.CoopSpawns;
            foreach (int pct in GoF2Remake.Data.CoopCampaign.SpawnChoices)
                root.Q<Button>("mpCoopSpawns" + pct)?.EnableInClassList("choice-segment--active", spawns == pct);
            bool split = GoF2Remake.Multiplayer.NetGame.CoopSplitRewards;
            root.Q<Button>("mpCoopRewardsShared")?.EnableInClassList("choice-segment--active", split);
            root.Q<Button>("mpCoopRewardsFull")?.EnableInClassList("choice-segment--active", !split);
            bool kaamo = GoF2Remake.Multiplayer.NetGame.CoopKaamo;
            root.Q<Button>("mpCoopKaamoOwned")?.EnableInClassList("choice-segment--active", kaamo);
            root.Q<Button>("mpCoopKaamoBuy")?.EnableInClassList("choice-segment--active", !kaamo);
            foreach (var row in new[] { "mpCoopStrengthRow", "mpCoopSpawnsRow", "mpCoopRewardsRow", "mpCoopKaamoRow" })
                if (root.Q(row) is VisualElement r) r.style.display = coop ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // ---- Co-op campaign and lobby ----

        string lobbySlotsKey;

        // ---- Host mods and host mode ----
        void SetHostMods(bool allowed)
        {
            GoF2Remake.Multiplayer.NetMods.HostAllowsMods = allowed;
            PlayerPrefs.SetInt("mp_allow_mods", allowed ? 1 : 0);
            ApplyHostMods();
        }

        void ApplyHostMods()
        {
            bool allowed = GoF2Remake.Multiplayer.NetMods.HostAllowsMods;
            root.Q<Button>("mpModsOff")?.EnableInClassList("choice-segment--active", !allowed);
            root.Q<Button>("mpModsOn")?.EnableInClassList("choice-segment--active", allowed);
            var label = root.Q<Label>("mpModsLabel");
            if (label != null)
            {
                var on = Modding.ModManager.SinglePlayerActive;
                int n = on.Count;
                // (script mods run in every player's game: the row says so)
                label.text = (n == 0 ? Localization.Extra("mpMods", "Mods")
                    : on.Exists(Modding.ModScripts.HasScripts) ? string.Format(Localization.Extra("mpModsCountScripts", "Mods ({0} on, with scripts)"), n)
                    : string.Format(Localization.Extra("mpModsCount", "Mods ({0} on)"), n)).UiCaps();
            }
        }

        /// <summary>The host card's settings scroll when they don't fit (several network adapters, a short screen), and the
        /// scroll bars are hidden everywhere: "More options" under them says so while settings are cut off below, and a
        /// tap scrolls down to them.</summary>
        void SetupHostMore()
        {
            var scroll = root.Q<ScrollView>("mpHostScroll");
            var more = root.Q<Label>("mpHostMore");
            if (scroll == null || more == null) return;
            more.text = "▼ " + Localization.Extra("mpMoreOptions", "More options").UiCaps();
            void Update()
            {
                float hidden = scroll.contentContainer.layout.height - scroll.contentViewport.layout.height;
                more.EnableInClassList("mp-host-more--shown", hidden > 1f && scroll.scrollOffset.y < hidden - 1f);
            }
            scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(_ => Update());
            scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(_ => Update());
            scroll.verticalScroller.valueChanged += _ => Update();
            more.RegisterCallback<ClickEvent>(_ =>
                scroll.scrollOffset = new Vector2(0f, scroll.scrollOffset.y + scroll.contentViewport.layout.height * 0.8f));
        }

        void SetHostMode(HostMode mode)
        {
            Mode = mode;
            ApplyHostMode();
        }

        /// <summary>The host card for its choice: the segments, the text, the addresses only for the local network.</summary>
        void ApplyHostMode()
        {
            var mode = Mode;
            void Seg(string name, HostMode m) => root.Q<Button>(name)?.EnableInClassList("choice-segment--active", mode == m);
            Seg("mpModePublic", HostMode.Public);
            Seg("mpModePrivate", HostMode.Private);
            Seg("mpModeLocal", HostMode.Local);
            if (mpLocalBox != null) mpLocalBox.style.display = mode == HostMode.Local ? DisplayStyle.Flex : DisplayStyle.None;
            // Online: the address box's room goes (the fill still pushes Host to the bottom, level with Join).
            root.Q("mpHostFill")?.EnableInClassList("mp-card-fill--empty", mode != HostMode.Local);
            if (mpSessionName != null)
            {
                // Only a listed game has a name; the placeholder shows the default (the pilot name may have changed).
                mpSessionName.style.display = mode == HostMode.Public ? DisplayStyle.Flex : DisplayStyle.None;
                mpSessionName.textEdition.placeholder = string.Format(Localization.Extra("mpSessionNameHint", "Game name: {0}"), GoF2Remake.Multiplayer.NetGame.DefaultSessionName());
            }
            var text = root.Q<Label>("mpHostText");
            if (text != null)
                text.text = mode == HostMode.Public
                    ? Localization.Extra("mpHostPublicText", "Listed in the server browser; you also get a join code.")
                    : mode == HostMode.Private
                        ? Localization.Extra("mpHostPrivateText", "Not listed: friends join with the code you get.")
                        : Localization.Extra("mpHostText", "Players on your network join with an address (tap to copy):");
        }

        // ---- Addresses and leaving for a session ----
        /// <summary>The host card's addresses: one row per adapter (NetGame.LocalAddresses) with the port when it isn't the
        /// default; a tap copies it (what a friend types into Join).</summary>
        void RefreshAddresses()
        {
            if (mpAddressList == null) return;
            mpAddressList.Clear();
            ushort port = GoF2Remake.Multiplayer.NetGame.HostPort;
            var addresses = GoF2Remake.Multiplayer.NetGame.LocalAddresses();
            if (Debug.isDebugBuild) Debug.Log("Multiplayer addresses: " + string.Join(", ", addresses));
            if (addresses.Count == 0)
            {
                // No network: hosting still works on this device, but nobody else could join yet.
                var none = new Label(Localization.Extra("mpNoNetwork", "No network: connect to Wi-Fi or a hotspot so others can join."));
                none.AddToClassList("mp-card-text");
                mpAddressList.Add(none);
            }
            foreach (var (name, address) in addresses)
            {
                string join = port == GoF2Remake.Multiplayer.NetGame.DefaultPort ? address : $"{address}:{port}";
                var row = new Button { focusable = true };
                row.AddToClassList("mp-address-row");
                var n = new Label(name) { pickingMode = PickingMode.Ignore };
                n.AddToClassList("mp-address-name");
                var v = new Label(join) { pickingMode = PickingMode.Ignore };
                v.AddToClassList("mp-address-value");
                v.AddToClassList("gof-semibold");
                var c = new Label(Localization.Extra("mpCopy", "copy")) { pickingMode = PickingMode.Ignore };
                c.AddToClassList("mp-address-copy");
                row.Add(n); row.Add(v); row.Add(c);
                row.clicked += () =>
                {
                    GUIUtility.systemCopyBuffer = GoF2Remake.Multiplayer.NetDirectSecurity.Address(join);
                    foreach (var other in mpAddressList.Children()) other.RemoveFromClassList("mp-address-row--copied");
                    foreach (var other in mpAddressList.Query<Label>(className: "mp-address-copy").ToList()) other.text = Localization.Extra("mpCopy", "copy");
                    row.AddToClassList("mp-address-row--copied");
                    c.text = Localization.Extra("mpCopied", "copied");
                };
                mpAddressList.Add(row);
            }
        }

        /// <summary>Fades out, then hosts (address null: NetGame loads Space for everyone) or joins (the host's scene loads
        /// once connected). A failed start or connection fades the menu back in with the reason.</summary>
        IEnumerator LeaveForMultiplayer(string address)
        {
            legacyTrustPrompt = false;
            if (screen != MenuState.Menu) yield break;
            screen = MenuState.Leaving;
            GoF2Remake.Multiplayer.NetGame.StartChoiceOffered = true;   // a new pilot picks a start (StartPicker)
            bool started;
            if (address == null && Mode != HostMode.Local)
            {
                // Online: the Relay session (and its listing) is reserved before the fade, so a failure shows here.
                SetMpStatus(Localization.Extra("mpOnlineStarting", "Starting an online session..."), true);
                var prep = GoF2Remake.Multiplayer.NetGame.PrepareOnlineHost(Mode == HostMode.Public ? SessionName() : null);
                while (!prep.IsCompleted) yield return null;
                if (prep.IsFaulted) GoF2Remake.Multiplayer.NetGame.AbortStart(prep.Exception);
                if (prep.IsFaulted || !prep.Result)
                {
                    SetMpStatus(GoF2Remake.Multiplayer.NetGame.Status);
                    screen = MenuState.Menu;
                    yield break;
                }
                SetMpStatus("");
                fade.AddToClassList("fade--on");
                StartCoroutine(FadeMusic(0f, 1.2f));
                yield return new WaitForSeconds(1.3f);
                started = TryStart(GoF2Remake.Multiplayer.NetGame.StartHost);
            }
            else if (address == null)
            {
                // Only fade out when it can start: a port in use says so at once (with a free one in the port field).
                if (!GoF2Remake.Multiplayer.NetGame.CanHost())
                {
                    SetMpStatus(GoF2Remake.Multiplayer.NetGame.Status);
                    if (GoF2Remake.Multiplayer.NetGame.SuggestedPort > 0 && mpPort != null) mpPort.value = GoF2Remake.Multiplayer.NetGame.SuggestedPort.ToString();
                    screen = MenuState.Menu;
                    yield break;
                }
                SetMpStatus("");
                fade.AddToClassList("fade--on");
                StartCoroutine(FadeMusic(0f, 1.2f));
                yield return new WaitForSeconds(1.3f);
                started = TryStart(GoF2Remake.Multiplayer.NetGame.StartHost);
            }
            else
            {
                // Joining: the menu stays while it connects (a missing host would be a long black screen); the fade once connected.
                SetMpStatus(string.Format(Localization.Extra("mpConnecting", "Connecting to {0}..."), address), true);
                if (GoF2Remake.Multiplayer.NetGame.IsJoinCode(address))
                {
                    // A join code: Relay finds the session, then it connects like an address.
                    var join = GoF2Remake.Multiplayer.NetGame.StartClientOnline(address);
                    while (!join.IsCompleted) yield return null;
                    if (join.IsFaulted) GoF2Remake.Multiplayer.NetGame.AbortStart(join.Exception);
                    started = !join.IsFaulted && join.Result;
                }
                else started = TryStart(() => GoF2Remake.Multiplayer.NetGame.StartClient(address));
                while (started && GoF2Remake.Multiplayer.NetGame.Active && (!GoF2Remake.Multiplayer.NetGame.Connected || GoF2Remake.Multiplayer.NetProfileClient.NeedsLegacyTrust))
                {
                    if (GoF2Remake.Multiplayer.NetProfileClient.NeedsLegacyTrust && !legacyTrustPrompt)
                    {
                        legacyTrustPrompt = true;
                        ShowChoice("Existing multiplayer profile",
                            "This host claims a world you used before. Share its old sign-in token only if you recognise the host. Host identity: " +
                            GoF2Remake.Multiplayer.NetAdmission.HostIdentity.Substring(0, 16),
                            "Join as a new player", () => { GoF2Remake.Multiplayer.NetProfileClient.ResolveLegacyTrust(false); legacyTrustPrompt = false; },
                            "Use previous profile", () => { GoF2Remake.Multiplayer.NetProfileClient.ResolveLegacyTrust(true); legacyTrustPrompt = false; });
                    }
                    if (GoF2Remake.Multiplayer.NetAdmission.ClientStatus.Length > 0) SetMpStatus(GoF2Remake.Multiplayer.NetAdmission.ClientStatus, true);
                    yield return null;
                }
                if (started && GoF2Remake.Multiplayer.NetGame.Active)
                {
                    fade.AddToClassList("fade--on");
                    StartCoroutine(FadeMusic(0f, 1.2f));
                }
            }
            // A new co-op campaign's lobby: the crew gathers here until the host starts (the scene change ends this).
            // A new pilot: the start picker first (NetGame.ChoosingStart).
            while (started && GoF2Remake.Multiplayer.NetGame.Active && !GoF2Remake.Multiplayer.NetGame.InLobby
                   && !GoF2Remake.Multiplayer.NetGame.ChoosingStart) yield return null;
            if (started && GoF2Remake.Multiplayer.NetGame.Active && GoF2Remake.Multiplayer.NetGame.ChoosingStart) yield return StartPicker();
            if (started && GoF2Remake.Multiplayer.NetGame.Active && GoF2Remake.Multiplayer.NetGame.InLobby) yield return CoopLobby();
            while (started && GoF2Remake.Multiplayer.NetGame.Active) yield return null;   // the scene change ends this
            SetMpStatus(GoF2Remake.Multiplayer.NetGame.Status);
            // The port was in use: the free one it found goes into the port field (hosting again uses it).
            if (address == null && GoF2Remake.Multiplayer.NetGame.SuggestedPort > 0 && mpPort != null)
                mpPort.value = GoF2Remake.Multiplayer.NetGame.SuggestedPort.ToString();
            fade.RemoveFromClassList("fade--on");
            screen = MenuState.Menu;
            StartCoroutine(FadeMusic(Settings.MusicVolume, 1f));
        }

        /// <summary>A host / join start that threw ends with its reason in the status line (NetGame.AbortStart), not a
        /// coroutine stopped on the fade or on "Connecting..." for good (a Discord report: unable to play multiplayer at all).</summary>
        static bool TryStart(System.Func<bool> start)
        {
            try { return start(); }
            catch (System.Exception e) { GoF2Remake.Multiplayer.NetGame.AbortStart(e); return false; }
        }
    }
}
