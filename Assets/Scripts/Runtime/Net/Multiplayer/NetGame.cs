// NetGame.cs
// Remake-only multiplayer (Netcode for GameObjects over Unity Transport): one shared game world. Online sessions go
// through Unity Relay (Multiplayer Services: the host gets a join code, the others join with it, no address or port
// forwarding; anonymous Unity Authentication), listed in the server browser unless the host keeps it to its code
// (NetLobby, Unity Lobby); local ones by direct IP, port 7777.
// The main menu's Multiplayer panel hosts or joins; every player starts a fresh free-play game docked at Dis (70) and then
// plays it like single player: their own scenes (Space for their orbit, Station for their hangar), economy, jumps and
// docking. No scene synchronisation: the network objects live in DontDestroyOnLoad and each player shows only what is
// where they are.
//   NetState      the world (spawned by the host): the world seed (every orbit's asteroid field), destroyed asteroids per
//                 station, the spawn / despawn requests of the players who run an orbit.
//   NetPlayer     one per player: where they are (station; in space, in the hangar, taking off), their ship, pose, name,
//                 hull; in space the others there see the ship, in a hangar the others docked there see it land, park
//                 and take off (NetHangar, HangarTraffic's guests).
//   NetOrbit      a player's own Space level: the first player in an orbit runs its NPC traffic and crates (the orbit
//                 authority) and shows them to the others there as NetProxy / NetCrate objects it owns; the others' levels
//                 build no traffic. Asteroids: the same field for everyone, destruction shared.
//   Shots, hits on proxies and crate claims go between the players in the same orbit (NetShotSender / NetShotMirror,
//   NetProxy, NetCrate); an orbit's objects, poses and shots reach only the players there (NetInterest, NetPoses), and
//   when the game running an orbit leaves it the next runner takes every object over (NetState.HandOver). Nothing is
//   saved to the single-player slots (SaveGame), and the game never pauses (Time.timeScale stays 1). A dedicated server keeps player profiles instead (NetProfiles / NetProfileClient).
// Network prefabs: Resources/GoF2Net (GoF2 > Build > Network Prefabs).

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
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class NetGame
    {
        public const ushort DefaultPort = 7777;

        /// <summary>The port this device hosts on (the menu's port field, PlayerPrefs "mp_port").</summary>
        public static ushort HostPort
        {
            get { int p = PlayerPrefs.GetInt("mp_port", DefaultPort); return p >= 1024 && p <= 65535 ? (ushort)p : DefaultPort; }
            set => PlayerPrefs.SetInt("mp_port", value);
        }
        /// <summary>Where every session game starts docked (and a profile without a station goes): Dis (70), the
        /// Supernova add-on's start.</summary>
        public const int Station = NetSession.StartStation;
        public const string PrefabFolder = "GoF2Net";
        public static readonly string[] PrefabNames = { "NetPlayer", "NetProxy", "NetState", "NetCrate" };
        const string StationScene = "Station", MenuScene = "MainMenu";

        static NetworkManager manager;
        static readonly HashSet<ulong> playersSpawned = new HashSet<ulong>();
        static bool worldEntered, transportConnected, sessionGame, directConnecting;
        static int joinEpoch;

        /// <summary>A session runs (hosting, or a client connecting / connected); not while the host is closing it.</summary>
        public static bool Active => manager != null && (manager.IsListening || directConnecting) && !closing;

        /// <summary>The game in memory is a session's (from PrepareSession until the main menu opens after it), even once the
        /// connection is gone: SaveGame never saves it, and a level loaded after the session ended goes to the menu.</summary>
        public static bool SessionGame => sessionGame || Active;

        /// <summary>The session is gone but its game is still loaded (SpaceLevel / StationLevel then go to the main menu).</summary>
        public static bool SessionLost => sessionGame && !Active;

        /// <summary>The main menu opened: a session that has ended leaves nothing behind.</summary>
        public static void OnMainMenu()
        {
            if (!Active) { sessionGame = false; NetMods.End(); NetArenaClient.Reset(); }   // single player's mods back, no arena match
        }

        // Play mode without a domain reload keeps statics: a fresh start (also builds, where it changes nothing).
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            manager = null;
            directConnecting = false; joinEpoch++; NetDirectSecurity.Stop();
            closing = quitAfter = worldEntered = transportConnected = sessionGame = lostHandled = false;
            Dedicated = false;
            CoopSession = false;
            hostEndReason = null;
            JoinCode = null;
            hostAllocation = null;
            HostRegion = "";
            listPending = false;
            playersSpawned.Clear();
        }
        public static bool IsServer => Active && manager.IsServer;
        public static ulong LocalId => Active ? manager.LocalClientId : 0;
        /// <summary>Connected to the host (or hosting).</summary>
        public static bool Connected => Active && (manager.IsServer || (manager.IsConnectedClient && NetAdmission.ClientVerified && NetState.Instance != null && NetState.Instance.IsSpawned));
        static Database db;
        static int dbMods = -1;
        /// <summary>The game data, loaded once for the multiplayer code's look-ups (turrets, models), and again whenever the
        /// mods change (ModManager.Revision): loaded before the mods were on (the main menu), single player's missions and
        /// events (the event commands look up through it) found no mod ship or item, so a mod's spawns and rewards failed.</summary>
        internal static Database Db
        {
            get
            {
                // Also again for another economy (a co-op campaign's, set after the session's first look-up).
                if (db == null || dbMods != Modding.ModManager.Revision || db.Economy != Session.Economy)
                { db = Database.Load(); dbMods = Modding.ModManager.Revision; }
                return db;
            }
        }

        /// <summary>The session's mods changed (NetMods): the tables are read again on next use.</summary>
        internal static void ResetDb() => db = null;

        /// <summary>The world's seed (the host picks it, NetState carries it to the clients).</summary>
        public static int Seed { get; private set; }

        /// <summary>An orbit's asteroid seed: the same field for every player there, a different one per station.</summary>
        public static int OrbitSeed(int station) => unchecked(Seed * 31 + (station + 1000) * 7919);
        public const int MaxNameLength = 20;

        /// <summary>The player's name, shown to the others (lock plate, NetPlayer); the menu's name field, PlayerPrefs
        /// "mp_name". Empty = "Player N".</summary>
        public static string PlayerName
        {
            get => NameOverride ?? PlayerPrefs.GetString("mp_name", "");
            set => PlayerPrefs.SetString("mp_name", Clean(value));
        }

        /// <summary>A name for this process only (not saved), null = PlayerName's own: -mpname on the command line.</summary>
        public static string NameOverride = CommandLineValue("-mpname");

        /// <summary>-mpjoin &lt;address&gt; on the command line (testing): the main menu skips its intro and joins, null = none.</summary>
        public static readonly string AutoJoinAddress = CommandLineValue("-mpjoin");

        /// <summary>Testing, development builds only: -mpdock docks this player once, a few seconds into their first flight;
        /// -mpaccept accepts squad invitations while docked (NetPlayer), so the real squad flow runs without a hand on it;
        /// -mphost hosts from the main menu (a phone: adb shell am start ... -e unity "-mphost");
        /// -mptrade answers trades (NetTradeClient): accepts a request while docked, offers 500 credits, accepts once the other
        /// side has; -mpgunner takes the first squadmate's gunner seat once, both docked at one station (NetGunner).</summary>
        public static readonly bool TestDock = TestFlag("-mpdock"), TestAccept = TestFlag("-mpaccept"), TestHost = TestFlag("-mphost"),
                                    TestTrade = TestFlag("-mptrade"), TestGunner = TestFlag("-mpgunner");

        /// <summary>Testing, development builds only: -mplaunch N launches from the hangar once, N seconds after docking (the
        /// bandwidth measurement's client, docs/notes/multiplayer-sync.md "Bandwidth"); 0 = off.</summary>
        public static readonly float TestLaunch =
            Debug.isDebugBuild && float.TryParse(CommandLineValue("-mplaunch"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float seconds) ? Mathf.Max(1f, seconds) : 0f;

        static bool TestFlag(string flag) =>
            Debug.isDebugBuild && Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, flag, StringComparison.OrdinalIgnoreCase));

        /// <summary>The value after 'flag' on the command line, null = none. Unity drops empty arguments (a launcher's
        /// -password "" arrives as -password -maxplayers ...), so another option right after it (a dash and a letter) means
        /// no value; a lone "-" (-logFile -) is a value.</summary>
        internal static string CommandLineValue(string flag)
        {
            var args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (!string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) continue;
                string next = args[i + 1];
                return next.Length > 1 && next[0] == '-' && char.IsLetter(next[1]) ? null : next;
            }
            return null;
        }

        /// <summary>Trimmed, at most MaxNameLength characters, no rich-text tags (the lock plate is a rich-text Label).</summary>
        public static string Clean(string name)
        {
            return NetChat.Clean((name ?? "").Trim(), MaxNameLength);
        }

        /// <summary>A session ended while playing: the main menu opens the Multiplayer panel with a popup of Status.</summary>
        public static bool PopupPending { get; private set; }

        /// <summary>The main menu: the pending popup's text, once.</summary>
        public static bool TakePopup(out string text)
        {
            text = Status;
            bool pending = PopupPending;
            PopupPending = false;
            return pending && !string.IsNullOrEmpty(text);
        }

        /// <summary>Why the last session ended or failed ("" = none), shown by the menu.</summary>
        public static string Status { get; internal set; } = "";

        // ---- Unity Relay (online sessions) ------------------------------------------------------------------

        /// <summary>The default and the largest session (players, a host's own included; Relay takes at most 100).</summary>
        public const int DefaultMaxPlayers = 16, MaxPlayersLimit = 150;

        static int maxPlayers = DefaultMaxPlayers;

        // The listing PrepareOnlineHost asked for (StartHost / StartServer publish it once running).
        static bool listPending;
        static string listName;
        const string RelayConnection = "dtls";   // encrypted UDP (WSS is only for web players)

        /// <summary>The online session's join code (the host's, and the code a client joined with), null = a local session.</summary>
        public static string JoinCode { get; private set; }
        static Allocation hostAllocation;

        /// <summary>The Unity Relay region an online session runs through (Allocation.Region, "europe-west4"), empty
        /// for a local one: the listing carries it, so the browser can say where a game is and measure the round trip
        /// to it (NetPing).</summary>
        public static string HostRegion { get; private set; } = "";

        // ---- Hosting and the dedicated server --------------------------------------------------------------------

        /// <summary>The Host card's World choice (PlayerPrefs "mp_persistent"): the hosted session keeps every player's profile,
        /// the factions, bans, staff, news and server settings on this device (HostedWorldFolder), like a dedicated
        /// server; else a fresh game nothing of which is kept.</summary>
        public static bool HostWantsPersistent { get; set; }

        /// <summary>The session this game hosts is a persistent world (StartHost with HostWantsPersistent, or a co-op campaign).</summary>
        public static bool PersistentHost { get; private set; }

        /// <summary>The Co-op campaign screen is open (MainMenu's co-op mode): hosting starts the host's co-op campaign
        /// (NetCoop, CoopCampaign), kept in CoopFolder like a persistent world.</summary>
        public static bool HostWantsCoop { get; set; }

        /// <summary>The co-op campaign to start: -1 = go on with the host's save slot CoopSlot, else a new game of that
        /// Campaign (the crew's old games in CoopFolder kept as CoopFolder + ".old").</summary>
        public static int CoopNewCampaign { get; set; } = -1;

        /// <summary>A new co-op campaign's economy (the host's pick after the campaign; a continued save keeps its own,
        /// CoopCampaign.HostEconomy).</summary>
        public static Economy CoopEconomy { get; set; } = Economy.Default;

        /// <summary>Remake (players' request, 2026-11-12): a free-roam session's economy, the server setting "economy"
        /// (-economy, the Session settings window); Android unless chosen. Read at the start of hosting.</summary>
        public static Economy FreeRoamEconomy { get; set; } = Economy.Android;

        /// <summary>The single-player save slot the host's co-op campaign continues (CoopNewCampaign -1).</summary>
        public static int CoopSlot { get; set; } = -1;

        /// <summary>The session this game hosts is a co-op campaign (StartHost with HostWantsCoop).</summary>
        public static bool CoopSession { get; private set; }

        /// <summary>This process is a dedicated server (StartServer): no player, no scenes, no visuals of the others.</summary>
        public static bool Dedicated { get; private set; }

        // ---- Joining and entering the world ----------------------------------------------------------------------

        public static bool StartClient(string address)
        {
            PrepareSession();
            hostEndReason = null;
            if (!NetDirectSecurity.Parse(address, out string plain, out byte[] pin))
            {
                Status = "Copy the host’s secure address (address#fingerprint), or use a Relay join code.";
                sessionGame = false;   // no session started
                return false;
            }
            if (!ParseAddress(plain, out string ip, out ushort port))
            {
                Status = string.Format(Localization.Extra("mpBadAddress", "\"{0}\" is not an address (like 192.168.1.20 or 192.168.1.20:7778)."), plain);
                sessionGame = false;
                return false;
            }
            var m = EnsureManager();
            directConnecting = true;
            ConnectDirect(m, ip, port, pin, ++joinEpoch);
            return true;   // verification and the pinned DTLS handshake finish asynchronously
        }

        static async void ConnectDirect(NetworkManager m, string ip, ushort port, byte[] pin, int epoch)
        {
            try
            {
                string certificate = await NetDirectSecurity.Fetch(ip, port, pin);
                if (epoch != joinEpoch || manager != m) return;
                NetDirectSecurity.Client(Transport, certificate, pin);
                Transport.SetConnectionData(ip, port);
                m.NetworkConfig.ConnectionData = Payload();
                directConnecting = false;
                if (!m.StartClient()) { Status = Localization.Extra("mpJoinFailed", "Could not connect."); Shutdown(); }
                else NetAdmission.ClientConnected(); // register and start the deadline before NGO approval arrives
            }
            catch (Exception ex)
            {
                if (epoch != joinEpoch || manager != m) return;
                Status = ex.Message;
                ShutdownNow();
                sessionGame = false;
            }
        }

        /// <summary>The world's state is here (the host at once, a client when NetState spawns): the seed, then the game
        /// starts docked at Dis (no fly-in: the others see the ship appear on a pad), a new free-play game.</summary>
        internal static void EnterWorld(int seed = -1, bool newPilot = false)
        {
            if (worldEntered) return;
            if (seed >= 0) Seed = seed;
            // A new co-op campaign: the crew gathers in its lobby (the menu) until the host's Start (NetCoop.OnStarted).
            if (NetCoop.WaitsInLobby) { InLobby = true; return; }
            InLobby = false;
            // A new pilot who came through the menu picks how they start first (ChooseStart); scripted games keep Dis' Betty.
            if (newPilot && StartChoiceOffered && !CoopSession && !NetCoop.Active && !Dedicated) { ChoosingStart = true; return; }
            worldEntered = true;
            Session.DockedFromSpace = false;
            NetMotd.RequestOnEnter();   // the server's message of the day (shown unless already seen)
            // A co-op campaign's prologue starts in flight (step 0 in the Dareius belt), everything else docked.
            string scene = NetCoop.StartsInFlight ? SpaceScene : StationScene;
            // The session's mods' ship models first (NetMods: a joining game has just turned the session's mods on).
            Modding.ModShips.WhenReady(() => { if (Active) SceneManager.LoadScene(scene); });
        }

        const string SpaceScene = "Space";

        /// <summary>This game waits in a new co-op campaign's lobby (the main menu shows it, MainMenuMultiplayer).</summary>
        public static bool InLobby { get; private set; }

        /// <summary>The main menu started this session and shows the start picker (a new pilot's ChoosingStart); off for
        /// scripted sessions (tests, -mpname clients), which start in Dis' Betty.</summary>
        public static bool StartChoiceOffered;

        /// <summary>A new pilot waits in the menu's start picker until ChooseStart.</summary>
        public static bool ChoosingStart { get; private set; }

        /// <summary>The start picker's answer: a race's start (0..3) or StartKits.Freelancer, then into the world.</summary>
        public static void ChooseStart(int race)
        {
            if (!ChoosingStart) return;
            ChoosingStart = false;
            StartKits.Apply(Db, race, new System.Random());
            EnterWorld();
        }

        static bool closing, quitAfter, lostHandled;
        static string hostEndReason;

        /// <summary>The main menu: hosting or joining threw (a bug, or data it couldn't read). The half-started session goes,
        /// and the reason is the panel's status line instead of the menu waiting on its fade or "Connecting..." for good.</summary>
        public static void AbortStart(Exception e)
        {
            Debug.LogException(e);
            try { Shutdown(); }
            catch (Exception again) { Debug.LogException(again); }
            Status = string.Format(Localization.Extra("mpStartError", "Couldn't start the session: {0}"), e.GetBaseException().Message);
        }

        /// <summary>A joining game that can't play this session (NetState: a script mod not allowed here): it leaves before
        /// the world is built, the reason in the panel's status line like a failed join's.</summary>
        internal static void RefuseJoin(string reason)
        {
            lostHandled = true;
            Shutdown();
            sessionGame = false;
            Status = reason;
        }

        // ---- Ending the session ----------------------------------------------------------------------------------

        /// <summary>Ends the session (leaving to the main menu, a failed connection). The host with players connected tells
        /// them why first and closes a moment later (NetDelayedShutdown), so the reason reaches them.</summary>
        public static void Shutdown()
        {
            // Leaving a server that keeps profiles: the game as it is now goes up first (queued before the disconnect).
            if (manager != null && !manager.IsServer && manager.IsConnectedClient && !closing) NetProfileClient.Upload();
            // A persistent hosted world: the host's own game straight into its profile (no network in between).
            if (manager != null && manager.IsHost && PersistentHost && worldEntered && !closing)
            {
                NetTrade.SettleBeforeSave(manager.LocalClientId);
                NetProfileClient.SaveHostNow();
            }
            NetCoop.EndHost();   // the co-op host's game saves no more
            NetAudit.Tick(true);   // the server's shop runs still open, into the log
            NetChat.Clear();
            NetSquad.Clear();
            NetFollow.Clear();
            NetDistress.ClearTrip();
            NetGunner.Clear();
            NetLead.Clear();
            NetTradeClient.Clear();
            worldEntered = false;
            ChoosingStart = StartChoiceOffered = false;
            if (manager == null || closing) return;
            if (manager.IsServer && manager.IsListening && OthersConnected > 0 && NetState.Instance != null && NetState.Instance.IsSpawned)
            {
                closing = true;
                NetState.Instance.SessionEndingRpc(Localization.Extra("mpHostLeft", "The host ended the session."));
                manager.gameObject.AddComponent<NetDelayedShutdown>().Run(0.35f, quitAfter);
                return;
            }
            ShutdownNow();
        }

        /// <summary>Closing the game while hosting others: the quit waits for their goodbye (Shutdown), then goes on.</summary>
        static bool WantsToQuit()
        {
            if (manager == null || closing || !manager.IsServer || !manager.IsListening || OthersConnected == 0) return true;
            quitAfter = true;
            Shutdown();
            return !closing;
        }

        /// <summary>NetState: the host announced the end (the next disconnect's reason).</summary>
        internal static void OnHostEnding(string reason) => hostEndReason = reason;

        /// <summary>Closes the session at once (Shutdown, NetDelayedShutdown).</summary>
        public static void ShutdownNow()
        {
            GoF2Remake.Events.EventRules.ResetSession();
            directConnecting = false;
            joinEpoch++;
            NetDirectSecurity.Stop();
            closing = false;
            quitAfter = false;
            InLobby = false;
            playersSpawned.Clear();
            if (manager == null) return;
            manager.OnClientConnectedCallback -= OnClientConnected;
            manager.OnClientDisconnectCallback -= OnClientDisconnect;
            manager.OnClientStopped -= OnStopped;
            manager.OnServerStopped -= OnServerStopped;
            if (manager.IsServer) NetWorld.ServerStop();
            if (manager.IsListening) manager.Shutdown();
            // A moment later: Netcode finishes its shutdown at the end of the frame (destroyed at once, its OnDestroy shut the
            // transport down a second time: "DisconnectRemoteClient should only be called on a listening server!").
            UnityEngine.Object.Destroy(manager.gameObject, 0.25f);
            manager = null;
            JoinCode = null;   // the Relay allocation goes with the host's connection
            listPending = false;
            NetLobby.Unpublish();
            if (SceneManager.GetActiveScene().name == MenuScene) sessionGame = false;   // already back in the menu
            // The session's objects live in DontDestroyOnLoad: gone with it (after Netcode's own shutdown, like the manager).
            foreach (var n in UnityEngine.Object.FindObjectsByType<NetworkObject>(FindObjectsInactive.Include))
                if (n != null) UnityEngine.Object.Destroy(n.gameObject, 0.3f);
        }

        // ---- Ports and local addresses ---------------------------------------------------------------------------

        /// <summary>A port the last host attempt found free after the one in use (the menu fills it in), 0 = none.</summary>
        public static int SuggestedPort { get; private set; }

        // ---- Session setup (the NetworkManager) ------------------------------------------------------------------

        static UnityTransport Transport => (UnityTransport)manager.NetworkConfig.NetworkTransport;

        /// <summary>Status::resetGame as free play (no story) in the finished game's world, docked at Dis (Station).</summary>
        static void PrepareSession()
        {
            Status = "";
            playersSpawned.Clear();   // statics outlive a session (and, with domain reload off, Play mode)
            worldEntered = transportConnected = lostHandled = false;
            closing = quitAfter = false;
            ChoosingStart = false;
            sessionGame = true;
            InLobby = false;
            Dedicated = false;
            PersistentHost = false;
            CoopSession = false;
            NetCoop.EndHost();
            NetCoop.LastSessionWasCoop = false;
            CoopCampaign.Reset();   // nothing of the last co-op session's story
            NetMods.BeginClient();   // no mods until the session's arrive (NetState) or the host picks its own (BeginHost)
            GoF2Remake.Events.EventRules.ResetSession();
            NetStock.Reset();
            NetArena.Reset();
            NetArenaClient.Reset();
            NetStats.Reset();
            NetNews.Reset();
            Session.ResetNewGame();
            Session.Difficulty = Session.DifficultyNormal;   // every session plays on Normal (the shared stock, NPCs, rewards)
            // ... and on one economy (the shared stock's prices): Android, but in a co-op campaign the host's (NetCoop.PrepareHost;
            // a guest's from NetState). Free roam stays Android (docs/notes/shop.md "Economy").
            Session.Economy = NetSession.Economy = Economy.Android;
            Session.UseCompletedWorld();   // free play in the finished game's world (every dealer ship, Ginoya after the supernova)
            ResetDb();   // the session's tables (Database.Load reads CompletedWorld: the Cronus' price)
            Session.StationIndex = Station;
            Session.LaunchedFromStation = false;   // the session starts docked (EnterWorld)
            // Remake: a modest start instead of resetGame's well-equipped Phantom, so the pilot works up to better ships (a
            // dedicated server or persistent host keeps their progress in the profile, which replaces this when it loads).
            Session.ShipIndex = StartShip;
            Session.Equipment = StartEquipment();
            Session.Credits = StartCredits;
        }

        /// <summary>A new multiplayer pilot's ship (Betty), credits and loadout.</summary>
        public const int StartShip = 0, StartCredits = 10000;

        /// <summary>Betty's slots (1 primary, 1 secondary, 3 equipment): Nirai Impulse EX 1 (0), Targe Shield (50), Telta
        /// Quickscan (81), IMT Extract 1.3 (86); all saleable, the secondary slot empty.</summary>
        internal static List<ItemStack> StartEquipment() => new List<ItemStack>
        {
            new ItemStack(0, 1), new ItemStack(50, 1), new ItemStack(81, 1), new ItemStack(86, 1),
        };

        static NetworkManager EnsureManager()
        {
            if (manager != null) return manager;
            var go = new GameObject("NetworkManager");
            UnityEngine.Object.DontDestroyOnLoad(go);
            var transport = go.AddComponent<NetTransport>();   // UnityTransport with a byte count (NetStats)
            transport.ConnectTimeoutMS = 1000;
            transport.MaxConnectAttempts = 10;   // a wrong address gives up after about 10 s
            transport.DisconnectTimeoutMS = 5000;   // a player whose game closed without leaving is gone after 5 s (default 30)
            manager = go.AddComponent<NetworkManager>();
            NetAdmission.Attach(manager);
            // A retiring manager lives another 0.25 scaled seconds (also while the menu is paused). A new host must
            // own its spawns now, rather than inheriting that non-listening singleton during a quick rehost.
            if (NetworkManager.Singleton != manager) manager.SetSingleton();
            go.AddComponent<NetVoice>();   // voice chat, gone with the session (a dedicated server's turns itself off)
            // No scene management: every player loads their own scenes (the shared world, see the header).
            // Connection approval: every connecting game sends its version (ConnectionData) and only the exact same one gets
            // in (Approve). Builds from before the check don't use approval, which is part of Netcode's config hash: they
            // fail its handshake ("NetworkConfig mismatch") before anything else.
            manager.NetworkConfig = new NetworkConfig
            {
                NetworkTransport = transport, EnableSceneManagement = false, ConnectionApproval = true,
                ConnectionData = Payload(),
                // 20 Hz (Netcode's 30 by default): the NetworkVariables left are state that changes now and then; the poses
                // travel in the pose stream at their own rates (NetPoses), so fewer packets for the same game.
                TickRate = 20,
            };
            manager.ConnectionApprovalCallback = Approve;
            foreach (var name in PrefabNames)
            {
                var prefab = Resources.Load<GameObject>($"{PrefabFolder}/{name}");
                if (prefab != null) manager.AddNetworkPrefab(prefab);
                else Debug.LogError($"NetGame: missing network prefab Resources/{PrefabFolder}/{name} (GoF2 > Build > Network Prefabs)");
            }
            manager.OnClientConnectedCallback += OnClientConnected;
            manager.OnClientDisconnectCallback += OnClientDisconnect;
            manager.OnClientStopped += OnStopped;   // Netcode ending the session by itself (a transport failure)
            manager.OnServerStopped += OnServerStopped;   // the same for a dedicated server (no client part)
            Application.quitting -= Shutdown;
            Application.quitting += Shutdown;   // closing the game leaves the session (the others see it at once)
            Application.wantsToQuit -= WantsToQuit;
            Application.wantsToQuit += WantsToQuit;   // hosting: the others hear why first
            return manager;
        }

        // ---- Passwords and connection approval -------------------------------------------------------------------

        public const int MaxPasswordLength = 32;

        /// <summary>The session's password, empty = none: set before hosting (the Host card, -password); the connection
        /// approval checks every joining game against it (the server's own check: the lobby's join code is public).</summary>
        public static string HostPassword { get; set; } = "";

        /// <summary>The password this game joins with (the Join card), empty = none.</summary>
        public static string JoinPassword { get; set; } = CommandLineValue("-mppassword") ?? "";   // -mppassword: testing with -mpjoin

        const int ProofIterations = 20000;

        static string provenPassword, provenProof = "";

        // ---- Session rules (Debug menu, PvP, EMP, banned items) --------------------------------------------------

        /// <summary>The Debug menu (cheats, items, spawns, other hulls) is allowed in the session this game hosts: set before
        /// hosting (the Host card's Debug menu switch, PlayerPrefs "mp_allow_debug"; a dedicated server's -allowdebug). Off by
        /// default. NetState carries it to every player.</summary>
        public static bool HostAllowsDebug { get; set; }

        /// <summary>The running session allows the Debug menu (NetState's flag, false until it has arrived); outside a
        /// session nothing restricts it (Cheats.Allowed).</summary>
        public static bool DebugAllowed => NetState.Instance != null && NetState.Instance.DebugAllowed;

        /// <summary>Players may shoot each other anywhere, not only in arena matches and faction sieges: PvP instead of PvE
        /// (the Host card's Combat switch, PlayerPrefs "mp_pvp"; a dedicated server's -freepvp; the server settings' "freepvp").
        /// Off (PvE) by default. NetState carries it to every player; the server browser shows it (NetLobby).</summary>
        public static bool FreePvp { get; set; }

        /// <summary>Remake (players' request, 2026-10-17): the share of an EMP hit a player's shield loses, in percent (the
        /// server settings' "empshield", 0..100, 50 by default; before it, all of it). The server scales it (NetPlayer.EmpUpRpc).</summary>
        public static int EmpShieldPercent { get; set; } = DefaultEmpShieldPercent;
        public const int DefaultEmpShieldPercent = 50;

        /// <summary>Remake (players' request 2026-11-13: "restrict or remove items", lasers in PvP): the server setting
        /// "banitems", item references ("9", "mod:id") separated by commas, "" = none; NetState carries it to everyone.
        /// A banned item is in no shop, loot or reward (ModUnlocks.ItemAvailable) and a mounted banned weapon doesn't fire
        /// (WeaponSystem). Equipment already fitted keeps working.</summary>
        public static string BannedItems { get => bannedItems; set => bannedItems = CleanItemList(value); }
        static string bannedItems = "";
        static string bannedParsed;
        static readonly HashSet<string> banned = new HashSet<string>(StringComparer.Ordinal);
        static readonly Dictionary<int, bool> bannedByIndex = new Dictionary<int, bool>();   // (asked per gun per frame)

        /// <summary>The list tidied: trimmed entries, no empties or repeats, at most 480 characters (the synced string's room).</summary>
        public static string CleanItemList(string text)
        {
            var seen = new List<string>();
            foreach (var p in (text ?? "").Split(',')) { var t = p.Trim(); if (t.Length > 0 && !seen.Contains(t)) seen.Add(t); }
            var s = string.Join(",", seen);
            return s.Length > 480 ? s.Substring(0, s.LastIndexOf(',', 480) is int cut && cut > 0 ? cut : 480) : s;
        }

        /// <summary>The session bans 'item' (GameHooks.SessionItemBanned): the server's list, a client's from NetState.</summary>
        public static bool ItemBanned(int item)
        {
            if (!Active || item < 0) return false;
            string list = IsServer ? bannedItems : NetState.Instance != null ? NetState.Instance.BannedItems : "";
            if (string.IsNullOrEmpty(list)) return false;
            if (list != bannedParsed)
            {
                banned.Clear();
                bannedByIndex.Clear();
                foreach (var p in list.Split(',')) banned.Add(p);
                bannedParsed = list;
            }
            if (!bannedByIndex.TryGetValue(item, out bool is_))
                bannedByIndex[item] = is_ = banned.Contains(Session.ItemRef(item)) || banned.Contains(item.ToString(System.Globalization.CultureInfo.InvariantCulture));
            return is_;
        }

        /// <summary>The session has a password (the server browser's tag).</summary>
        internal static bool HasPassword => CleanPassword(HostPassword).Length > 0;

        // ---- Connection callbacks --------------------------------------------------------------------------------

        static void OnClientConnected(ulong clientId)
        {
            if (manager == null) return;
            if (!manager.IsServer) { if (clientId == manager.LocalClientId) { transportConnected = true; NetAdmission.ClientConnected(); } return; }
            // The host is closing (its goodbye is out): a player connecting now is turned away with the reason.
            if (closing) { if (clientId != NetworkManager.ServerClientId) manager.DisconnectClient(clientId, Localization.Extra("mpHostLeft", "The host ended the session.")); return; }
            if (clientId == NetworkManager.ServerClientId) SpawnPlayer(clientId);
            else NetAdmission.Begin(clientId);
        }

        internal static void AdmissionComplete(ulong clientId)
        {
            if (manager != null && manager.IsServer && !closing && NetAdmission.Allowed(clientId)) SpawnPlayer(clientId);
        }

        /// <summary>Netcode stopped this session by itself (not ShutdownNow, which unsubscribes first): like a lost host.</summary>
        static void OnStopped(bool wasHost)
        {
            if (manager == null) return;
            if (wasHost) { SessionEnded(Localization.Extra("mpStopped", "The session stopped (network error).")); return; }
            OnClientDisconnect(manager.LocalClientId);
        }

        /// <summary>A dedicated server stopped by itself (a transport failure: the network or the Relay connection went; a
        /// host's own stop comes through OnStopped): it starts again (DedicatedServer.ConnectionLost), else quits.</summary>
        static void OnServerStopped(bool wasHost)
        {
            if (manager == null || wasHost || !Dedicated) return;
            Debug.LogError("NetGame: the server stopped (network error).");
            ShutdownNow();
            if (!DedicatedServer.ConnectionLost()) DedicatedServer.Quit(1);
        }

        /// <summary>The session is over while playing: out of it, back to the Multiplayer panel with the reason.</summary>
        static void SessionEnded(string reason)
        {
            if (lostHandled) return;
            lostHandled = true;
            Status = reason;
            Session.EndingPending = false;   // a co-op crew member's credits cut off: the menu, not the ending again
            Shutdown();
            PopupPending = true;
            MenuRequest.OpenPanelOnStart = "multiplayerPanel";
            SceneManager.LoadScene(MenuScene);
        }

        static void SpawnPlayer(ulong clientId)
        {
            if (!playersSpawned.Add(clientId)) return;
            var player = UnityEngine.Object.Instantiate(Resources.Load<GameObject>($"{PrefabFolder}/NetPlayer"));
            player.GetComponent<NetworkObject>().CheckObjectVisibility = NetAdmission.Visible;
            player.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, false);
        }

        static void OnClientDisconnect(ulong clientId)
        {
            if (manager == null) return;
            if (manager.IsServer)
            {
                // That player's ship goes at once (NGO removes a player object with its owner; this also covers a late one),
                // and so does what they showed of their orbit (NGO destroys the objects a leaving client owns).
                NetAdmission.Forget(clientId);
                playersSpawned.Remove(clientId);
                NetProfiles.OnDisconnect(clientId);   // its profile's control goes to its next device online
                NetArena.OnDisconnect(clientId);      // out of their queue or match
                NetTrade.OnDisconnect(clientId);      // their trade ends (whoever paid gets it back)
                NetRateLimit.Forget(clientId);
                // (Netcode has usually despawned the player object already: its mission cargo is handed over in
                // NetPlayer.OnNetworkDespawn.)
                foreach (var p in UnityEngine.Object.FindObjectsByType<NetPlayer>())
                    if (p.OwnerClientId == clientId && p.IsSpawned) p.NetworkObject.Despawn();
                return;
            }
            // This client lost the host (or never reached it): the host's own reason, else a plain one (not Netcode's
            // "[Disconnect Event] ... ProtocolTimeout" text).
            if (lostHandled) return;
            string reason = hostEndReason ?? manager.DisconnectReason;
            hostEndReason = null;
            bool wasConnected = worldEntered;
            if (string.IsNullOrEmpty(reason) || reason.StartsWith("[")) reason = null;
            // A host that answered but ended the session before this player was in: not "no host".
            Status = reason ?? (wasConnected ? Localization.Extra("mpLost", "The connection to the host was lost.")
                                : transportConnected ? Localization.Extra("mpHostLeft", "The host ended the session.")
                                : Localization.Extra("mpNoHost", "No host found at that address."));
            if (!wasConnected && SceneManager.GetActiveScene().name == MenuScene)
            {
                // A failed join: the panel shows it.
                lostHandled = true;
                Shutdown();
                sessionGame = false;
                return;
            }
            SessionEnded(Status);
        }
    }
}
