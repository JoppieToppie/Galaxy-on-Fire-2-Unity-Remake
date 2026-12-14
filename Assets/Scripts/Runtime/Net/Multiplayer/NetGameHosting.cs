// NetGameHosting.cs
// NetGame: Hosting a session (StartHost), the co-op and persistent-world choices, the dedicated server (StartServer, Kick, StopServer) (part of the partial NetGame; its fields are in NetGame.cs).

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
        /// <summary>Hosts: online when PrepareOnlineHost reserved an allocation just before, else on this device's port.</summary>
        public static bool StartHost()
        {
            if (NetHostPassword.Unavailable)
            {
                Status = Localization.Extra("mpPasswordLoadFailed", "The remembered password could not be read. Enter a password or clear the field before hosting.");
                return false;
            }
            var relay = hostAllocation;
            hostAllocation = null;
            PrepareSession();
            NetAdmission.PublicJoins = PlayerPrefs.GetString("mp_set_publicjoins", "off") == "on";
            CoopSession = HostWantsCoop;
            ushort port = HostPort;
            if (relay == null && !CanHost(port)) { Shutdown(); return false; }
            string staged = null;
            if (CoopSession && CoopNewCampaign >= 0 && !NetCoop.StageCrew(out staged)) { Shutdown(); return false; }
            bool started = false;
            try { return started = StartPreparedHost(relay, port); }
            catch { Shutdown(); throw; }
            finally { NetCoop.FinishCrew(staged, started); }
        }

        static bool StartPreparedHost(Allocation relay, ushort port)
        {
            // The co-op campaign's game: a new one, or the host's save slot (refused: Status says why).
            if (CoopSession && !NetCoop.PrepareHost(CoopNewCampaign, CoopSlot)) { Shutdown(); return false; }
            if (!Dedicated)
            {
                // A player host's own Gameplay options, the co-op save's game rules (a server: Boot); before the hosted world's
                // saved settings, which used to be overwritten by them.
                NetRules.Host = NetRules.FromOptions(CoopSession ? NetCoop.HostSlotSave : null, out int kaamoLevel);
                NetRules.HostKaamoLevel = kaamoLevel;
                NetRules.HostFlight = SessionRules.DefaultFlight;   // each player's own flight model; an admin's /flightmodel changes it
            }
            if (!SetUpHostedWorld()) return false;
            if (!Dedicated) { FreeRoamEconomy = Economy.Android; NetServerSettings.ApplyHostChoices(); }   // the main menu's Session settings window wins
            // Free roam on the economy chosen (PrepareSession set Android); a co-op campaign keeps its save's (NetCoop.PrepareHost).
            if (!CoopSession && Session.Economy != FreeRoamEconomy) { Session.Economy = NetSession.Economy = FreeRoamEconomy; ResetDb(); }
            if (!BeginHostMods()) return false;
            if (CoopSession && !NetCoop.LoadHostSave()) { Shutdown(); return false; }   // its items under the session's mods
            Seed = Environment.TickCount & 0x7fffffff;
            var m = EnsureManager();
            // Online through the Relay allocation; locally listening on every adapter (LAN, Wi-Fi, a VPN like Hamachi): any
            // address of this device reaches it.
            if (relay != null) { NetDirectSecurity.Relay(relay.ConnectionData, true); Transport.SetRelayServerData(relay.ToRelayServerData(RelayConnection)); }
            else
            {
                JoinCode = null;
                try { NetDirectSecurity.Host(Transport, port); }
                catch (Exception e)
                {
                    Status = string.Format(Localization.Extra("mpHostFailed", "Could not start hosting on port {0}."), port) + " " + e.Message;
                    Shutdown();
                    return false;
                }
                Transport.SetConnectionData("127.0.0.1", port, "0.0.0.0");
            }
            if (!NetAdmission.InitializeHost() || !m.StartHost())
            {
                if (Status.Length == 0) Status = string.Format(Localization.Extra("mpHostFailed", "Could not start hosting on port {0}."), port);
                Shutdown();
                return false;
            }
            var state = UnityEngine.Object.Instantiate(Resources.Load<GameObject>($"{PrefabFolder}/NetState"));
            state.GetComponent<NetState>().SetSeed(Seed);
            state.GetComponent<NetworkObject>().CheckObjectVisibility = NetAdmission.Visible;
            state.GetComponent<NetworkObject>().Spawn(false);
            SpawnPlayer(NetworkManager.ServerClientId);
            if (JoinCode != null) GUIUtility.systemCopyBuffer = JoinCode;
            else GUIUtility.systemCopyBuffer = NetDirectSecurity.Address(LocalAddress() + ":" + port);   // ready to paste to friends
            PublishIfListed(false);
            // A persistent world: the host signs in to its own profile like any player (NetProfileClient: the world is
            // entered once the profile has arrived), else a fresh game at once.
            if (PersistentHost) NetProfileClient.Begin(NetProfiles.ServerId, Seed);
            else EnterWorld(newPilot: true);
            return true;
        }
        /// <summary>The co-op campaign's enemy strength, % per player past the first (the Host card, PlayerPrefs
        /// "mp_coop_strength"; CoopCampaign.Strength; /coop changes it while hosting).</summary>
        public static int CoopStrength
        {
            get => PlayerPrefs.GetInt("mp_coop_strength", CoopCampaign.DefaultStrength);
            set => PlayerPrefs.SetInt("mp_coop_strength", Mathf.Clamp(value, 0, 200));
        }
        /// <summary>The co-op campaign's enemy spawning, % more hostile ships per player past the first (the Host card,
        /// PlayerPrefs "mp_coop_spawns", Off by default; CoopCampaign.Spawns; /coop changes it while hosting).</summary>
        public static int CoopSpawns
        {
            get => PlayerPrefs.GetInt("mp_coop_spawns", CoopCampaign.DefaultSpawns);
            set => PlayerPrefs.SetInt("mp_coop_spawns", Mathf.Clamp(value, 0, 200));
        }
        /// <summary>The co-op campaign's story credits are shared out across the crew (PlayerPrefs "mp_coop_split", on by default).</summary>
        public static bool CoopSplitRewards
        {
            get => PlayerPrefs.GetInt("mp_coop_split", 1) != 0;
            set => PlayerPrefs.SetInt("mp_coop_split", value ? 1 : 0);
        }
        /// <summary>The co-op crew owns the Kaamo Club from the start (PlayerPrefs "mp_coop_kaamo", on by default like single
        /// player's new-game option; CoopCampaign.KaamoOwned).</summary>
        public static bool CoopKaamo
        {
            get => PlayerPrefs.GetInt("mp_coop_kaamo", 1) != 0;
            set => PlayerPrefs.SetInt("mp_coop_kaamo", value ? 1 : 0);
        }
        /// <summary>Where the co-op campaign keeps its guests' games (the host's own is in the save slots, SaveGame.HostSaves).</summary>
        public static string CoopFolder => System.IO.Path.Combine(GoF2Remake.GamePaths.Data, "CoopCampaign");
        /// <summary>Where a persistent hosted world keeps its files (the dedicated server's ServerProfiles layout).</summary>
        public static string HostedWorldFolder => System.IO.Path.Combine(GoF2Remake.GamePaths.Data, "HostedWorld");
        /// <summary>StartHost, before the NetState spawns: the persistent world's profiles and settings, or none.</summary>
        static bool StartProfiles()
        {
            if (NetProfiles.Start()) return true;
            Status = "Cannot load accounts.json. Restore a verified current account index before hosting.";
            Shutdown();
            return false;
        }

        static bool SetUpHostedWorld()
        {
            PersistentHost = HostWantsPersistent || CoopSession;
            NetProfiles.Configure(PersistentHost, NetProfiles.DefaultEarnPerMinute, CoopSession ? CoopFolder : PersistentHost ? HostedWorldFolder : null);
            if (!PersistentHost) return true;
            // The Host card's choices win over the saved settings (they are its "command line").
            NetServerSettings.Load(option => option == "-password" || option == "-maxplayers" || option == "-allowdebug" || option == "-name");
            if (!StartProfiles()) return false;
            NetPlayerStations.Start();   // durable player-built stations, before NetState accepts world actions
            Debug.Log($"NetGame: hosting a {(CoopSession ? "co-op campaign" : "persistent world")} in {NetProfiles.Folder}.");
            return true;
        }
        static bool BeginHostMods()
        {
            if (NetMods.BeginHost()) return true;
            Status = "Cannot host with this many mods. Reduce the selected mod list and try again.";
            Debug.LogWarning(Status);
            Shutdown();
            return false;
        }

        /// <summary>A dedicated server (DedicatedServer, the -server command line): the session's world without a player of
        /// its own: no NetPlayer, no scene, listening on every adapter. The host's bookkeeping (NetState, the shared stock,
        /// squads, missions, crate claims, the chat relay) runs as with a host; the orbits are run by the players in them.</summary>
        public static bool StartServer(ushort port, bool keepSeed = false)
        {
            var relay = hostAllocation;
            hostAllocation = null;
            PrepareSession();
            Session.Economy = NetSession.Economy = FreeRoamEconomy;
            ResetDb();
            if (!BeginHostMods()) return false;
            Dedicated = true;
            if (Array.Exists(Environment.GetCommandLineArgs(), a => a.Equals("-publicjoins", StringComparison.OrdinalIgnoreCase))) NetAdmission.PublicJoins = true;
            if (!StartProfiles()) return false;
            NetPlayerStations.Start();   // durable player-built stations, before NetState accepts world actions
            if (!keepSeed || Seed == 0) Seed = Environment.TickCount & 0x7fffffff;   // a restart keeps the world's asteroid fields
            var m = EnsureManager();
            if (relay == null && !CanHost(port)) { Shutdown(); return false; }
            if (relay != null) { NetDirectSecurity.Relay(relay.ConnectionData, true); Transport.SetRelayServerData(relay.ToRelayServerData(RelayConnection)); }
            else
            {
                JoinCode = null;
                try { NetDirectSecurity.Host(Transport, port); }
                catch (Exception e)
                {
                    Status = string.Format(Localization.Extra("mpHostFailed", "Could not start hosting on port {0}."), port) + " " + e.Message;
                    Shutdown();
                    return false;
                }
                Transport.SetConnectionData("0.0.0.0", port, "0.0.0.0");
            }
            if (!NetAdmission.InitializeHost() || !m.StartServer())
            {
                if (Status.Length == 0) Status = string.Format(Localization.Extra("mpHostFailed", "Could not start hosting on port {0}."), port);
                Shutdown();
                return false;
            }
            var state = UnityEngine.Object.Instantiate(Resources.Load<GameObject>($"{PrefabFolder}/NetState"));
            state.GetComponent<NetState>().SetSeed(Seed, true);
            state.GetComponent<NetworkObject>().CheckObjectVisibility = NetAdmission.Visible;
            state.GetComponent<NetworkObject>().Spawn(false);
            PublishIfListed(true);
            return true;
        }
        /// <summary>The players connected to this server, not counting a host's own.</summary>
        static int OthersConnected => manager == null ? 0 : manager.ConnectedClientsIds.Count - (manager.IsHost ? 1 : 0);
        /// <summary>The dedicated server: players connected (the host's own isn't one).</summary>
        public static IReadOnlyList<ulong> ClientIds => manager != null && manager.IsServer ? manager.ConnectedClientsIds : Array.Empty<ulong>();
        /// <summary>Server: drops a player with a reason (their game shows it, like the host ending the session).</summary>
        public static bool Kick(ulong clientId, string reason)
        {
            if (manager == null || !manager.IsServer || clientId == NetworkManager.ServerClientId || !manager.ConnectedClients.ContainsKey(clientId)) return false;
            manager.DisconnectClient(clientId, reason);
            return true;
        }
        /// <summary>The dedicated server stops: the players hear why first (Shutdown), then the process quits.</summary>
        public static void StopServer()
        {
            quitAfter = true;
            Shutdown();
            if (!closing) Application.Quit();
        }
    }
}
