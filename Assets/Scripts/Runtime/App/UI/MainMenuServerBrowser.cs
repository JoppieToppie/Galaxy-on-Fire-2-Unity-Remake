// MainMenuServerBrowser.cs
// MainMenu: the server browser: listing and querying public games every 5 s, the list's notes and the status line (part of the partial MainMenu; its fields are in MainMenuMultiplayer.cs).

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
        // ---- Server browser ----
        /// <summary>While the Multiplayer panel is open: the server list, again every 5 s.</summary>
        IEnumerator BrowseServers()
        {
            float next = 0f;
            while (openPanel != null && panels.TryGetValue("multiplayerPanel", out var mp) && openPanel == mp)
            {
                if (Time.unscaledTime >= next && !serverQueryRunning && screen == MenuState.Menu)
                {
                    next = Time.unscaledTime + ServerRefreshSeconds;
                    yield return QueryServers();
                }
                if (serverPingRevision != GoF2Remake.Multiplayer.NetPing.Revision)
                {
                    serverPingRevision = GoF2Remake.Multiplayer.NetPing.Revision;
                    foreach (var fill in serverPingRows) fill();
                }
                yield return null;
            }
            serverBrowse = null;
        }
        IEnumerator QueryServers()
        {
            if (mpServerList == null) yield break;
            serverQueryRunning = true;
            if (mpServerList.childCount == 0) ServerListNote(Localization.Extra("mpSearching", "Looking for games..."), true);
            var query = GoF2Remake.Multiplayer.NetLobby.Query();
            while (!query.IsCompleted) yield return null;
            serverQueryRunning = false;
            var list = query.IsFaulted ? null : query.Result;
            if (list != null && coopPanelMode) list = list.FindAll(x => x.coop);   // the Co-op campaign screen: open campaigns only
            var count = root.Q<Label>("mpServerCount");
            if (count != null)
                count.text = list == null ? "" : list.Count == 1 ? Localization.Extra("mpOneGame", "1 game")
                    : string.Format(Localization.Extra("mpGames", "{0} games"), list.Count);
            if (list == null) { ServerListNote(GoF2Remake.Multiplayer.NetGame.Status); yield break; }
            if (list.Count == 0) { ServerListNote(NoGamesText); yield break; }
            // The round trip to each listed game's Relay region (NetPing: one QoS measurement per region, at most
            // once a minute); the rows fill their ping in when it lands.
            GoF2Remake.Multiplayer.NetPing.Measure(list.ConvertAll(x => x.region));
            // Unchanged since the last refresh: the rows stay (a controller's focus on one too).
            var key = new System.Text.StringBuilder().Append(Localization.Language).Append('|');
            foreach (var e in list) key.Append(e.code).Append(e.name).Append(e.players).Append('/').Append(e.maxPlayers).Append(e.password).Append(e.mods).Append(e.pvp).Append('|');
            if (key.ToString() == serverListKey) yield break;
            serverListKey = key.ToString();
            mpServerList.Clear();
            serverPingRows.Clear();
            foreach (var e in list)
            {
                var entry = e;
                // Two lines: the name and its tags, then the host, the players and the version.
                var row = new Button { focusable = true };
                row.AddToClassList("mp-address-row");
                row.AddToClassList("mp-server-row");
                var missingMods = entry.MissingMods;   // a modded game: the mods this game lacks (NetMods)
                // Its script mods (as far as this game has them) and those whose scripts this player hasn't allowed yet.
                var scriptMods = entry.Modded ? GoF2Remake.Multiplayer.NetMods.ScriptMods(entry.mods) : new System.Collections.Generic.List<string>();
                var unallowed = scriptMods.Count > 0 && missingMods.Count == 0 ? GoF2Remake.Multiplayer.NetMods.UnallowedScripts(entry.mods) : new System.Collections.Generic.List<string>();
                bool joinable = !entry.Full && entry.SameVersion && missingMods.Count == 0 && unallowed.Count == 0;
                row.EnableInClassList("mp-server-row--full", !joinable);
                var top = new VisualElement { pickingMode = PickingMode.Ignore };
                top.AddToClassList("mp-server-line");
                var name = new Label(entry.name) { pickingMode = PickingMode.Ignore };
                name.AddToClassList("mp-server-name");
                name.AddToClassList("gof-semibold");
                top.Add(name);
                void Tag(string text, string extra)
                {
                    var tag = new Label(text.UiCaps()) { pickingMode = PickingMode.Ignore };
                    tag.AddToClassList("mp-server-tag");
                    if (extra != null) tag.AddToClassList(extra);
                    top.Add(tag);
                }
                if (entry.dedicated) Tag(Localization.Extra("mpServerTag", "Server"), null);
                if (entry.coop) Tag(Localization.Extra("mpCoopTag", "Co-op"), "mp-server-tag--mods");   // a co-op campaign (NetCoop)
                if (entry.coop && entry.economy.HasValue) Tag(Session.EconomyName(entry.economy.Value), null);   // its prices (NetSession.Economy)
                if (entry.password) Tag(Localization.Extra("mpPasswordTag", "Password"), "mp-server-tag--password");
                if (entry.Modded) Tag(Localization.Extra("mpModdedTag", "Modded"), "mp-server-tag--mods");
                if (scriptMods.Count > 0) Tag(Localization.Extra("modsScripts", "Scripts"), "mp-server-tag--password");
                if (entry.pvp.HasValue)   // players fight anywhere / only in arenas and sieges (NetGame.FreePvp)
                    Tag(entry.pvp.Value ? Localization.Extra("mpPvp", "PvP") : Localization.Extra("mpPve", "PvE"),
                        entry.pvp.Value ? "mp-server-tag--pvp" : "mp-server-tag--pve");
                // Where the game is and how far away: the short name of its Relay region and the round trip to it,
                // with a green / amber / red dot (NetPing). A game listed by a build from before the region key has
                // none; a ping not measured yet reads "..." and fills in by itself.
                if (!string.IsNullOrEmpty(entry.region))
                {
                    var ping = new VisualElement { pickingMode = PickingMode.Ignore };
                    ping.AddToClassList("mp-server-ping");
                    var regionLabel = new Label(GoF2Remake.Multiplayer.NetPing.RegionName(entry.region)) { pickingMode = PickingMode.Ignore };
                    regionLabel.AddToClassList("mp-server-region");
                    ping.Add(regionLabel);
                    var dot = new VisualElement { pickingMode = PickingMode.Ignore };
                    dot.AddToClassList("mp-server-ping-dot");
                    ping.Add(dot);
                    var msLabel = new Label { pickingMode = PickingMode.Ignore };
                    msLabel.AddToClassList("mp-server-ping-ms");
                    ping.Add(msLabel);
                    top.Add(ping);
                    void FillPing()
                    {
                        int ms = GoF2Remake.Multiplayer.NetPing.Of(entry.region);
                        int quality = GoF2Remake.Multiplayer.NetPing.Quality(ms);
                        msLabel.text = ms < 0 ? "..." : string.Format(Localization.Extra("mpPingMs", "{0} ms"), ms);
                        dot.EnableInClassList("mp-server-ping-dot--good", quality == 0);
                        dot.EnableInClassList("mp-server-ping-dot--fair", quality == 1);
                        dot.EnableInClassList("mp-server-ping-dot--poor", quality == 2);
                    }
                    FillPing();
                    serverPingRows.Add(FillPing);
                }
                row.Add(top);
                var bottom = new VisualElement { pickingMode = PickingMode.Ignore };
                bottom.AddToClassList("mp-server-line");
                string info = (entry.dedicated ? "" : entry.host + "  ·  ") + $"{entry.players} / {entry.maxPlayers}"
                              + (entry.Full ? "  ·  " + Localization.Extra("mpFull", "full") : "")
                              + (missingMods.Count > 0 ? "  ·  " + string.Format(Localization.Extra("mpNeedsModsShort", "needs mods: {0}"), string.Join(", ", missingMods))
                                 : unallowed.Count > 0 ? "  ·  " + string.Format(Localization.Extra("mpScriptsShort", "allow its scripts first: {0}"), string.Join(", ", unallowed))
                                 : entry.Modded ? "  ·  " + entry.modNames : "");
                var infoLabel = new Label(info) { pickingMode = PickingMode.Ignore };
                infoLabel.AddToClassList("mp-server-info");
                bottom.Add(infoLabel);
                // The version: every row; another version's says it can't be joined from here.
                var version = new Label(entry.SameVersion ? entry.version
                    : entry.version == GoF2Remake.Multiplayer.NetGame.Version ? Localization.Extra("mpOtherBuild", "another build")
                    : string.Format(Localization.Extra("mpNeedsVersion", "needs {0}"), entry.version)) { pickingMode = PickingMode.Ignore };
                version.AddToClassList("mp-server-version");
                version.EnableInClassList("mp-server-version--other", !entry.SameVersion);
                bottom.Add(version);
                row.Add(bottom);
                row.clicked += () =>
                {
                    if (joinable && entry.password && GoF2Remake.Multiplayer.NetGame.CleanPassword(GoF2Remake.Multiplayer.NetGame.JoinPassword).Length == 0)
                    {
                        // A password game: the field first (the server checks it).
                        SetMpStatus(Localization.Extra("mpEnterPassword", "This game needs a password: enter it under Join."));
                        mpJoinPassword?.Focus();
                    }
                    else if (joinable) WithName(() => StartCoroutine(LeaveForMultiplayer(entry.code)));
                    else if (mpStatus != null)
                        mpStatus.text = entry.Full ? Localization.Extra("mpGameFull", "That game is full.")
                            : entry.SameVersion && missingMods.Count > 0 ? string.Format(Localization.Extra("mpNeedsMods",
                                "Needs mods you don't have (or another version): {0}."), string.Join(", ", missingMods))
                            : entry.SameVersion && unallowed.Count > 0 ? GoF2Remake.Multiplayer.NetMods.ScriptRefusal(entry.mods)
                            : entry.version == GoF2Remake.Multiplayer.NetGame.Version
                            ? string.Format(Localization.Extra("mpOtherBuildText", "That game runs another build of {0}: only the same build can join."), entry.version)
                            : string.Format(Localization.Extra("mpOtherVersion", "That game runs version {0}, yours is {1}."), entry.version, GoF2Remake.Multiplayer.NetGame.Version);
                };
                mpServerList.Add(row);
            }
        }
        void ServerListNote(string text, bool busy = false)
        {
            serverListKey = "";
            mpServerList.Clear();
            serverPingRows.Clear();
            var note = new Label(text);
            note.AddToClassList("mp-server-empty");
            UiBusy.Mark(note, busy);
            mpServerList.Add(note);
        }
        /// <summary>The Multiplayer panel's status line; 'busy' puts the waiting arc before it (docs/UI-DESIGN.md "Waiting").</summary>
        void SetMpStatus(string text, bool busy = false)
        {
            if (mpStatus == null) return;
            mpStatus.text = text;
            UiBusy.Mark(mpStatus, busy && !string.IsNullOrEmpty(text));
        }
        string NoGamesText => coopPanelMode
            ? Localization.Extra("coopNoGames", "No open co-op campaigns right now. Host one, or join with a code.")
            : Localization.Extra("mpNoGames", "No public games right now. Host one, or join with a code.");
    }
}
