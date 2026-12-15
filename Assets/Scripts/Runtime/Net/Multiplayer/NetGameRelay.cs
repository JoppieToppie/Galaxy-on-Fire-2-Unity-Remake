// NetGameRelay.cs
// NetGame: Unity Relay: services and sign-in, the online host's allocation and join code, joining by code, online errors (part of the partial NetGame; its fields are in NetGame.cs).

using System;
using System.Collections.Generic;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Threading.Tasks;
using GoF2Remake.Data;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Relay;
using Unity.Services.Relay.Models;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GoF2Remake.Multiplayer
{
    public static partial class NetGame
    {
        /// <summary>The session's size, a host's own player included (the Host card, -maxplayers): Relay's connections, the
        /// server browser's "x / max", and the connection approval turns away a player past it (a local session too).</summary>
        public static int MaxPlayers
        {
            get => HostWantsCoop && !Dedicated ? CoopMaxPlayers : maxPlayers;   // a co-op campaign: its own (4 by default)
            set => maxPlayers = Mathf.Clamp(value, 2, MaxPlayersLimit);
        }
        /// <summary>A co-op campaign's size, the host included (the Co-op campaign screen's Max players, PlayerPrefs
        /// "mp_coop_max_players"): 4 by default, up to the session limit; MaxPlayers while co-op is hosted.</summary>
        public static int CoopMaxPlayers
        {
            get => Mathf.Clamp(PlayerPrefs.GetInt("mp_coop_max_players", CoopCampaign.DefaultCrew), 2, MaxPlayersLimit);
            set => PlayerPrefs.SetInt("mp_coop_max_players", Mathf.Clamp(value, 2, MaxPlayersLimit));
        }
        /// <summary>The game's version as shown (the build's date and time, BuildVersion); "editor" in the Editor.</summary>
        public static string Version => Application.isEditor ? "editor" : Application.version;
        /// <summary>What the sessions compare (the connection approval, the server browser): the code's fingerprint, the same
        /// for every build of the same code whenever it was built (BuildVersion.Fingerprint); the Editor carries an explicit wire version.</summary>
        public static string Protocol => Application.isEditor ? "editor-proxy4-coop2" : GoF2Remake.UI.BuildVersion.Fingerprint;
        /// <summary>"ABC123": a Relay join code (6 letters / digits, no dots or colons), not an address.</summary>
        public static bool IsJoinCode(string text)
        {
            text = (text ?? "").Trim();
            if (text.Length != 6) return false;
            foreach (char c in text) if (!char.IsLetterOrDigit(c) || c > 'z') return false;
            return true;
        }
        /// <summary>Unity Services up, no sign-in (what an issue report's upload needs, UI.IssueReportUpload); with the profile
        /// of -mpname, since whoever starts them first decides it.</summary>
        public static async Task StartServices()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                var options = new InitializationOptions();
                string profile = Profile();
                if (profile != null) options.SetProfile(profile);
                await UnityServices.InitializeAsync(options);
            }
            while (UnityServices.State == ServicesInitializationState.Initializing) await Task.Yield();
        }
        /// <summary>Unity Services up and this player signed in anonymously (a profile per -mpname, so two games on one
        /// machine are two players).</summary>
        public static async Task SignInForOnline()
        {
            await StartServices();
            // A sign-in that expired while offline (its refresh failed): signed out first, the cached session token kept,
            // so the same anonymous player signs in again (a dedicated server starting again after a lost connection).
            if (AuthenticationService.Instance.IsExpired) AuthenticationService.Instance.SignOut(false);
            if (!AuthenticationService.Instance.IsSignedIn) await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }
        static string Profile()
        {
            string name = DedicatedServer.Enabled ? "server" : NameOverride;
            if (string.IsNullOrEmpty(name)) return null;
            var sb = new System.Text.StringBuilder();
            foreach (char c in name) if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9') || c == '-' || c == '_') sb.Append(c);
            return sb.Length == 0 ? null : sb.ToString(0, Math.Min(sb.Length, 30));
        }
        /// <summary>Before hosting online: signs in, reserves a Relay allocation and its join code (StartHost / StartServer
        /// then use it) for MaxPlayers; 'listName' non-null = listed in the server browser under that name. False = Status
        /// says why.</summary>
        public static async Task<bool> PrepareOnlineHost(string listName = null)
        {
            Status = "";
            hostAllocation = null;
            JoinCode = null;
            HostRegion = "";
            listPending = listName != null;
            NetGame.listName = listName;
            try
            {
                await SignInForOnline();
                // Relay's connections are the others: a player host is one of the session's players.
                int connections = DedicatedServer.Enabled ? MaxPlayers : MaxPlayers - 1;
                const int RelayMaxConnections = 100;
                if (connections > RelayMaxConnections) { Status = "Relay supports up to 100 remote players."; return false; }
                var allocation = await RelayService.Instance.CreateAllocationAsync(Mathf.Clamp(connections, 1, RelayMaxConnections));
                JoinCode = await RelayService.Instance.GetJoinCodeAsync(allocation.AllocationId);
                hostAllocation = allocation;
                HostRegion = allocation.Region ?? "";
                return true;
            }
            catch (Exception e)
            {
                Status = OnlineError(e, null);
                Debug.LogWarning("NetGame: Relay allocation failed: " + e);
                JoinCode = null;
                return false;
            }
        }
        /// <summary>Joins an online session by its join code: signs in, joins its Relay allocation, connects. False = Status
        /// says why; true = connecting (as StartClient).</summary>
        public static async Task<bool> StartClientOnline(string code)
        {
            code = (code ?? "").Trim().ToUpperInvariant();
            PrepareSession();
            hostEndReason = null;
            JoinAllocation join;
            try
            {
                await SignInForOnline();
                join = await RelayService.Instance.JoinAllocationAsync(code);
            }
            catch (Exception e)
            {
                Status = OnlineError(e, code);
                Debug.LogWarning("NetGame: Relay join failed: " + e);
                sessionGame = false;   // no session started
                return false;
            }
            var m = EnsureManager();
            NetDirectSecurity.Relay(join.HostConnectionData, false);
            Transport.SetRelayServerData(join.ToRelayServerData(RelayConnection));
            m.NetworkConfig.ConnectionData = Payload();
            if (!m.StartClient())
            {
                Status = Localization.Extra("mpJoinFailed", "Could not connect.");
                Shutdown();
                return false;
            }
            NetAdmission.ClientConnected(); // bound the initial approval phase as well as the later challenge
            JoinCode = code;
            return true;
        }
        /// <summary>NetLobby: a failed request's reason for the menu.</summary>
        internal static void SetOnlineError(Exception e) => Status = OnlineError(e, null);
        /// <summary>The name an online host lists its session under: the pilot's.</summary>
        public static string DefaultSessionName()
        {
            string n = Clean(PlayerName);
            return string.Format(Localization.Extra("mpSessionName", "{0}'s universe"), n.Length > 0 ? n : Localization.Extra("mpAPilot", "A pilot"));
        }
        /// <summary>Running online and asked to be listed: into the server browser.</summary>
        static void PublishIfListed(bool dedicated)
        {
            bool list = listPending && JoinCode != null;
            listPending = false;
            if (!list) return;
            string host = dedicated ? Localization.Extra("mpDedicated", "Dedicated server") : (Clean(PlayerName).Length > 0 ? Clean(PlayerName) : "Player 1");
            // The lobby's size counts every player, a host's own too (like the browser's player count).
            NetLobby.Publish(listName ?? DefaultSessionName(), host, JoinCode, MaxPlayers, dedicated);
        }
        static string OnlineError(Exception e, string code)
        {
            if (e is RelayServiceException r && code != null
                && (r.Reason == RelayExceptionReason.JoinCodeNotFound || r.Reason == RelayExceptionReason.EntityNotFound || r.Reason == RelayExceptionReason.AllocationNotFound))
                return string.Format(Localization.Extra("mpNoCode", "No game found with join code {0}."), code);
            if (e is RequestFailedException f && (f.ErrorCode == CommonErrorCodes.TransportError || f.ErrorCode == CommonErrorCodes.Timeout || f.ErrorCode == CommonErrorCodes.ServiceUnavailable))
                return Localization.Extra("mpOffline", "Can't reach Unity's servers: online play needs an internet connection.");
            return string.Format(Localization.Extra("mpOnlineFailed", "Online play failed: {0}"), Describe(e));
        }
        /// <summary>An exception's message with its inner ones (Unity Services' "Some services couldn't be initialized. Look
        /// at inner exceptions" says nothing on its own).</summary>
        static string Describe(Exception e)
        {
            var parts = new List<string>();
            void Add(Exception x, int depth)
            {
                if (x == null || depth > 4) return;
                string m = (x.Message ?? "").Trim();
                if (m.Length > 0 && !parts.Contains(m)) parts.Add(m);
                if (x is AggregateException agg) foreach (var inner in agg.InnerExceptions) Add(inner, depth + 1);
                else Add(x.InnerException, depth + 1);
            }
            Add(e, 0);
            string text = string.Join(" → ", parts);
            return text.Length > 400 ? text.Substring(0, 400) + "…" : text;
        }
    }
}
