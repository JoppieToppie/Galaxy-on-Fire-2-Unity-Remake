// NetState.cs
// The multiplayer world (NetGame: the host spawns one; it lives in DontDestroyOnLoad for the whole session):
//   the world seed: reaching a client it starts that player's game (NetGame.EnterWorld); every orbit's asteroid field is
//     built from it (NetGame.OrbitSeed), so the players in one orbit share it;
//   destroyed asteroids per station, kept while someone is there: a player arriving in an orbit gets its list (the asteroids stay
//     gone), and a destruction reaches everyone (each applies it to its own orbit); an orbit left empty for
//     AsteroidRespawnSeconds gets its whole field back (RespawnEmptyAsteroidFields);
//   the spawn / despawn requests of an orbit's authority (NetOrbit): the NetProxy and NetCrate objects it shows the others
//     there are spawned by the host and owned by that player; the host also removes them once their owner is no longer in
//     that orbit (docked, jumped, gone);
//   the chat relay (NetChat): a player's line reaches everyone with the sender's name and location;
//   squads (NetSquad): invitations, joining and leaving, a squad of one dissolved; the players' kill notices;
//   squad missions (NetMissions): the shared missions, their progress and results, a disconnecting carrier's cargo;
//   the shared shop stock (NetStock): the host's list per station, the players' trades, the reset;
//   whether the session allows the Debug menu (NetGame.HostAllowsDebug, Cheats.Allowed);
//   a dedicated server's player profiles (NetProfiles / NetProfileClient): signing in, the profile to the player, their
//     uploads, handing control between a profile's devices (the chat's /link /control /profile: NetCommands);
//   moderation (NetModeration, through NetCommands): /kick /tempban /ban /unban /bans /op /deop /staff;
//   factions (NetFactions): the chat's /faction and /f commands, the claims (Claims), bank deposits and payouts;
//   arena matches (NetArena / NetArenaClient): the chat's /duel /accept /decline /ffa /leave /arena /top, a match's
//     start, state, end and kills; whether players may fight outside them (FreePvp, -freepvp).
// The server trusts no client further than its own game: every request is limited per client (NetRateLimit) and checked
// (NetGuard): the sender exists and acts where it is (spawns, asteroids and claims in its own orbit, trades and hangar
// ships at the station it is docked at), only on its own objects (despawns) or those it is entitled to (a takeover in its
// orbit, its squad's mission objects), only with an invitation it got (joining a squad), only on missions the server saw
// it get (MissionRecord: results, progress and handed-over cargo reach that mission's team alone, shares bounded by the
// mission's reward), with numbers, indices and texts in range. The messages for the players (notices, results, stock,
// teleports...) may only come from the server (InvokePermission.Server): a client can't send them to the others.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using GoF2Remake.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed partial class NetState : NetworkBehaviour
    {
        const float SweepSeconds = 0.5f, PruneSeconds = 10f;
        /// <summary>An orbit nobody has flown in for this long gets its asteroid field back (the destroyed list is cleared). Not
        /// at once: docking to sell ore and launching again would refill the field on every trip.</summary>
        const float AsteroidRespawnSeconds = 120f;      // Maybe add as a future server setting
        /// <summary>The asteroid indices an orbit may have: its own field from 0 (OrbitBuilder.SpawnAsteroids makes at most 79),
        /// an Ore Mining site's from MiningSite.IndexBase (1000 + 100 per slot, below 9000).</summary>
        const int MaxAsteroids = 10000;
        /// <summary>The NetProxy / NetCrate objects one player may own at once (a busy orbit's traffic, a mission's ships and
        /// junk, a battle's containers: well below), and how long a spawn request waits for its sender's place to arrive.</summary>
        const int MaxProxies = 300, MaxCrates = 150, MaxPendingSpawns = 2000;
        const float SpawnWaitSeconds = 5f;
        /// <summary>The most a squad mission pays one member (a 10x mission is far below; the docked guard is 1 000 001).</summary>
        const int MaxMissionPay = 10000000;

        readonly NetworkVariable<int> seed = new NetworkVariable<int>();
        readonly NetworkVariable<bool> dedicated = new NetworkVariable<bool>();
        readonly NetworkVariable<bool> debugAllowed = new NetworkVariable<bool>();   // the host's / server's choice (a server's admins may change it)
        readonly NetworkVariable<bool> profilesOn = new NetworkVariable<bool>();     // the server keeps player profiles (NetProfiles)
        readonly NetworkVariable<bool> freePvp = new NetworkVariable<bool>();        // players may fight anywhere (else only in arenas)
        readonly NetworkVariable<FixedString4096Bytes> claims = new NetworkVariable<FixedString4096Bytes>();   // NetFactions' territory
        // Player stations can outgrow one NetworkVariable. Each entry carries its snapshot revision and position;
        // clients apply only a complete, internally consistent set of chunks.
        const int PlayerStationChunkBytes = 2800, MaxPlayerStationChunks = 1024;
        readonly NetworkList<FixedString4096Bytes> playerStationChunks = new NetworkList<FixedString4096Bytes>(null, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);
        int playerStationRevision;
        int appliedPlayerStationRevision;
        bool playerStationSnapshotDirty;
        string playerStationJson = "";
        readonly NetworkVariable<FixedString4096Bytes> sieges = new NetworkVariable<FixedString4096Bytes>();   // NetFactions' sieges
        readonly NetworkVariable<FixedString4096Bytes> pirateBoard = new NetworkVariable<FixedString4096Bytes>();   // PirateReports' board (JSON)
        readonly NetworkVariable<int> toll = new NetworkVariable<int>();   // NetFactions.Toll
        readonly NetworkVariable<FixedString512Bytes> bannedItems = new NetworkVariable<FixedString512Bytes>();   // NetGame.BannedItems
        // NetRules: the session's gameplay options by name (RuleSet.ToString; a bit mask until 2026-12-01)
        readonly NetworkVariable<FixedString4096Bytes> rules = new NetworkVariable<FixedString4096Bytes>();
        FixedString4096Bytes rulesParsedFrom;
        RuleSet rulesParsed = RuleSet.Empty;
        readonly NetworkVariable<byte> kaamoLevel = new NetworkVariable<byte>();   // NetRules.HostKaamoLevel
        readonly NetworkVariable<byte> flightModel = new NetworkVariable<byte>();  // NetRules.HostFlight + 2 (0 = not arrived)
        readonly NetworkVariable<FixedString64Bytes> serverId = new NetworkVariable<FixedString64Bytes>();   // their key on the client
        readonly NetworkVariable<bool> freeForAll = new NetworkVariable<bool>();     // /pvp, an event's Free For All: every player an enemy
        readonly NetworkVariable<Unity.Collections.FixedString4096Bytes> sessionMods = new NetworkVariable<Unity.Collections.FixedString4096Bytes>();   // NetMods.SessionList
        readonly NetworkVariable<bool> coop = new NetworkVariable<bool>();   // a co-op campaign (NetGame.CoopSession, NetCoop)
        readonly NetworkVariable<FixedString4096Bytes> coopStory = new NetworkVariable<FixedString4096Bytes>();   // the leader's story (CoopCampaign.State)
        readonly NetworkVariable<bool> coopStarted = new NetworkVariable<bool>(true);   // a new co-op campaign: false while the crew gathers (NetCoop's lobby)
        readonly NetworkVariable<byte> economy = new NetworkVariable<byte>();   // NetSession.Economy (EconomyCode): Android but in a co-op campaign
        readonly NetworkVariable<double> utcBase = new NetworkVariable<double>();   // the server's UTC seconds minus its ServerTime (NetSession.UtcSeconds)
        readonly NetworkList<FixedString4096Bytes> world = new NetworkList<FixedString4096Bytes>();   // NetWorld's published state (JSON)
        readonly NetworkVariable<FixedString32Bytes> voiceKey = new NetworkVariable<FixedString32Bytes>();   // NetVoice's channel names: this session's own
        /// <summary>Server, co-op: the players whose story conversation is open (the leader's level holds in their orbit).</summary>
        readonly Dictionary<ulong, float> coopDialogs = new Dictionary<ulong, float>();
        readonly Dictionary<int, HashSet<int>> destroyed = new Dictionary<int, HashSet<int>>();
        readonly Dictionary<int, float> emptySince = new Dictionary<int, float>();   // orbit -> when its last player left (asteroid respawn)
        GameObject proxyPrefab, cratePrefab;
        int pendingSeed;
        bool pendingDedicated;
        float sweepTimer, pruneTimer;
        readonly Dictionary<ulong, float> staleSince = new Dictionary<ulong, float>();

        /// <summary>The session's world, null outside one.</summary>
        public static NetState Instance { get; private set; }

        /// <summary>Host, before spawning (written in OnNetworkSpawn, so it is in the clients' spawn data); 'server' = a
        /// dedicated server, no player of its own.</summary>
        public void SetSeed(int value, bool server = false) { pendingSeed = value; pendingDedicated = server; }

        /// <summary>The session runs on a dedicated server: the players' client ids start at 1.</summary>
        public bool Dedicated => dedicated.Value;

        /// <summary>The session allows the Debug menu (NetGame.HostAllowsDebug when it started; off by default).</summary>
        public bool DebugAllowed => debugAllowed.Value;

        /// <summary>The server keeps player profiles: a joining game signs in and waits for its profile (NetProfileClient).</summary>
        public bool ProfilesOn => profilesOn.Value;

        /// <summary>Players may shoot each other anywhere (NetGame.FreePvp, -freepvp); else only in an arena match.</summary>
        public bool FreePvp => freePvp.Value;

        /// <summary>The session is a co-op campaign (NetCoop): the host's story is the crew's.</summary>
        public bool Coop => coop.Value;

        /// <summary>A co-op campaign has begun (false: a new one's lobby, the world waits for the host's Start).</summary>
        public bool CoopStarted => coopStarted.Value;

        /// <summary>Server: the host started the campaign from its lobby.</summary>
        internal void SetCoopStarted() { if (IsServer && !coopStarted.Value) coopStarted.Value = true; }

        /// <summary>The leader's shared story as JSON (CoopCampaign.State), empty before the first.</summary>
        public string CoopStory => coopStory.Value.ToString();

        /// <summary>Server, co-op: the leader's story changed.</summary>
        internal void SetCoopStory(string json)
        {
            if (!IsServer) return;
            json ??= "";
            if (System.Text.Encoding.UTF8.GetByteCount(json) > 4000) { Debug.LogWarning("NetState: the co-op story is too long to share"); return; }
            if (coopStory.Value.ToString() != json) coopStory.Value = json;
        }

        /// <summary>The session's gameplay rules (NetRules; parsed again only when they changed).</summary>
        public RuleSet Rules
        {
            get
            {
                var raw = rules.Value;
                if (!raw.Equals(rulesParsedFrom)) { rulesParsedFrom = raw; rulesParsed = RuleSet.Parse(raw.ToString()); }
                return rulesParsed;
            }
        }

        /// <summary>Server (NetServerSettings): the Debug menu / free PvP changed while running.</summary>
        internal void SetDebugAllowed(bool on) { if (IsServer && debugAllowed.Value != on) debugAllowed.Value = on; }
        internal void SetFreePvp(bool on) { if (IsServer && freePvp.Value != on) freePvp.Value = on; }
        internal void SetRules(RuleSet set)
        {
            var text = new FixedString4096Bytes(set.ToString());
            if (IsServer && !rules.Value.Equals(text)) rules.Value = text;
        }

        /// <summary>The session's Kaamo upgrade limit (NetRules.HostKaamoLevel; 0 before it has arrived).</summary>
        public int KaamoLevel => kaamoLevel.Value;
        internal void SetKaamoLevel(int level) { if (IsServer && kaamoLevel.Value != level) kaamoLevel.Value = (byte)level; }

        /// <summary>The session's flight model (NetRules.HostFlight; FlightKnown false before it has arrived).</summary>
        public int FlightModel => flightModel.Value - 2;
        public bool FlightKnown => flightModel.Value > 0;
        internal void SetFlightModel(int style) { if (IsServer && flightModel.Value != style + 2) flightModel.Value = (byte)(style + 2); }

        /// <summary>The factions' claimed stations, "station|TAG|Name|VAT %" per line (NetFactions, NetFactionsClient).</summary>
        public string Claims => claims.Value.ToString();

        /// <summary>The latest complete player-station registry snapshot.</summary>
        public string PlayerStations => playerStationJson;

        /// <summary>Publish a versioned, chunked player-station snapshot. The registry is UTF-8 encoded before splitting so
        /// a multi-byte character may safely cross a chunk boundary; base64 keeps each network entry independently valid.</summary>
        internal static bool FitsPlayerStationSnapshot(string json) =>
            Encoding.UTF8.GetByteCount(json ?? "") <= PlayerStationChunkBytes * MaxPlayerStationChunks;

        internal bool PublishPlayerStations(string json)
        {
            if (!IsServer || !IsSpawned) return false;
            json ??= "";
            if (playerStationChunks.Count > 0 && string.Equals(playerStationJson, json, StringComparison.Ordinal)) return true;
            byte[] bytes = Encoding.UTF8.GetBytes(json);
            int count = Math.Max(1, (bytes.Length + PlayerStationChunkBytes - 1) / PlayerStationChunkBytes);
            if (count > MaxPlayerStationChunks)
            {
                Debug.LogWarning($"NetState: player station snapshot needs {count} chunks (limit {MaxPlayerStationChunks}); it was saved but cannot be replicated.");
                return false;
            }

            unchecked { playerStationRevision++; }
            if (playerStationRevision <= 0) playerStationRevision = 1;
            playerStationChunks.Clear();
            for (int index = 0; index < count; index++)
            {
                int offset = index * PlayerStationChunkBytes;
                int length = Math.Min(PlayerStationChunkBytes, bytes.Length - offset);
                string payload = length > 0 ? Convert.ToBase64String(bytes, offset, length) : "";
                string entry = $"{playerStationRevision}:{index}:{count}:{payload}";
                playerStationChunks.Add(new FixedString4096Bytes(entry));
            }
            playerStationJson = json;
            return true;
        }

        // Each chunk was encoded independently and may end with Base64 padding.
        internal static string DecodePlayerStationChunks(string[] payloads)
        {
            if (payloads == null || payloads.Length < 1 || payloads.Length > MaxPlayerStationChunks)
                throw new FormatException("Invalid station snapshot chunk count.");
            using var bytes = new System.IO.MemoryStream();
            for (int i = 0; i < payloads.Length; i++)
            {
                var part = Convert.FromBase64String(payloads[i]);
                if (part.Length > PlayerStationChunkBytes || (i < payloads.Length - 1 && part.Length != PlayerStationChunkBytes))
                    throw new FormatException("Invalid station snapshot chunk length.");
                bytes.Write(part, 0, part.Length);
            }
            return Encoding.UTF8.GetString(bytes.GetBuffer(), 0, checked((int)bytes.Length));
        }

        void TryApplyPlayerStationSnapshot()
        {
            if (IsServer || playerStationChunks.Count == 0) return;
            int revision = -1, count = -1;
            string[] payloads = null;
            foreach (var value in playerStationChunks)
            {
                string entry = value.ToString();
                int a = entry.IndexOf(':');
                int b = a < 0 ? -1 : entry.IndexOf(':', a + 1);
                int d = b < 0 ? -1 : entry.IndexOf(':', b + 1);
                if (a <= 0 || b <= a + 1 || d <= b + 1) return;
                if (!int.TryParse(entry.Substring(0, a), NumberStyles.None, CultureInfo.InvariantCulture, out int itemRevision) ||
                    !int.TryParse(entry.Substring(a + 1, b - a - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int index) ||
                    !int.TryParse(entry.Substring(b + 1, d - b - 1), NumberStyles.None, CultureInfo.InvariantCulture, out int itemCount)) return;
                if (itemRevision <= 0 || itemCount < 1 || itemCount > MaxPlayerStationChunks || index < 0 || index >= itemCount) return;
                if (revision < 0)
                {
                    if (itemRevision == appliedPlayerStationRevision || playerStationChunks.Count != itemCount) return;
                    revision = itemRevision; count = itemCount; payloads = new string[count];
                }
                if (revision != itemRevision || count != itemCount || payloads[index] != null) return;
                payloads[index] = entry.Substring(d + 1);
            }
            if (count != payloads.Length) return;
            for (int i = 0; i < count; i++) if (payloads[i] == null) return;
            try
            {
                string snapshot = DecodePlayerStationChunks(payloads);
                NetPlayerStations.ReceiveSnapshot(snapshot);
                playerStationJson = snapshot;
                appliedPlayerStationRevision = revision;
            }
            catch (Exception e)
            {
                Debug.LogWarning($"NetState: player station snapshot {revision} could not be decoded ({e.Message}).");
            }
        }

        /// <summary>Server: the claims (cut at a whole line to fit the network variable's 4 KB).</summary>
        internal void SetClaims(string text)
        {
            if (!IsServer) return;
            text = Fit(text);
            if (claims.Value.ToString() != text) claims.Value = text;
        }

        /// <summary>The sieges, "station|attacker|defender|phase|seconds left|stake|garrison alive|garrison level|station
        /// defenders|their level|attackers' kills|defenders' kills|days added" per line (NetFactions).</summary>
        public string Sieges => sieges.Value.ToString();

        internal void SetSieges(string text)
        {
            if (!IsServer) return;
            text = Fit(text);
            if (sieges.Value.ToString() != text) sieges.Value = text;
        }

        /// <summary>The toll a pilot of another faction pays at a held station (NetFactions.Toll: credits, or -N = N % of the
        /// pilot's credits; 0 = none). What one pilot pays: NetFactionsClient.TollAmount.</summary>
        public int Toll => toll.Value;

        internal void SetToll(int value) { if (IsServer && toll.Value != value) toll.Value = value; }

        /// <summary>The session's banned items (NetGame.BannedItems: item references, comma-separated).</summary>
        public string BannedItems => bannedItems.Value.ToString();
        internal void SetBannedItems(string value) { if (IsServer && bannedItems.Value.ToString() != value) bannedItems.Value = value; }

        static string Fit(string text)
        {
            text ??= "";
            while (System.Text.Encoding.UTF8.GetByteCount(text) > 4000)
            {
                int cut = text.LastIndexOf('\n', text.Length - 2);
                text = cut < 0 ? "" : text.Substring(0, cut + 1);
            }
            return text;
        }

        /// <summary>Free for all (/pvp, an event): every other player is an enemy (NetAggression.IsHostile), squadmates excepted.</summary>
        /// <summary>A random key for this session's voice channels (NetVoice); "" until the state arrives.</summary>
        public static string VoiceKey => Instance != null && Instance.IsSpawned ? Instance.voiceKey.Value.ToString() : "";
        public static bool FreeForAll => Instance != null && Instance.IsSpawned && Instance.freeForAll.Value;

        /// <summary>Server: free for all on / off.</summary>
        internal void SetFreeForAll(bool on) { if (IsServer) freeForAll.Value = on; }

        public override void OnNetworkSpawn()
        {
            name = "NetState";
            DontDestroyOnLoad(gameObject);
            Instance = this;
            Cheats.ClearGranted();   // an admin's /cheat lasts one session
            NetAggression.Clear();   // and who attacked whom
            if (IsServer)
            {
                NetAdmin.Reset();
                EventRunner.Reset();
                NetNews.ServerStart();   // the saved news (a dedicated server with profiles)
                NetMotd.Load();          // motd.txt
                seed.Value = pendingSeed;
                voiceKey.Value = System.Guid.NewGuid().ToString("N").Substring(0, 16);
                dedicated.Value = pendingDedicated;
                debugAllowed.Value = NetGame.HostAllowsDebug;
                profilesOn.Value = NetProfiles.Enabled;
                serverId.Value = NetProfiles.ServerId;
                freePvp.Value = NetGame.FreePvp;
                rules.Value = new FixedString4096Bytes(NetRules.Host.ToString());
                bannedItems.Value = NetGame.BannedItems;
                kaamoLevel.Value = (byte)NetRules.HostKaamoLevel;
                flightModel.Value = (byte)(NetRules.HostFlight + 2);
                NetFactions.OnStateSpawned();   // the claims, now that this object exists
                LoadPirateBoard();
                sessionMods.Value = NetMods.SessionList;
                coop.Value = NetGame.CoopSession;
                economy.Value = NetSession.EconomyCode(NetSession.Economy);
                coopStarted.Value = !NetCoop.LobbyWanted;   // a new campaign starts with the crew gathered
                coopDialogs.Clear();
                proxyPrefab = Resources.Load<GameObject>($"{NetGame.PrefabFolder}/NetProxy");
                cratePrefab = Resources.Load<GameObject>($"{NetGame.PrefabFolder}/NetCrate");
                NetRateLimit.Reset();
                NetTrade.Reset();
                utcBase.Value = System.DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() / 1000.0 - NetworkManager.ServerTime.Time;
                NetWorld.ServerStart();   // operations, world events, the weekly board
                PublishPlayerStations(NetPlayerStations.Snapshot);
                EnsureFactionWar();
            }
            if (!IsServer)
            {
                playerStationChunks.OnListChanged += _ => playerStationSnapshotDirty = true;
                TryApplyPlayerStationSnapshot();
            }
            // The session's Pirate activity board on every game (the host's too), now and whenever the server changes it.
            pirateBoard.OnValueChanged += (_, now) => PirateReports.ApplyShared(now.ToString());
            PirateReports.ApplyShared(pirateBoard.Value.ToString());
            coopStory.OnValueChanged += (_, now) => NetCoop.OnStory(now.ToString());   // the leader's story reaching a guest
            coopStarted.OnValueChanged += (_, now) => { if (now) NetCoop.OnStarted(); };   // the lobby's Start: into the world
            if (!IsServer)
            {
                // The session's economy first (a co-op campaign's may be Default): every table loaded from here on is its.
                Session.Economy = NetSession.Economy = NetSession.EconomyFromCode(economy.Value);
                if (NetSession.Economy != Economy.Android) Debug.Log($"NetState: the session plays the {NetSession.Economy} economy");
                // A session mod's scripts this player hasn't allowed: the join ends here, before anything of it runs.
                refuseJoin = NetMods.ScriptRefusal(sessionMods.Value.ToString());
                if (refuseJoin != null) return;
                NetMods.ApplyFromServer(sessionMods.Value.ToString());
                if (Modding.ModNpcFactionWar.Enabled) RequestFactionWarSnapshotRpc();   // the session's mods before the world is built
                if (coop.Value) NetCoop.OnJoined(coopStory.Value.ToString());   // a co-op guest: the crew's story before the profile
                // A server with profiles: the world waits for this player's profile (NetProfileClient.Begin -> EnterWorld).
                if (profilesOn.Value) NetProfileClient.Begin(serverId.Value.ToString(), seed.Value);
                else NetGame.EnterWorld(seed.Value, true);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Instance != this) return;
            Instance = null;
            NetProfileClient.ClearIdentitySetup();
            retryWarSaveAt = 0f;
            FlushFactionWar();
            FlushNpcActivity();
            if (IsServer) NetWorld.ServerStop();
            AdvancedEconomyLedger.Flush(force: true);
            NpcFactionWar.SetNetworkCampaign(null);
            playerStationJson = "";
            appliedPlayerStationRevision = 0;
            playerStationSnapshotDirty = false;
            NetPlayerStations.EndSession();
        }

        /// <summary>No other player is in this orbit: the arriving player builds its traffic (only then: the players already
        /// there never see ships appear out of nowhere).</summary>
        public static bool OrbitEmpty(int station)
        {
            foreach (var p in NetPlayer.All)
                if (p != null && !p.IsOwner && p.IsSpawned && p.InSpace && p.Station == station) return false;
            return true;
        }

        /// <summary>The player the server made run this orbit's NPC traffic (UpdateOrbitRunners), null = nobody yet.</summary>
        public static NetPlayer RunnerOf(int station)
        {
            if (station < 0) return null;
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.InSpace && p.Station == station && p.RunsOrbitActive && p.RunsOrbit == station) return p;
            return null;
        }

        // ---- who runs each orbit (the server's word) ----------------------------------------------------------

        const float RunnerSeconds = 0.25f;
        /// <summary>Server: the player running each orbit's NPC traffic (client id), by orbit.</summary>
        readonly Dictionary<int, ulong> orbitRunners = new Dictionary<int, ulong>();
        float runnerTimer;

        // ---- hits (NetPlayer / NetProxy relays) ----------------------------------------------------------------

        /// <summary>Server: who hit what when (the checked hits): a kill notice or a kill credit needs a hit a moment before.</summary>
        readonly Dictionary<(ulong target, ulong shooter), float> hits = new Dictionary<(ulong, ulong), float>();

        // ---- squads (NetSquad) ------------------------------------------------------------------------------

        int nextSquad = 1;
        /// <summary>Server: the invitations sent (inviter, invited) and when: joining a squad needs one (before, any player
        /// docked beside a squad could join it, and with it get its mission and its shares).</summary>
        readonly Dictionary<(ulong from, ulong to), float> invites = new Dictionary<(ulong, ulong), float>();
        const float InviteGraceSeconds = 15f;   // past NetSquad.InviteSeconds: the popup's answer on the way

        // ---- player profiles (NetProfiles / NetProfileClient) ----------------------------------------------

        int profileSeq;

        // ---- the Pirate activity board (PirateReports) ------------------------------------------------------------

        const float PirateSeconds = 5f;
        float pirateTimer;

        // ---- squad missions (NetMissions) -------------------------------------------------------------------

        /// <summary>Host: a squad mission as the server saw it handed out: its team (the players it was shared with: only they
        /// may report on it, and its results, progress and a carrier's cargo reach only them), its reward and wager (a
        /// success's share is at most what the mission pays, a failure's at most its wager) and amount (the cargo a carrier
        /// can hand over). A mission held alone isn't recorded: nobody else has it. Mission ids are the clients' (random), so
        /// one id may have several records, one per team: a modified client claiming another squad's id gets a record of its
        /// own and reaches nobody of that squad.</summary>
        sealed class MissionRecord
        {
            public int activityResponse;
            public int supplyStation = -1, supplyItem = -1, activityPirate, pirateOrbit = -1;
            public readonly HashSet<ulong> members = new HashSet<ulong>();
            public int reward, wager, amount, clientRace;
            public bool ended;   // its result went out (two members delivering at once: the second is dropped)
            public float endedAt;
            public int MaxShare => (int)System.Math.Min(2L * reward + 50L, MaxMissionPay);   // the reward + a standing bonus of up to 100 %
        }

        readonly Dictionary<long, List<MissionRecord>> missions = new Dictionary<long, List<MissionRecord>>();
        /// <summary>Host: each squad's last new mission (ShareMissionRpc's check).</summary>
        readonly Dictionary<int, (long netId, float time, string who)> squadAccepts = new Dictionary<int, (long, float, string)>();

        // ---- the shared shop stock (NetStock) ------------------------------------------------------------------

        /// <summary>Host: the stations whose stock changed this frame: sent once to the players docked there (Update), not once
        /// per traded unit (a held arrow trades 5 units a frame).</summary>
        readonly HashSet<int> dirtyStock = new HashSet<int>();
        /// <summary>Host: the dealer ships each player reserved at each station and hasn't traded or given back yet: a trade
        /// may only take a reserved row off the list, and only put back that row or the player's own old hull.</summary>
        readonly Dictionary<(ulong client, int station), List<(int ship, object shipment)>> reservations = new();

        /// <summary>The most units one trade message may move (a whole hold or stock row at once).</summary>
        const int MaxTradeUnits = 10000;

        // ---- the orbit authority's objects ------------------------------------------------------------------

        struct SpawnRequest
        {
            public ulong client;
            public int station, localId;
            public bool crate;
            public float time;
        }

        /// <summary>Host: spawn requests whose sender wasn't seen in that orbit yet (its place arrives at the tick, maybe after
        /// the request): spawned once it is, dropped after SpawnWaitSeconds.</summary>
        readonly List<SpawnRequest> pendingSpawns = new List<SpawnRequest>();
        /// <summary>Host: the NetProxy / NetCrate objects each player owns (counted at the sweep, plus the spawns since).</summary>
        readonly Dictionary<ulong, (int proxies, int crates)> owned = new Dictionary<ulong, (int, int)>();

        // ---- the sector's news (NetNews) ----------------------------------------------------------------------

        /// <summary>Why this joining game leaves again (NetMods.ScriptRefusal), acted on in the next Update.</summary>
        string refuseJoin;

        void Update()
        {
            if (refuseJoin != null) { string why = refuseJoin; refuseJoin = null; NetGame.RefuseJoin(why); return; }
            // NetworkList emits one callback for every chunk. Decode at most once per frame,
            // and only when all chunks of a revision have arrived.
            if (!IsServer && IsSpawned && playerStationSnapshotDirty)
            {
                playerStationSnapshotDirty = false;
                TryApplyPlayerStationSnapshot();
            }
            NetStock.Flush();   // the shared stock that arrived, applied between frames (every player)
            NetTradeClient.Tick();   // this player's trade offer goes out, kept within the hold
            NetCoop.Tick(this);   // a co-op campaign: the leader's story out, a guest's catch-up and progress
            NetCareer.Tick(this);   // the career: the card, a minute beside squadmates, deeds for the server
            if (!IsServer || !IsSpawned) return;
            NetTrade.Tick();      // trade requests and trades that ran out, sides that left the hangar
            NetAudit.Tick();      // the shop runs that stopped, into the money log
            NetPlayerStations.Tick(); // persistent jumpgate and dry-dock construction timers
            NetProfiles.Tick();   // link codes and handovers that ran out
            TickReportedKills();
            NetArena.Tick();      // queues, countdowns, time limits
            if (NetProfiles.Enabled) NetFactions.Tick();   // claims kept by docking members, lapses, stale deposits
            // The stations traded at this frame: their stock once for everyone docked there.
            if (dirtyStock.Count > 0)
            {
                foreach (int station in dirtyStock) BroadcastStock(station);
                dirtyStock.Clear();
            }
            UpdatePendingSpawns();   // their senders' places arrived
            UpdateOrbitRunners();    // who runs each orbit, the ships of one who left handed on
            EventRunner.Tick();   // a running event
            NetWorld.Tick();      // operations, world events, the weekly board
            if ((sweepTimer -= Time.unscaledDeltaTime) > 0f) return;
            sweepTimer = SweepSeconds;
            TickFactionWar();
            TickNpcActivity();
            TickNpcResponses();
            FlushFactionWar();
            NetFactions.RefreshPiracyFlags();
            TickPiracyDeaths();
            NetRateLimit.Tick();   // the clients that kept flooding go
            NetStock.HostTick(this);   // the stock resets
            if ((pirateTimer -= SweepSeconds) <= 0f)
            {
                pirateTimer = PirateSeconds;
                PirateReports.ServerTick(Database.Shared, SetPirateBoard, WarOrbitOccupied);
                FlushPirateBoard();   // the Pirate activity board kept full
            }
            DissolveSingles();   // a squadmate who disconnected
            if ((pruneTimer -= SweepSeconds) <= 0f) { pruneTimer = PruneSeconds; Prune(); }
            // An orbit's objects go once their owner isn't in that orbit any more.
            var owners = new Dictionary<ulong, NetPlayer>();
            foreach (var p in NetPlayer.All) if (p != null && p.IsSpawned) owners[p.OwnerClientId] = p;
            RespawnEmptyAsteroidFields(owners);
            var stale = new List<NetworkObject>();
            owned.Clear();
            var sightingNpcs = new List<NetProxy>();
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                int station;
                var proxy = obj.GetComponent<NetProxy>();
                var crate = proxy == null ? obj.GetComponent<NetCrate>() : null;
                if (proxy != null) { station = proxy.Station; sightingNpcs.Add(proxy); }
                else if (crate != null && !crate.IsBountyDrop) station = crate.Station;
                else continue;
                owned.TryGetValue(obj.OwnerClientId, out var n);
                if (proxy != null) n.proxies++; else n.crates++;
                owned[obj.OwnerClientId] = n;
                // A new one waits for its owner's position (sent at the tick, maybe after the spawn request).
                if (Time.unscaledTime - (proxy != null ? proxy.SpawnedAt : crate.SpawnedAt) < 3f) continue;
                // Its game flies there and runs it (an object the host inherited from a disconnected player waits for HandOver).
                bool inherited = proxy != null && proxy.InheritedOwnership;
                if (!inherited && owners.TryGetValue(obj.OwnerClientId, out var owner) && owner.InSpace && owner.Station == station) { staleSince.Remove(obj.NetworkObjectId); continue; }
                // Players still in that orbit get it (HandOver: every kind but a player's wingmen, which go with their
                // player); nobody there any more: it goes (the next player builds the orbit anew).
                bool watched = false;
                foreach (var p in owners.Values) if (p.InSpace && p.Station == station) { watched = true; break; }
                if (!staleSince.TryGetValue(obj.NetworkObjectId, out float since)) staleSince[obj.NetworkObjectId] = since = Time.unscaledTime;
                float grace = proxy != null && proxy.IsWingman ? 5f : 20f;   // (a handover that didn't happen: never kept for ever)
                if (!watched || Time.unscaledTime - since > grace) stale.Add(obj);
            }
            foreach (ulong id in new List<ulong>(staleSince.Keys))
                if (!NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(id)) staleSince.Remove(id);
            NetFactions.TrackWantedSightings(sightingNpcs);
            foreach (var obj in stale) { staleSince.Remove(obj.NetworkObjectId); if (obj.IsSpawned) obj.Despawn(); }
        }

    }
}
