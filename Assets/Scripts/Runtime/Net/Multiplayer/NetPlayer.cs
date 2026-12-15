// NetPlayer.cs
// One per player in a multiplayer session (NetGame spawns it as that player's player object when they connect; it lives
// in DontDestroyOnLoad, through all their scene changes). The owner writes where they are (the station, and in space /
// in the hangar / taking off from it, from the scene they are in) and, in space, their ship's pose and hull fraction
// (owner-written, sent at the tick rate), their ship, name and whether they run their orbit's NPCs (NetOrbit).
// Every other player in the same orbit sees the ship model there (player variant), smoothed (NetSmoothing), as:
//   a Target in Target.NetShips: lockable, the player's name (NetGame.PlayerName, else "Player N") on the lock plate; a
//     yellow (neutral) marker whose hits (guns, missiles, blasts) go to the owner's game, which applies them to its own ship
//     (players can destroy each other: a notice for everyone, the destroyed player respawns docked); a squadmate is a
//     green marker that the local player's weapons don't affect (Target.playerProof; NetSquad);
//   an Obstacle: a sphere around the model that the local ship slides along (PlayerCollision, camera shake, no damage),
//     sized to cover both ships (the local ship is tested as a point). Each player's own device pushes their own ship,
//     so two players bump off each other;
//   a shot mirror: the owner's shots (every gun and the turret, missiles homing on its lock, blasts) drawn here
//     (NetShotSender -> NetShotMirror); the hits stay the owner's (on NPC proxies through NetProxy).
// Hits, EMP, shots, blasts and jump effects go through the server, which checks and limits them (HitUpRpc, ShotUpRpc...:
// NetGuard, NetRateLimit) before passing them on; only the server may send the passed-on ones (InvokePermission.Server).
// The ship looks and sounds like the owner's: its engine glow and exhaust (ShipExhaust) while their engine shows, bigger
// with their boost, the engine loop (3D), their cloak (NpcCloak's look, off the radar from 25 %, NPCs don't fire at it;
// a phase cloak: shots, blasts and the local ship pass through, Target.phased),
// and an EMP's lightning. Their jumps too: the Khador Drive's charge sound and khador_jump fx, a jumpgate's jump animation and
// sound (SystemJump's events, JumpFxRpc), the ship gone when theirs vanishes (and an explosion when it was destroyed). EMP on a player (the remake's pick: players have no EMP pool) drains that much shield and
// shows the lightning for 1.5 s. The owner also shares their standings (Standing.*With; mods'races too,
// NetModRaceStandings), so the NPCs of an orbit another player runs treat them by their own standing.
// Elsewhere (another orbit, docked) all of it is hidden; the players docked at the same station see them in their hangar
// instead (NetHangar).

using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.UI;
using GoF2Remake.Visuals;
using GoF2Remake.World;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.SceneManagement;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed partial class NetPlayer : NetworkBehaviour, IPilot, World.IOrbitPeer, INetPosed
    {
        public enum Place : byte { None = 0, Space = 1, Hangar = 2, Departing = 3 }

        /// <summary>The collision sphere per unit of the model's bounding radius (about both ships' size).</summary>
        const float CollisionScale = 1.6f;

        static readonly NetworkVariableReadPermission Read = NetworkVariableReadPermission.Everyone;
        static readonly NetworkVariableWritePermission Write = NetworkVariableWritePermission.Owner;

        readonly NetworkVariable<int> ship = new NetworkVariable<int>(-1, Read, Write);

        readonly NetworkVariable<bool> fittedStealthGenerator = new NetworkVariable<bool>(false, Read, Write);
        readonly NetworkVariable<FixedString128Bytes> pilot = new NetworkVariable<FixedString128Bytes>(default, Read, Write);
        readonly NetworkVariable<int> station = new NetworkVariable<int>(-1, Read, Write);
        readonly NetworkVariable<byte> place = new NetworkVariable<byte>((byte)Place.None, Read, Write);
        readonly NetworkVariable<bool> authority = new NetworkVariable<bool>(false, Read, Write);   // its game built / runs its orbit's traffic
        readonly NetworkVariable<int> runsOrbit = new NetworkVariable<int>(-1);   // the server's: the orbit it runs (NetState.UpdateOrbitRunners)
        readonly NetworkVariable<bool> runsOrbitActive = new NetworkVariable<bool>(false);   // separate: -1 is also a valid Void orbit id
        readonly NetworkVariable<int> squad = new NetworkVariable<int>(0);   // the host's (NetSquad), 0 = none
        readonly NetworkVariable<bool> observer = new NetworkVariable<bool>(false);   // the server's: another device controls the profile
        readonly NetworkVariable<FixedString32Bytes> factionTag = new NetworkVariable<FixedString32Bytes>();   // the server's: NetFactions, "" = none

        readonly NetworkVariable<int> wreckControlProgress = new NetworkVariable<int>(0,
            NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

        internal int WreckControlProgress => wreckControlProgress.Value;

        internal int WreckControlEarnedSeconds => (wreckControlProgress.Value >> 2) - 1;

        internal bool WreckControlContested => (wreckControlProgress.Value & 1) != 0;

        internal bool WreckControlAdvancing => (wreckControlProgress.Value & 2) != 0;


        internal void SetWreckControlProgress(int earnedSeconds, bool contested, bool advancing)
        {
            int value = ((earnedSeconds + 1) << 2) | (contested ? 1 : 0) | (advancing ? 2 : 0);
            if (IsServer && wreckControlProgress.Value != value) wreckControlProgress.Value = value;
        }


        readonly NetworkVariable<FixedString4096Bytes> stationProjectsFundable = new NetworkVariable<FixedString4096Bytes>(default,
            NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);


        internal void SetStationProjectFundingAccess(string ids)
        {
            if (!IsServer) return;
            var encoded = new FixedString4096Bytes(ids);
            if (!stationProjectsFundable.Value.Equals(encoded)) stationProjectsFundable.Value = encoded;
        }


        internal bool CanFundStationProjectInUi(int id) =>
            System.Array.IndexOf(stationProjectsFundable.Value.ToString().Split(','), id.ToString()) >= 0;


        readonly NetworkVariable<FixedString4096Bytes> stationLedgers = new NetworkVariable<FixedString4096Bytes>(default,
            NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

        internal void SetStationLedgerAccess(string ids)
        {
            if (!IsServer) return;
            var encoded = new FixedString4096Bytes(ids);
            if (!stationLedgers.Value.Equals(encoded)) stationLedgers.Value = encoded;
        }

        internal bool CanViewStationLedgerInUi(int id) =>
            System.Array.IndexOf(stationLedgers.Value.ToString().Split(','), id.ToString()) >= 0;


        internal bool CanUseStationStockInUi => AvailableStationActions.HasFlag(StationProjectActions.UseStationStock);

        internal bool CanRelinquishBuilderRightsInUi => AvailableStationActions.HasFlag(StationProjectActions.RelinquishBuilder);


        readonly NetworkVariable<byte> stationProjectActions = new NetworkVariable<byte>(0,
            NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

        internal StationProjectActions AvailableStationActions => (StationProjectActions)stationProjectActions.Value;

        internal void SetStationProjectActions(StationProjectActions value)
        {
            if (IsServer && stationProjectActions.Value != (byte)value) stationProjectActions.Value = (byte)value;
        }


        readonly NetworkVariable<FixedString64Bytes> profileAccount = new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

        readonly NetworkVariable<FixedString64Bytes> factionId = new NetworkVariable<FixedString64Bytes>(default,
            NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

        int gateRequestSequence;

        System.Action<int> gateTravelReply;
        readonly NetworkVariable<int> factionHome = new NetworkVariable<int>(-1);   // the server's: the faction's home station, -1 = none
        readonly NetworkVariable<int> tollStation = new NetworkVariable<int>(-1);
        int lastFactionDock = -1;
        internal void AcceptToll(int at) { if (IsServer) tollStation.Value = at; }
        readonly NetworkVariable<bool> distress = new NetworkVariable<bool>(false, Read, Write);  // NetDistress: calls for help
        readonly NetworkVariable<bool> admin = new NetworkVariable<bool>(false);   // the server's: admin commands (NetCommands)
        readonly NetworkVariable<byte> staffRole = new NetworkVariable<byte>(0);   // the server's: the profile's role (NetModeration)
        readonly NetworkVariable<bool> visible = new NetworkVariable<bool>(true, Read, Write);   // the ship's model shows (gone in a jump, exploded)
        // Owner-written platform/input flags for mod-selected SMEP AI. Unknown clients default to mobile touch.
        readonly NetworkVariable<bool> mobilePlatform = new NetworkVariable<bool>(true, Read, Write);
        readonly NetworkVariable<bool> mobileTouchControls = new NetworkVariable<bool>(true, Read, Write);
        readonly NetworkVariable<int> standing0 = new NetworkVariable<int>(0, Read, Write);    // Session.Standing, the signature
        readonly NetworkVariable<int> standing1 = new NetworkVariable<int>(0, Read, Write);
        readonly NetworkVariable<int> signature = new NetworkVariable<int>(-1, Read, Write);
        // Remake mods: the standings toward mods'races (NetModRaceStandings), and another player's read back
        readonly NetworkVariable<FixedString4096Bytes> modRaceStanding = new NetworkVariable<FixedString4096Bytes>(default, Read, Write);

        readonly NetworkVariable<FixedString4096Bytes> serverRaceStanding = new NetworkVariable<FixedString4096Bytes>(default);

        readonly Dictionary<string, int> serverRaceStandings = new Dictionary<string, int>(System.StringComparer.Ordinal);

        internal void SetServerReputation(Dictionary<string, int> standings)
        {
            if (!IsServer || IsOwner) return;
            serverRaceStandings.Clear();
            foreach (var entry in standings) serverRaceStandings[entry.Key] = entry.Value;
            serverRaceStanding.Value = NetModRaceStandings.Encode(standings);
        }
        readonly Dictionary<string, int> modRaceStandings = new Dictionary<string, int>(System.StringComparer.Ordinal);
        readonly NetworkVariable<long> missionRun = new NetworkVariable<long>(0, Read, Write);   // NetMissions: the mission its level runs
        readonly NetworkVariable<long> missionHeld = new NetworkVariable<long>(0, Read, Write);  // the mission this player holds (netId)
        readonly NetworkVariable<int> missionCargo = new NetworkVariable<int>(0, Read, Write);   // containers 116 | 117 << 10 | passengers << 20
        readonly NetworkVariable<long> shownCargo = new NetworkVariable<long>(0, Read, Write);   // what others' scanners read (CargoSpoof.Pack)
        readonly NetworkVariable<int> spoofChance = new NetworkVariable<int>(0, Read, Write);   // the mounted cargo spoofer's, for the events
        // The mission orbit's runner: its route ("x,y,z;..."), clock (ms) and Challenge score (player << 16 | others), for the
        // squadmates there (FreelanceOrbit's follower mode).
        readonly NetworkVariable<FixedString512Bytes> missionRoute = new NetworkVariable<FixedString512Bytes>(default, Read, Write);
        readonly NetworkVariable<float> missionClock = new NetworkVariable<float>(0f, Read, Write);
        readonly NetworkVariable<int> missionScore = new NetworkVariable<int>(0, Read, Write);
        readonly NetworkVariable<bool> siegeRun = new NetworkVariable<bool>(false, Read, Write);   // KaamoSiege: builds the siege here

        readonly NetworkVariable<int> constructionDockProject = new NetworkVariable<int>(-1, Read, Write);

        internal int ConstructionDockProject => IsOwner && level != null && level.Docking?.IsDocked == true &&
            level.Layout != null && level.Docking.Target?.DockingType == ObjectDocking.ConstructionSite
            ? NetPlayerStations.StationAt(level.Layout.stationIndex)?.id ?? -1 : IsOwner ? -1 : constructionDockProject.Value;
        readonly NetworkVariable<bool> atObject = new NetworkVariable<bool>(false, Read, Write);   // docked at an object (ObjectDocking)
        readonly NetworkVariable<FixedString512Bytes> turretItem = new NetworkVariable<FixedString512Bytes>(default, Read, Write);   // the mounted turrets (PackTurrets)
        readonly NetworkVariable<FixedString128Bytes> weapons = new NetworkVariable<FixedString128Bytes>(default, Read, Write);   // primaries | secondaries (PackWeapons)
        readonly NetworkVariable<FixedString512Bytes> build = new NetworkVariable<FixedString512Bytes>(default, Read, Write);   // a kit ship's build (BuildText)
        readonly NetworkVariable<bool> hangarRun = new NetworkVariable<bool>(false, Read, Write);   // runs its hangar's NPC ships (NetHangar)
        readonly NetworkVariable<bool> arrivedFlying = new NetworkVariable<bool>(false, Read, Write);   // docked by flying in (StationLevel)
        readonly NetworkVariable<int> miningAsteroid = new NetworkVariable<int>(-1, Read, Write);   // drilling this asteroid (NetOrbit index)
        readonly NetworkVariable<int> landedAsteroid = new NetworkVariable<int>(-1, Read, Write);   // landing on / docked at / drilling it
        readonly NetworkVariable<FixedString512Bytes> card = new NetworkVariable<FixedString512Bytes>(default, Read, Write);   // Career.CardText: rank, face, statistics, motto
        readonly NetworkVariable<bool> lookingForWing = new NetworkVariable<bool>(false, Read, Write);   // an open squad: others may Join (NetState.JoinOpenSquadRpc)
        readonly NetworkVariable<bool> leading = new NetworkVariable<bool>(false, Read, Write);   // leads the squad's travel (NetLead)
        readonly NetworkVariable<ulong> gunnerOf = new NetworkVariable<ulong>(ulong.MaxValue);   // the server's: mans this pilot's turret (NetGunner)
        readonly NetworkVariable<int> gunnerTurret = new NetworkVariable<int>(-1);   // the server's: ... the one on this turret mount

        // ---- The synced state the others read --------------------------------------------------------------------

        /// <summary>Every player in the session, the local one included.</summary>
        public static readonly List<NetPlayer> All = new List<NetPlayer>();
        /// <summary>The local player's, null outside a session.</summary>
        public static NetPlayer Local { get; private set; }

        internal bool HasFittedStealthGenerator => fittedStealthGenerator.Value;

        void WantedSystemChanged(int previous, int current) => NetFactions.ObserveWantedSystem(this);

        /// <summary>Server: the ship this player flew before ShipIndex (a dealer trade-in puts it on the dealer's list,
        /// NetState.StockShipRpc: the trade may arrive before or after the new ship), -1 = none.</summary>
        public int PreviousShip { get; private set; } = -1;

        // ---- The remote ship and spawning ------------------------------------------------------------------------

        readonly NetSmoothing smoothing = new NetSmoothing();
        SpaceLevel level;
        StationLevel dock;
        Transform localShip;
        GameObject model;
        Target target;
        Obstacle obstacle;
        NetShotSender sender;
        NetShotMirror mirror;
        bool shown, joinNoticePending, joinAnnounced;
        const float CollisionModeReportInterval = 2f, CollisionModeReportGrace = 8f, CollisionModeMismatchGrace = 2f;
        const byte UnknownCollisionMode = byte.MaxValue;
        byte reportedCollisionMode = UnknownCollisionMode;
        float nextCollisionModeReport, collisionModeReportDeadline, collisionModeMismatchSince;
        bool collisionModeWarningSent;
        /// <summary>The chat's join / leave notices (a relog loop flooded the chat): a join is told only once the player has
        /// stayed JoinNoticeSeconds, and not when they left less than QuietRejoinSeconds ago; a leave only when their join
        /// was told (or they were here before this game joined), and once per QuietRejoinSeconds per name.</summary>
        const float JoinNoticeSeconds = 15f, QuietRejoinSeconds = 120f;
        static readonly Dictionary<string, float> lastLeft = new Dictionary<string, float>(), lastLeaveNotice = new Dictionary<string, float>();
        ShipExhaust exhaust;
        World.NpcCloak cloakLook;
        AudioSource engineLoop;
        float engineVolume, empShockMs;
        EmpSparks sparks, ownSparks;
        AssembledObject asm;
        float spawnedAt;
        SystemJump hookedJump;
        GameObject jumpedGate;   // a gate this player went through here: back to idle after its animation
        float gateResetMs;

        /// <summary>This player's ship as a Target here: the local player's own where it is theirs, else the proxy Target.</summary>
        public Target LocalTarget => IsOwner ? (level != null && level.Health != null ? level.Health.Target : null) : target;


        /// <summary>Server: the selected authority for an orbit, or null when nobody is currently running it.</summary>
        internal static NetPlayer OrbitRunner(int orbitStationIndex) =>
            NetGame.IsServer ? All.Find(p => p != null && p.IsSpawned && p.OrbitAuthority &&
                p.RunsOrbitActive && p.RunsOrbit == orbitStationIndex) : null;


        /// <summary>The completed construction was saved: refresh the live orbit's gate.</summary>
        internal void BroadcastJumpgateRestored(int orbitStationIndex)
        {
            if (!IsServer || !IsSpawned || !RunsOrbitActive || RunsOrbit != orbitStationIndex) return;
            var layout = OrbitLayout.Build(NetGame.Db, orbitStationIndex);
            var gate = NetPlayerStations.FindJumpgate(orbitStationIndex);
            if (layout != null && layout.hasJumpgate && gate != null)
                JumpgateRestoredRpc(orbitStationIndex, layout.jumpgate, gate.modelPreset, gate.modelReference ?? "");
        }


        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void JumpgateRestoredRpc(int orbitStationIndex, Vector3 gatePosition, int modelPreset, string modelReference)
        {
            if (!RunsOrbitActive || RunsOrbit != orbitStationIndex ||
                Local == null || !Local.InSpace || Local.Station != orbitStationIndex) return;
            if (Local.level != null && Local.level.Layout != null &&
                Local.level.Layout.stationIndex == orbitStationIndex)
                Local.level.OnPlayerJumpgateRestored(gatePosition, modelPreset, modelReference);
        }


        /// <summary>Server: notify pilots of a persisted EMP shutdown immediately.</summary>
        internal void BroadcastJumpgateEmp(int orbitStationIndex, long untilUtc)
        {
            if (!IsServer || !IsSpawned || !RunsOrbitActive || RunsOrbit != orbitStationIndex) return;
            JumpgateEmpRpc(orbitStationIndex, untilUtc);
        }


        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void JumpgateEmpRpc(int orbitStationIndex, long untilUtc)
        {
            if (!RunsOrbitActive || RunsOrbit != orbitStationIndex ||
                Local == null || !Local.InSpace || Local.Station != orbitStationIndex) return;
            if (Local.level != null && Local.level.Layout != null &&
                Local.level.Layout.stationIndex == orbitStationIndex)
                Local.level.OnPlayerJumpgateEmpShutdown(untilUtc);
        }


        /// <summary>Server: broadcast a saved gate-destruction event on the orbit runner's network object.</summary>
        internal void BroadcastJumpgateExplosion(int orbitStationIndex, bool permanentlyDestroyed)
        {
            if (!IsServer || !IsSpawned || !RunsOrbitActive || RunsOrbit != orbitStationIndex) return;
            JumpgateExplosionRpc(orbitStationIndex, permanentlyDestroyed);
        }


        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void JumpgateExplosionRpc(int orbitStationIndex, bool permanentlyDestroyed)
        {
            // Every player object receives its own invocation; only the runner's object handles the event
            // and only clients physically present in the orbit spawn the effect.
            if (!RunsOrbitActive || RunsOrbit != orbitStationIndex ||
                Local == null || !Local.InSpace || Local.Station != orbitStationIndex) return;
            if (Local.level != null && Local.level.Layout != null &&
                Local.level.Layout.stationIndex == orbitStationIndex)
                Local.level.OnPlayerJumpgateDestroyed(permanentlyDestroyed);
        }


        int stationUiSequence;

        float stationUiSentAt;

        System.Action<string> stationUiReply;

        string stationUiCompactArgs;

        int stationUiStorageOrbit;

        bool stationUiStorage;

        int lastStationStorageSequence;

        internal bool StationStoragePending => stationUiStorage && stationUiReply != null && Time.realtimeSinceStartup - stationUiSentAt < 10f;

        internal bool RequestStationUiCommand(string command, System.Action<string> reply)
        {
            if (!IsOwner || !IsSpawned || reply == null || string.IsNullOrEmpty(command) ||
                !command.StartsWith("/station ", System.StringComparison.OrdinalIgnoreCase)) return false;
            if (NetStock.PriceTradePending || stationUiReply != null && Time.realtimeSinceStartup - stationUiSentAt < 10f) return false;
            string args = command.Substring(9);
            bool goods = TryParseStorageGoods(args, out int storageStation, out int item, out int amount, out bool deposit);
            bool hull = TryParseMarketplaceHull(args, out int hullStation, out int listing, out bool cancel);
            bool syncStorage = (IsStorageUiCommand(args) || hull) && !IsServer;
            bool compact = syncStorage && (goods || hull);
            if (compact && !NetProfileClient.CanRequestCompactTrade) return false;
            int uploadSequence = syncStorage && !compact ? NetProfileClient.UploadForStationStorage() : 0;
            if (syncStorage && !compact && uploadSequence == 0) return false;
            stationUiReply = reply;
            stationUiSentAt = Time.realtimeSinceStartup;
            stationUiSequence = stationUiSequence == int.MaxValue ? 1 : stationUiSequence + 1;
            stationUiStorage = syncStorage;
            stationUiStorageOrbit = Station;
            stationUiCompactArgs = compact ? args : null;
            if (compact && hull)
                NetState.Instance.RequestStationHullPurchaseRpc(stationUiSequence, hullStation, listing, cancel,
                    NetProfileClient.EconomyRevision, Session.ShipIndex, Session.Credits, NetProfiles.FleetDigest(Session.KaamoShips));
            else if (compact)
                NetState.Instance.RequestStationCargoRpc(stationUiSequence, storageStation, item, amount, deposit,
                    NetProfileClient.EconomyRevision, Session.ShipIndex, Session.Credits, Shop.CargoOf(item),
                    System.Math.Max(0, Shop.FreeCargo(NetGame.Db)), Hangar.IsSaleable(item));
            else if (syncStorage) NetState.Instance.RequestStationStorageRpc(stationUiSequence, args, uploadSequence);
            else StationUiCommandRpc(stationUiSequence, args);
            return true;
        }


        internal static bool IsStorageUiCommand(string args)
        {
            if (string.IsNullOrWhiteSpace(args)) return false;
            int split = args.IndexOf(' ');
            if (split < 0) return false;
            return args.Substring(0, split).ToLowerInvariant() is "deposit" or "withdraw" or
                "storage-store-hull" or "storage-take-hull" or "storage-store-large" or "storage-take-large";
        }


        static bool TryParseStorageGoods(string args, out int station, out int item, out int amount, out bool deposit)
        {
            station = item = amount = 0; deposit = false;
            var words = args.Split(' ');
            if (words.Length != 4) return false;
            string command = words[0].ToLowerInvariant();
            deposit = command == "deposit";
            return (deposit || command == "withdraw") && int.TryParse(words[1], out station) &&
                int.TryParse(words[2], out item) && int.TryParse(words[3], out amount) && amount >= 1 && amount <= 500;
        }


        static bool TryParseMarketplaceHull(string args, out int station, out int listing, out bool cancel)
        {
            station = listing = 0; cancel = false;
            var words = args.Split(' ');
            if (words.Length != 3) return false;
            string command = words[0].ToLowerInvariant();
            cancel = command == "delist-ship";
            return (cancel || command == "buy-ship") && int.TryParse(words[1], out station) &&
                int.TryParse(words[2], out listing) && listing > 0;
        }


        bool BeginStationStorageRequest(int sequence)
        {
            if (sequence <= 0 || (sequence <= lastStationStorageSequence && !(lastStationStorageSequence == int.MaxValue && sequence == 1))) return false;
            lastStationStorageSequence = sequence;
            return true;
        }


        internal void ReceiveStationCargoCommand(int sequence, int station, int item, int amount, bool deposit,
            long revision, int ship, long balance, int cargo, int room, bool saleable)
        {
            if (!IsServer) return;
            if (!BeginStationStorageRequest(sequence) || !InHangar || !NetGuard.Item(item) || amount < 1 || amount > 500 ||
                !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Command))
            { StationUiResultRpc(sequence, "Invalid or rate-limited storage transaction."); return; }
            var baseline = NetProfiles.CheckTradeBaseline(OwnerClientId, item, revision, ship, balance, cargo, room, saleable);
            if (baseline == NetProfiles.TradeBaseline.NeedsUpload)
            { StationCargoNeedsUploadRpc(sequence); return; }
            if (baseline != NetProfiles.TradeBaseline.Match)
            { StationUiResultRpc(sequence, "Profile update pending. Try the transfer again shortly."); return; }
            ExecuteStationUiCommand(sequence, $"{(deposit ? "deposit" : "withdraw")} {station} {item} {amount}", rateChecked: true);
        }


        internal void ReceiveStationHullPurchase(int sequence, int station, int listing, bool cancel,
            long revision, int ship, long balance, string digest)
        {
            if (!IsServer) return;
            if (!BeginStationStorageRequest(sequence) || !InHangar || listing <= 0 || digest == null || digest.Length != 64 ||
                !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Command))
            { StationUiResultRpc(sequence, "Invalid or rate-limited ship transaction."); return; }
            var baseline = NetProfiles.CheckFleetBaseline(OwnerClientId, revision, ship, balance, digest);
            if (baseline == NetProfiles.TradeBaseline.NeedsUpload)
            { StationCargoNeedsUploadRpc(sequence); return; }
            if (baseline != NetProfiles.TradeBaseline.Match)
            { StationUiResultRpc(sequence, "Profile update pending. Try the purchase again shortly."); return; }
            // The same station-market settlement validates docking, listing ownership, fleet
            // capacity, credits and tax; only the success receipt changes.
            StationUiResultRpc(sequence, NetPlayerStations.SettleMarketplaceShip(this, station, listing, cancel, compactReceipt: true));
        }


        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void StationCargoNeedsUploadRpc(int sequence)
        {
            if (!IsOwner || sequence != stationUiSequence || stationUiReply == null || stationUiCompactArgs == null) return;
            string args = stationUiCompactArgs;
            stationUiCompactArgs = null; stationUiStorage = false;
            int upload = InHangar && Station == stationUiStorageOrbit ? NetProfileClient.UploadForStationStorage() : 0;
            if (upload == 0)
            {
                var reply = stationUiReply; stationUiReply = null;
                reply?.Invoke("Profile data could not synchronize. Try the transaction again.");
                return;
            }
            stationUiStorage = true;
            stationUiSentAt = Time.realtimeSinceStartup;
            stationUiSequence = stationUiSequence == int.MaxValue ? 1 : stationUiSequence + 1;
            NetState.Instance.RequestStationStorageRpc(stationUiSequence, args, upload);
        }


        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void StationUiCommandRpc(int sequence, string args, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId) return;
            ExecuteStationUiCommand(sequence, args);
        }


        internal void ReceiveStationStorageCommand(int sequence, string args, int uploadSequence)
        {
            if (!IsServer) return;
            if (!BeginStationStorageRequest(sequence) || string.IsNullOrWhiteSpace(args) || args.Length > NetGuard.MaxCommandArgs ||
                !(IsStorageUiCommand(args) || TryParseMarketplaceHull(args, out _, out _, out _)))
                StationUiResultRpc(sequence, "Invalid storage command.");
            else if (!NetProfiles.ConsumeActionUpload(OwnerClientId, uploadSequence))
                StationUiResultRpc(sequence, "Cargo or fleet data has not synced yet. Try the transfer again.");
            else ExecuteStationUiCommand(sequence, args);
        }


        void ExecuteStationUiCommand(int sequence, string args, bool rateChecked = false)
        {
            string result;
            if (string.IsNullOrWhiteSpace(args) || args.Length > NetGuard.MaxCommandArgs)
                result = "Invalid station command.";
            else if (!rateChecked && !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Command))
                result = "Too many station requests. Try again shortly.";
            else if (!ResolveManagementCommand(ref args))
                result = "This selection is no longer available. Refresh the page and select again.";
            else
                result = NetCommands.RunOnServer("station", args, this) ?? "Station command unavailable.";
            StationUiResultRpc(sequence, result ?? "");
        }


        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void StationUiResultRpc(int sequence, string result)
        {
            if (!IsOwner || sequence != stationUiSequence) return;
            var reply = stationUiReply;
            stationUiReply = null;
            stationUiStorage = false; stationUiCompactArgs = null;
            if (!string.IsNullOrEmpty(result)) NetChat.Notice(result);
            reply?.Invoke(result);
        }


        readonly System.Collections.Generic.Dictionary<string, string> managementTargets = new System.Collections.Generic.Dictionary<string, string>();

        readonly System.Collections.Generic.Dictionary<string, string> managementTokens = new System.Collections.Generic.Dictionary<string, string>();

        string ManagementToken(string id)
        {
            if (managementTokens.TryGetValue(id, out string value)) return value;
            value = "target:" + System.Guid.NewGuid().ToString("N");
            managementTokens[id] = value; managementTargets[value] = id; return value;
        }

        int managementCatalogueSequence;

        System.Action<NetPlayerStations.ManagementCatalogue> managementCatalogueReply;

        internal bool RequestManagementCatalogue(int station, int page, System.Action<NetPlayerStations.ManagementCatalogue> reply)
        {
            if (!IsOwner || !IsSpawned || reply == null) return false;
            managementCatalogueReply = reply;
            managementCatalogueSequence = managementCatalogueSequence == int.MaxValue ? 1 : managementCatalogueSequence + 1;
            ManagementCatalogueRequestRpc(managementCatalogueSequence, station, page); return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ManagementCatalogueRequestRpc(int sequence, int station, int page, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Request)) return;
            ManagementCatalogueReplyRpc(sequence, JsonUtility.ToJson(NetPlayerStations.ManagementCatalogueFor(this, station, page, ManagementToken)));
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void ManagementCatalogueReplyRpc(int sequence, string json)
        {
            if (!IsOwner || sequence != managementCatalogueSequence) return;
            var reply = managementCatalogueReply; managementCatalogueReply = null;
            try { reply?.Invoke(JsonUtility.FromJson<NetPlayerStations.ManagementCatalogue>(json)); }
            catch (System.Exception e) { Debug.LogWarning("Station management catalogue: " + e.Message); }
        }

        bool ResolveManagementCommand(ref string args)
        {
            // Never interpret words in announcement or denial text as selector tokens.
            var words = args.Split(' ');
            if (words.Length < 3) return true;
            int last = words[0] switch {
                "transfer" or "successor" => 3, "jumpgate-blacklist" => 4,
                "jumpgate-race" or "race-policy" => words.Length > 2 && words[2] == "exempt" ? 4 : -1,
                "role" or "permission" or "pilot-tax" or "pilot-market-access" or "ban" or "unban" or "ban-faction" or "unban-faction" or "successor-delegate" or "individual-successor" => 2,
                "store-ship" or "retrieve-ship" or "storage-store-hull" or "storage-take-hull" or "storage-store-large" or "storage-take-large" or "drydock-store" or "drydock-retrieve" or "list-ship" => 2,
                _ => -1 };
            if (last < 0 || last >= words.Length) return true;
            string selected = words[last];
            if (selected.StartsWith("target:", System.StringComparison.Ordinal))
            {
                if (!managementTargets.TryGetValue(selected, out string resolved)) return false;
                words[last] = resolved;
            }
            else if (selected.StartsWith("fleet-hull:") || selected.StartsWith("hangar-hull:") || selected.StartsWith("drydock-hull:"))
            {
                string expected = words[0] is "retrieve-ship" or "storage-take-hull" ? "hangar-hull:" : words[0] is "drydock-retrieve" or "storage-take-large" ? "drydock-hull:" : "fleet-hull:";
                if (!selected.StartsWith(expected) || !int.TryParse(words[1], out int station) ||
                    !NetPlayerStations.ResolveManagementHull(this, station, selected, out string index)) return false;
                words[last] = index;
            }
            args = string.Join(" ", words); return true;
        }


        int stationMarketSequence;

        System.Action<NetPlayerStations.MarketUiCatalogue> stationMarketReply;

        internal bool RequestStationMarket(int station, int page, System.Action<NetPlayerStations.MarketUiCatalogue> reply)
        {
            if (!IsOwner || !IsSpawned || reply == null) return false;
            stationMarketReply = reply;
            stationMarketSequence = stationMarketSequence == int.MaxValue ? 1 : stationMarketSequence + 1;
            StationMarketRequestRpc(stationMarketSequence, station, page);
            return true;
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void StationMarketRequestRpc(int sequence, int station, int page, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Request)) return;
            StationMarketReplyRpc(sequence, JsonUtility.ToJson(NetPlayerStations.MarketCatalogueFor(this, station, page)));
        }

        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void StationMarketReplyRpc(int sequence, string json)
        {
            if (!IsOwner || sequence != stationMarketSequence) return;
            var reply = stationMarketReply;
            stationMarketReply = null;
            try { reply?.Invoke(JsonUtility.FromJson<NetPlayerStations.MarketUiCatalogue>(json)); }
            catch (System.Exception e) { Debug.LogWarning("Station marketplace snapshot: " + e.Message); }
        }


        int stationPlannerSequence;

        System.Action<int[]> stationPlannerReply;

        internal bool RequestStationPlannerLocations(System.Action<int[]> reply)
        {
            if (!IsOwner || !IsSpawned || reply == null) return false;
            stationPlannerReply = reply;
            stationPlannerSequence = stationPlannerSequence == int.MaxValue ? 1 : stationPlannerSequence + 1;
            StationPlannerRequestRpc(stationPlannerSequence);
            return true;
        }


        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void StationPlannerRequestRpc(int sequence, RpcParams rpc = default)
        {
            if (!IsServer || rpc.Receive.SenderClientId != OwnerClientId || !NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Request)) return;
            StationPlannerReplyRpc(sequence, NetPlayerStations.AvailableConstructionOrbits(this));
        }


        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void StationPlannerReplyRpc(int sequence, int[] orbits)
        {
            if (!IsOwner || sequence != stationPlannerSequence) return;
            var reply = stationPlannerReply;
            stationPlannerReply = null;
            reply?.Invoke(orbits ?? System.Array.Empty<int>());
        }


        internal string LastPlayerGateRefusal { get; private set; }


        /// <summary>Explicit player-gate travel request, separate from ordinary orbit changes.</summary>
        public bool RequestPlayerJumpgateTravel(int orbit, System.Action<int> done)
        {
            if (!IsOwner || !IsSpawned || done == null) return false;
            gateTravelReply = done;
            LastPlayerGateRefusal = null;
            gateRequestSequence = gateRequestSequence == int.MaxValue ? 1 : gateRequestSequence + 1;
            PlayerGateTravelUpRpc(orbit, gateRequestSequence);
            return true;
        }


        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void PlayerGateTravelUpRpc(int orbitStationIndex, int sequence, RpcParams rpc = default)
        {
            int arrival = -1;
            string reason = null;
            if (IsServer && rpc.Receive.SenderClientId == OwnerClientId &&
                NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Claim))
            {
                reason = NetPlayerStations.JumpgateBlacklistRefusal(this, orbitStationIndex);
                int system = NetPlayerStations.JumpgateDestinationForInteraction(this, orbitStationIndex);
                if (system >= 0)
                {
                    int target = NetPlayerStations.JumpgateDestinationStation(orbitStationIndex);
                    if (target >= 0)
                    {
                        bool newlyDiscovered = !NetProfiles.HasDiscoveredSystem(ProfileAccount, system);
                        if (NetProfiles.DiscoverSystem(ProfileAccount, system))
                        {
                            arrival = target;
                            JumpgateDiscoveryRpc(system, newlyDiscovered);
                        }
                    }
                }
            }
            PlayerGateTravelReplyRpc(sequence, arrival, arrival < 0 ? reason ?? "" : "");
        }


        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void PlayerGateTravelReplyRpc(int sequence, int arrival, string reason)
        {
            if (!IsOwner || sequence != gateRequestSequence) return;
            var reply = gateTravelReply;
            gateTravelReply = null;
            LastPlayerGateRefusal = reason;
            if (arrival < 0 && !string.IsNullOrEmpty(reason)) NetChat.Notice(reason);
            reply?.Invoke(arrival);
        }


        [Rpc(SendTo.Owner, InvokePermission = RpcInvokePermission.Server)]
        void JumpgateDiscoveryRpc(int systemIndex, bool newlyDiscovered)
        {
            if (!IsOwner || NetGame.Db?.Systems?.Find(x => x != null && x.index == systemIndex) == null) return;
            GalaxyMap.Reveal(NetGame.Db, systemIndex);
            if (newlyDiscovered)
            {
                string name = NetGame.Db.Systems.Find(x => x != null && x.index == systemIndex)?.name ?? ("System " + systemIndex);
                NetChat.Notice("New system discovered: " + name + ".");
            }
        }


        void FreightNewsSystemChanged(int previous, int current)
        {
            if (IsServer && NetNews.FreightSystem(previous) != NetNews.FreightSystem(current))
                NetNews.SendAll(OwnerClientId);
            else if (IsServer && previous != current)
                NetNews.SendStationActivity(OwnerClientId, current);
        }

        public override void OnNetworkSpawn()
        {
            DontDestroyOnLoad(gameObject);
            All.Add(this);
            name = $"NetPlayer {OwnerClientId}";
            if (IsServer) collisionModeReportDeadline = Time.unscaledTime + CollisionModeReportGrace;
            if (IsServer) ship.OnValueChanged += (old, _) => PreviousShip = old;
            if (IsServer)
            {
                station.OnValueChanged += OnStationValueChanged;
                station.OnValueChanged += WantedSystemChanged;
                station.OnValueChanged += FreightNewsSystemChanged;
                place.OnValueChanged += OnPlaceValueChanged;
            }
            if (IsServer)
            {
                string account = NetProfiles.AccountOf(OwnerClientId);
                profileAccount.Value = account ?? "";
                NetProfiles.RefreshServerReputation(this);
                var faction = NetFactions.Of(account);
                factionId.Value = faction?.id ?? "";
                factionTag.Value = faction?.tag ?? "";
                SetStaffRole(NetModeration.RoleOfClient(OwnerClientId));   // signed in before the ship spawned
            }
            if (IsServer) NetNews.SendAll(OwnerClientId);   // the sector's recent news for their ticker
            NetPoses.Register(this);
            if (IsOwner)
            {
                NetFactionsClient.ResetToll();
                Local = this;
                spawnedAt = Time.unscaledTime;
                ship.Value = Session.ShipIndex;
                pilot.Value = NetGame.Clean(NetGame.PlayerName);
                NetModRaceStandings.Resend();
                piratePilot.OnValueChanged += (_, v) => { if (v) Standing.EnforcePiracyLock(); };
                if (IsPirate) Standing.EnforcePiracyLock();
                sender = new NetShotSender(SendShot, (item, at) => BlastUpRpc(item, at), () => level != null && level.Weapons != null ? level.Weapons.LockTarget : null, () => NetworkObjectId);
                SceneManager.sceneLoaded += OnSceneLoaded;
                admin.OnValueChanged += (_, on) => NetChat.Notice(on
                    ? Localization.Extra("mpYouAdmin", "You are now an admin: /kick is available (/help).")
                    : Localization.Extra("mpYouNotAdmin", "You are no longer an admin."));
                FindLevel();
                return;
            }
            ship.OnValueChanged += (_, s) => { if (target != null) target.netShipIndex = s; BuildModel(s); };   // the class scanner reads it
            shownCargo.OnValueChanged += (_, c) => { if (target != null) target.netCargo = ShownList(c); };   // the cargo scanner reads it
            // Docked = repaired (the pose stream stops there, so its last hull would linger until the next launch's first pose).
            place.OnValueChanged += (_, now) => { if (now != (byte)Place.Space) { look.hull = WireQuant.Fraction(1f); hasPose = false; } };
            turretItem.OnValueChanged += (_, _) => { if (!IsOwner) BuildModel(ship.Value); };
            weapons.OnValueChanged += (_, _) => { mirror?.ResetSound(); BuildTurret(); };
            build.OnValueChanged += (_, _) => BuildModel(ship.Value);

            target = gameObject.AddComponent<Target>();
            target.isShip = true;
            target.netShipIndex = ship.Value;
            target.passiveStealthGenerator = fittedStealthGenerator.Value;
            fittedStealthGenerator.OnValueChanged += (_, value) => { if (target != null) target.passiveStealthGenerator = value; };
            target.netCargo = ShownList(shownCargo.Value);
            target.netPilot = true;
            target.customDeath = true;
            target.maxHp = 100f;
            // This player's weapons hitting them count toward them being this player's enemy too (NetAggression, both ways); an NPC's shot
            // relayed by this orbit's authority isn't.
            target.RemoteDamage = (amount, hitVector, byNpc, shieldFactor) => { if (!byNpc) NetAggression.Hit(OwnerClientId, amount); HitUpRpc(amount, hitVector, byNpc, shieldFactor, -1, 0, 0, target.LocalImpact.HasValue, target.LocalImpact.GetValueOrDefault()); };
            target.RemoteHit = (amount, hitVector, byNpc, shieldFactor, weaponItem, sourceObjectId, shotId) =>
            { if (!byNpc) NetAggression.Hit(OwnerClientId, amount); HitUpRpc(amount, hitVector, byNpc, shieldFactor, weaponItem, sourceObjectId, shotId, target.LocalImpact.HasValue, target.LocalImpact.GetValueOrDefault()); };
            target.RemoteEmp = emp => { NetAggression.Hit(OwnerClientId, emp); EmpUpRpc(emp); };
            target.RemoteHeal = points => HealUpRpc(points);   // a squadmate's repair beam (NetPlayerEquipment)
            ApplyName();
            pilot.OnValueChanged += (_, _) => ApplyName();
            factionTag.OnValueChanged += (_, _) => ApplyName();
            piratePilot.OnValueChanged += (_, v) => { ApplyName(); if (IsOwner && v) Standing.EnforcePiracyLock(); };
            if (IsOwner && IsPirate) Standing.EnforcePiracyLock();
            wantedPilot.OnValueChanged += (_, _) => ApplyName();
            if (!IsServer) NetModRaceStandings.Decode(serverRaceStanding.Value, serverRaceStandings);
            serverRaceStanding.OnValueChanged += (_, v) => { if (!IsServer) NetModRaceStandings.Decode(v, serverRaceStandings); };
            NetModRaceStandings.Decode(modRaceStanding.Value, modRaceStandings);
            modRaceStanding.OnValueChanged += (_, v) => NetModRaceStandings.Decode(v, modRaceStandings);
            Target.NetShips.Add(target);
            obstacle = gameObject.AddComponent<Obstacle>();
            obstacle.projectFromVolume = false;
            mirror = new NetShotMirror(transform, () => target, ThroughSquad, () => WeaponTint.ShipColor(ship.Value, ShownBuild), () => ship.Value);
            BuildModel(ship.Value);
            // A mod's ship: this player can arrive before the session's mods are on and their models built (NetMods); the
            // model is built again then.
            Modding.ModShips.ModelsChanged += OnModShipModels;
            SetShown(false);
            // The join notice: once their name is here, and not for the players already in the session when this one joined.
            joinNoticePending = Local != null && Time.unscaledTime - Local.spawnedAt > 3f;
            joinAnnounced = !joinNoticePending;   // already here when this game joined: their leave is told
            spawnedAt = Time.unscaledTime;
        }

        // ---- Collision-mode check --------------------------------------------------------------------------------

        byte lastCollisionModeReported = UnknownCollisionMode;

        // ---- Despawn ---------------------------------------------------------------------------------------------

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                if ((HasRecordedDeath || InSpace && Hull == 0f) && NetState.Instance != null && !NetworkManager.ShutdownInProgress)
                    NetState.Instance.EnsureDeathPenalty(this, refresh: false);
                station.OnValueChanged -= OnStationValueChanged;
                station.OnValueChanged -= WantedSystemChanged;
                station.OnValueChanged -= FreightNewsSystemChanged;
                place.OnValueChanged -= OnPlaceValueChanged;
            }
            // Host: a player going (disconnected: Netcode despawns the player object before OnClientDisconnectCallback) hands
            // what they carried for the squad's mission to a squadmate (not when the whole session closes).
            if (IsServer && !IsOwner && NetState.Instance != null && !NetworkManager.ShutdownInProgress) NetState.Instance.HandOverMission(this);
            All.Remove(this);
            NetPoses.Unregister(this);
            if (!IsOwner) NetPoses.Forget(OwnerClientId);
            if (Local == this) { NetFactionsClient.ResetToll(); Local = null; }
            else if (!IsOwner && NetGame.Active && !NetGame.Dedicated)
            {
                string who = DisplayName;
                float now = Time.unscaledTime;
                lastLeft[who] = now;
                if (joinAnnounced && (!lastLeaveNotice.TryGetValue(who, out float told) || now - told > QuietRejoinSeconds))
                {
                    lastLeaveNotice[who] = now;
                    NetChat.Notice(NetChat.LeftText(who));
                }
            }
            SceneManager.sceneLoaded -= OnSceneLoaded;
            Modding.ModShips.ModelsChanged -= OnModShipModels;
            if (target != null) Target.NetShips.Remove(target);
            sender?.Unhook();
            mirror?.Clear();
            cloakLook?.Dispose();
            sparks?.Clear();
            ownSparks?.Clear();
            ClearEquipment();
        }

        GameObject turretModel, weaponModels;
        static bool testDocked, testLaunched, testGunner;

        // ---- PvP rules and the name ------------------------------------------------------------------------------

        /// <summary>The local player and 'other' (in the same orbit) may shoot each other: in an arena match (its own orbit
        /// id), during a siege between their two factions there (NetFactions), anywhere on a server started with -freepvp
        /// (NetState.FreePvp), or while an event's free for all runs (NetState.FreeForAll: /pvp on, the Free For All node; the
        /// Free For All / King of the Hill templates had stopped working). Squadmates never (NetSquad).</summary>
        static bool PvpWith(NetPlayer other) =>
            other != null && (other.IsPirate || other.IsWanted || (Local != null && (Local.IsPirate || Local.IsWanted)) ||
                               (NetState.Instance != null && NetState.Instance.FreePvp) || NetState.FreeForAll || NetArena.IsArenaOrbit(other.Station)
                              || (Local != null && NetFactionsClient.SiegePvp(other.Station, Local.FactionTag, other.FactionTag)));   // a faction siege

        bool ServerPvpWith(NetPlayer other) =>
            other != null && (IsPirate || IsWanted || other.IsPirate || other.IsWanted ||
                              (NetState.Instance != null && NetState.Instance.FreePvp) || NetState.FreeForAll ||
                              NetArena.IsArenaOrbit(other.Station) ||
                              NetFactionsClient.SiegePvp(Station, FactionTag, other.FactionTag));


        /// <summary>Squad membership is not itself a PvP permission. The opt-in only removes squad immunity.</summary>
        public static bool SquadDamageBlocked(bool sameSquad, bool friendlyFire) => sameSquad && !friendlyFire;

        public static bool PlayerDamageProtected(bool sameSquad, bool pvpAllowed, bool friendlyFire) =>
            !pvpAllowed || SquadDamageBlocked(sameSquad, friendlyFire);


        static bool SquadDamageBlocked(NetPlayer a, NetPlayer b) =>
            SquadDamageBlocked(NetSquad.Same(a, b), Modding.ModContent.SquadFriendlyFireEnabled);

        /// <summary>This player's shots pass through their squadmates (the local player's ship included).</summary>
        bool ThroughSquad(Target t)
        {
            if (SquadId == 0 || t == null || Modding.ModContent.SquadFriendlyFireEnabled) return false;
            var p = t.isPlayer ? Local : t.GetComponent<NetPlayer>();
            return p != null && p != this && NetSquad.Same(this, p);
        }

        void ApplyName()
        {
            target.displayName = TaggedName;
            name = $"NetPlayer {OwnerClientId} ({target.displayName})";
        }

        // ---- Scene, jump effects and pools -----------------------------------------------------------------------

        void OnSceneLoaded(Scene scene, LoadSceneMode mode) => FindLevel();

        void OnJumpFx(bool viaGate, Vector3 at, Quaternion facing) => JumpFxUpRpc(viaGate, at, facing);
        /// <summary>An NPC went through this orbit's gate (Traffic.GateFlash, the orbit's runner): the others here see the
        /// gate's jump as they see a player's (JumpFxRpc), under the same rate limit.</summary>
        public static void AnnounceGateJump(Vector3 gate)
        {
            if (Local != null && Local.IsSpawned) Local.JumpFxUpRpc(true, gate, Quaternion.identity);
        }
        void OnCharge() => ChargeUpRpc();

        /// <summary>The owner's jump effect, through the server (only the owner announces it; finite, a few a minute: a flood
        /// of khador_jump effects would bog the others' games down).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void JumpFxUpRpc(bool viaGate, Vector3 at, Quaternion facing, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (!NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Fx)) return;
            if (!NetGuard.Position(at) || !NetGuard.Rotation(facing)) { NetRateLimit.Reject(OwnerClientId, "a jump effect"); return; }
            JumpFxRpc(viaGate, at, facing);
        }

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
        void ChargeUpRpc(RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            if (NetRateLimit.Allow(OwnerClientId, NetRateLimit.Kind.Fx)) ChargeRpc();
        }

        /// <summary>This player's jump effect, where they are shown: the jumpgate's jump animation and sound 31, or the
        /// khador_jump fx and sound 32 (SystemJump: their ship vanishes 1000 / 1700 ms in, `visible`).</summary>
        [Rpc(SendTo.NotOwner, InvokePermission = RpcInvokePermission.Server)]
        void JumpFxRpc(bool viaGate, Vector3 at, Quaternion facing)
        {
            if (!SharesOrbit) return;
            var assets = StarMapAssets.Load();
            if (viaGate)
            {
                var gate = Local != null && Local.level != null ? Local.level.Jumpgate : null;
                float len = SystemJump.PlayGateJump(gate);
                if (len > 0f) { jumpedGate = gate; gateResetMs = len; }
                if (assets != null && assets.jumpgate != null && assets.jumpgate.Length > 0)
                    Sfx.PlayAt(assets.jumpgate[Random.Range(0, assets.jumpgate.Length)], gate != null ? gate.transform.position : at);
                return;
            }
            var fx = SystemJump.SpawnKhadorFx(assets, at, facing, out float lengthMs);
            if (fx != null) Destroy(fx, lengthMs / 1000f + 0.5f);
            if (assets != null) Sfx.PlayAt(assets.khadorDrive, at);
        }

        /// <summary>This player's Khador Drive charging (sound 33), where they are shown.</summary>
        [Rpc(SendTo.NotOwner, InvokePermission = RpcInvokePermission.Server)]
        void ChargeRpc()
        {
            var assets = StarMapAssets.Load();
            if (SharesOrbit && assets != null) Sfx.PlayAt(assets.jumpgateCharge, transform.position);
        }

        void WritePools(float s, float a)
        {
            look.shield = WireQuant.Fraction(s);
            look.armor = WireQuant.Fraction(a);
        }

        void FindLevel()
        {
            level = FindAnyObjectByType<SpaceLevel>();
            dock = level == null ? FindAnyObjectByType<StationLevel>() : null;
            TryPendingForceLaunch();
            localShip = null;
            ownSparks = null;   // went with the last level's ship
            sender?.Unhook();   // the last level's guns
        }

        // ---- Update: the owner writes, the others show -----------------------------------------------------------

        // Remake (CPU): the owner's loadout texts are built again only when their inputs change (Update), not every frame.
        GoF2Remake.Data.Hangar.EquipmentWatch loadoutWatch;
        string sentRoute;
        float nextBuildCheck, loadoutSpawnedAt = -1f;

        void Update()
        {
            if (!IsSpawned) return;
            if (IsServer && NetProfiles.IdentityPending(OwnerClientId) && Where != Place.None)
            {
                NetGame.Kick(OwnerClientId, "Complete your permanent pilot identity before entering the world.");
                return;
            }
            if (IsServer)
            {
                CheckReportedCollisionMode();
                ValidateDeathRespawnArrival();
                int dock = InHangar ? Station : -1;
                if (dock >= 0 && dock != lastFactionDock) NetFactions.RecordDock(OwnerClientId, dock);
                lastFactionDock = dock;
                if (tollStation.Value >= 0 && Station != tollStation.Value) tollStation.Value = -1;
            }
            TryPendingForceLaunch();
            if (IsServer && gunnerOf.Value != NetGunner.None) CheckGunnerSeat();
            if (!IsOwner)
            {
                if (target != null)
                {
                    target.mobilePlatform = mobilePlatform.Value;
                    target.mobileTouchControls = mobileTouchControls.Value;
                }
                if (joinNoticePending && pilot.Value.Length > 0 && Time.unscaledTime - spawnedAt > JoinNoticeSeconds)
                {
                    joinNoticePending = false;
                    bool recentLeave = lastLeft.TryGetValue(DisplayName, out float left) && Time.unscaledTime - left <= QuietRejoinSeconds;
                    bool leaveWasAnnounced = lastLeaveNotice.TryGetValue(DisplayName, out float told) && told >= left;
                    joinAnnounced = !recentLeave || leaveWasAnnounced;
                    if (joinAnnounced)
                        NetChat.Notice(NetChat.JoinedText(DisplayName));
                }
                if (jumpedGate != null && (gateResetMs -= Time.deltaTime * 1000f) <= 0f) { SystemJump.ResetGate(jumpedGate); jumpedGate = null; }
                bool show = SharesOrbit && visible.Value && smoothing.Has;
                // Their ship vanished after its death tumble: the explosion (PlayerEgo::explode, PlayerHealth at 3000 ms).
                if (shown && !show && SharesOrbit && Hull <= 0f) Explosion.Spawn(transform.position, Database.Shared.Ship(ShipIndex)?.explosionScale ?? 1f);
                if (show != shown) SetShown(show);
                if (InSpace && Hull <= 0f) NetAggression.Forget(OwnerClientId);   // destroyed: no longer this player's enemy
                ApplyEquipment(shown);   // the emergency bubble, the sentry copies (NetPlayerEquipment)
                if (!shown) return;
                smoothing.Apply(transform, poseRotation);
                ApplyLook(Time.deltaTime * 1000f);
                if (target != null)
                {
                    target.hp = Hull * target.maxHp;   // 0 = destroyed: no marker, no lock, no NPC after it
                    target.netShield = Shield;          // their marker's shield bar and armor over the hull (CombatView)
                    target.netArmor = Armor;
                    bool mate = NetSquad.Same(this, Local);   // squadmates: green, out of each other's line of fire
                    target.friendToPlayer = mate;
                    target.playerProof = PlayerDamageProtected(mate, PvpWith(this), Modding.ModContent.SquadFriendlyFireEnabled);
                    // An enemy after attacking this player, until one of them is destroyed (NetAggression): a red marker, the
                    // turrets and sentries fire at them (only where players may fight).
                    target.hostileToPlayer = !mate && PvpWith(this) &&
                ((Local != null && Local.IsPirate != IsPirate) || NetAggression.IsHostile(OwnerClientId) || HostileToFriendlyRace(this));
                }
                mirror?.Update(Time.deltaTime * 1000f);
                return;
            }
            ReportCollisionModeIfNeeded();
            bool isMobile = Application.isMobilePlatform;
            var inputKind = InputMode.Current;
            bool mobilePolicy = SmepAiRules.UsesMobileTargetPolicy(isMobile, inputKind);
            bool usesTouch = isMobile && inputKind == InputKind.Touch;
            if (mobilePlatform.Value != mobilePolicy) mobilePlatform.Value = mobilePolicy;
            if (mobileTouchControls.Value != usesTouch) mobileTouchControls.Value = usesTouch;
            if (target != null)
            {
                target.mobilePlatform = mobilePolicy;
                target.mobileTouchControls = usesTouch;
            }
            NetProfileClient.Tick();   // the server profile's periodic upload
            WriteEquipment();   // max hull, emergency clock, sentries (NetPlayerEquipment)
            NetDistress.Tick(this);
            NetFollow.Tick(this);
            NetGunner.Tick(this, level);
            NetLead.Tick(this);   // a squad's travel leader: follow them, dock and launch with them
            if (distress.Value != NetDistress.Active) distress.Value = NetDistress.Active;
            if (ship.Value != Session.ShipIndex) ship.Value = Session.ShipIndex;   // bought another
            // SpaceLevel builds the actual mounted/integrated cloak on launch. No per-frame equipment search.
            bool hasGenerator = level != null && level.Cloak != null;
            if (fittedStealthGenerator.Value != hasGenerator) fittedStealthGenerator.Value = hasGenerator;
            if (standing0.Value != Session.Standing[0]) standing0.Value = Session.Standing[0];
            if (standing1.Value != Session.Standing[1]) standing1.Value = Session.Standing[1];
            int sig = Standing.SignatureRace;
            if (signature.Value != sig) signature.Value = sig;
            if (NetModRaceStandings.Changed(out var factionStandings) && factionStandings != modRaceStanding.Value)
                modRaceStanding.Value = factionStandings;
            if (empShockMs > 0f) empShockMs -= Time.deltaTime * 1000f;
            bool shock = empShockMs > 0f;
            look.empShock = shock;
            bool vis = level == null || level.Player == null || level.Player.visualModel == null || level.Player.visualModel.gameObject.activeSelf;
            if (visible.Value != vis) visible.Value = vis;
            var jump = level != null ? level.SystemJump : null;
            if (jump != hookedJump)
            {
                if (hookedJump != null) { hookedJump.JumpFxStarted -= OnJumpFx; hookedJump.ChargeStarted -= OnCharge; }
                hookedJump = jump;
                if (jump != null) { jump.JumpFxStarted += OnJumpFx; jump.ChargeStarted += OnCharge; }
            }
            // Where the local player is: the scene they are in. Modified (review of #168): docked EVERSPACE 2's way the flight
            // level stays loaded under the station (SpaceLevel.DockedInOrbit): docked at that station, not in space.
            bool docked = level != null && level.DockedInOrbit;
            Place now = docked ? Place.Hangar : level != null ? Place.Space : dock != null ? (dock.PlayerDeparting ? Place.Departing : Place.Hangar) : Place.None;
            int at = docked ? Session.StationIndex : level != null && level.Layout != null ? level.NetOrbitId : dock != null && dock.Layout != null ? dock.Layout.stationIndex : -1;
            if (place.Value != (byte)now) place.Value = (byte)now;
            if (now != Place.Space) PoseSend.sent = false;   // back in space: the first pose goes at once
            if (station.Value != at) station.Value = at;
            bool runs = level != null && level.NetAuthority;
            if (authority.Value != runs) authority.Value = runs;
            var run = level != null && level.FreelanceOrbit != null && level.FreelanceOrbit.Running && Freelance.Active ? level.FreelanceOrbit : null;
            long mission = run != null ? Freelance.Mission.netId : 0;
            if (missionRun.Value != mission) missionRun.Value = mission;
            if (loadoutSpawnedAt != spawnedAt)   // spawned (again): the variables start empty, so send everything anew
            {
                loadoutSpawnedAt = spawnedAt;
                loadoutWatch = new GoF2Remake.Data.Hangar.EquipmentWatch();
                sentRoute = null;
                nextBuildCheck = 0f;
            }
            if (run != null)
            {
                string route = run.RouteText;   // a kept string, assigned anew when the route changes
                if (!ReferenceEquals(route, sentRoute))
                {
                    sentRoute = route;
                    if (missionRoute.Value.ToString() != route) missionRoute.Value = route;
                }
                if (Mathf.Abs(missionClock.Value - run.ClockMs) > 500f) missionClock.Value = run.ClockMs;
                int score = run.PlayerKills << 16 | run.OtherKills;
                if (missionScore.Value != score) missionScore.Value = score;
            }
            long held = Freelance.Active ? Freelance.Mission.netId : 0;
            if (missionHeld.Value != held) missionHeld.Value = held;
            if (loadoutWatch.Changed(NetGame.Db, Session.Equipment))   // everything TurretItems / PackWeapons read (Hangar.MountOrder)
            {
                var turretNow = PackTurrets(PlayerTurret.TurretItems(NetGame.Db, Session.Equipment));   // also changed in the hangar
                if (turretItem.Value != turretNow) turretItem.Value = turretNow;
                string weaponsNow = PackWeapons(NetGame.Db, Session.Equipment);   // also changed in the hangar
                if (weapons.Value.ToString() != weaponsNow) weapons.Value = weaponsNow;
            }
            // shortcut: the build text (Session.ShipBuilds, the mods' kits) is checked 4 times a second, so a Customize change
            // reaches the others up to 250 ms later; key it on its inputs (ModShipKits) if that ever shows.
            if (Time.unscaledTime >= nextBuildCheck)
            {
                nextBuildCheck = Time.unscaledTime + 0.25f;
                string buildNow = LocalBuildText();   // the hangar's Customize ship
                if (build.Value.ToString() != buildNow) build.Value = buildNow;
            }
            bool runsHangar = dock != null && NetHangar.Running;
            if (hangarRun.Value != runsHangar) hangarRun.Value = runsHangar;
            bool flew = docked || (dock != null && dock.ArrivedFlying);
            if (arrivedFlying.Value != flew) arrivedFlying.Value = flew;
            var mining = level != null ? level.Mining : null;
            int drilling = mining != null && mining.State == Mining.Phase.Mining && NetOrbit.Current != null ? NetOrbit.Current.IndexOf(mining.Target) : -1;
            if (miningAsteroid.Value != drilling) miningAsteroid.Value = drilling;
            bool onRock = mining != null && (mining.State == Mining.Phase.Landing || mining.State == Mining.Phase.Docked || mining.State == Mining.Phase.Mining);
            int landed = onRock && NetOrbit.Current != null ? NetOrbit.Current.IndexOf(mining.Target) : -1;
            if (landedAsteroid.Value != landed) landedAsteroid.Value = landed;
            bool siege = level != null && level.Siege != null && level.Siege.Running && level.Siege.Active;
            if (siegeRun.Value != siege) siegeRun.Value = siege;
            int carried = held != 0 ? NetMissions.PackCargo() : 0;
            if (missionCargo.Value != carried) missionCargo.Value = carried;
            int spoof = CargoSpoof.ChanceOf(NetGame.Db, Session.Equipment);
            if (spoofChance.Value != spoof) spoofChance.Value = spoof;
            long holdShown = CargoSpoof.ShownPacked(Session.Cargo, spoof, System.HashCode.Combine(OwnerClientId, Station));
            if (shownCargo.Value != holdShown) shownCargo.Value = holdShown;
            // Testing (development builds): -mpdock / -mpaccept (NetGame).
            if (NetGame.TestDock && !testDocked && level != null && level.LaunchCameraOver && Time.timeSinceLevelLoad > 8f) { testDocked = true; level.Dock(true); }
            if (NetGame.TestLaunch > 0f && !testLaunched && dock != null && now == Place.Hangar && Time.timeSinceLevelLoad > NetGame.TestLaunch) { testLaunched = true; dock.Launch(); }
            if (NetGame.TestAccept && now == Place.Hangar && NetSquad.Invites.Count > 0) NetSquad.Accept(NetSquad.Invites[NetSquad.Invites.Count - 1]);
            if (NetGame.TestGunner && !testGunner && now == Place.Hangar && Time.timeSinceLevelLoad > 5f)
                foreach (var mate in NetSquad.Members())
                    if (mate != this && mate.InHangar && mate.Station == Station) { testGunner = true; NetChat.Notice(NetGunner.Toggle(mate) ?? "gunner seat asked"); break; }
            if (level == null)
            {
                if (constructionDockProject.Value != -1) constructionDockProject.Value = -1;
                if (atObject.Value) atObject.Value = false;
                // Docked: repaired (the pools' presence stays as last seen in space).
                if (dock != null) { look.hull = WireQuant.Fraction(1f); WritePools(Shield < 0f ? -1f : 1f, Armor < 0f ? -1f : 1f); }
                return;
            }
            if (localShip == null)
            {
                if (level.Player == null) return;
                localShip = level.Player.transform;
            }
            if (level.Weapons != null)
            {
                sender?.Hook(level.Weapons.Guns);
                level.Weapons.RegisterDeviceHit = RegisterDeviceHit;
            }
            foreach (var t in level.Turrets) if (t != null && t.Gun != null) sender?.Hook(new[] { t.Gun });
            foreach (var sentry in SentryGun.All) if (sentry != null && sentry.Gun != null) sender?.Hook(new[] { sentry.Gun });
            if (atObject.Value != ObjectDocking.PlayerDocked) atObject.Value = ObjectDocking.PlayerDocked;
            int constructionProject = ConstructionDockProject;
            if (constructionDockProject.Value != constructionProject) constructionDockProject.Value = constructionProject;
            transform.SetPositionAndRotation(localShip.position, localShip.rotation);
            posePosition = localShip.position;
            poseRotation = localShip.rotation;
            hasPose = true;
            var hp = level.Health != null && level.Health.Target != null ? level.Health.Target.hitpoints : null;
            float h = level.Health != null && level.Health.Target != null ? level.Health.Target.HullFraction : 1f;
            bool fatalHull = h == 0f && look.hull > 0 && NetState.Instance?.ProfilesOn == true && !NetArenaClient.InMatch;
            if (fatalHull && Modding.ModPvpPiracy.Enabled) NetProfileClient.UploadForStationStorage();
            look.hull = WireQuant.Fraction(h);
            if (fatalHull)
            {
                if (IsServer) NetState.Instance?.ObserveFatalHull(this);
                else FatalHullRpc(Station);
            }
            // The look the others see: the engine glow (off while mining, docking at an object, cloaked, dead), boost, cloak.
            var ownAsm = level.Player.visualModel != null ? level.Player.visualModel.GetComponent<AssembledObject>() : null;
            var glowPart = ownAsm != null && ownAsm.playerVariantParts != null && ownAsm.playerVariantParts.Length > 0 ? ownAsm.playerVariantParts[0] : null;
            // (also off in free flight with no forward thrust: FlightModel.EnginesOff)
            bool glowOn = (glowPart == null || glowPart.activeInHierarchy) && (level.Health == null || !level.Health.Dead)
                          && (level.Player.Model == null || !level.Player.Model.EnginesOff);
            if (level.Health != null && level.Health.Dead) NetAggression.Clear();   // a respawn starts clean
            look.engine = glowOn;
            float b = level.Player.Model != null ? level.Player.Model.BoostVisualPercent : 0f;
            // 0 exactly when the boost ends (the others read > 0 as boosting: Target.boosting shakes off missiles); in steps of
            // 1/16, so a boost ramp is a few sends, not one a frame.
            look.boost = b <= 0f ? (byte)0 : (byte)Mathf.Clamp(Mathf.CeilToInt(b * 16f) * 16 - 1, 15, 255);
            float c = level.Cloak != null && level.Cloak.Rules != null ? level.Cloak.Rules.Percentage : 0f;
            // In steps of 5 % (off the radar from 25 %), 0 exactly when it is off.
            look.cloak = c <= 0f ? (byte)0 : (byte)Mathf.Clamp(Mathf.CeilToInt(c / 5f) * 5, 5, 100);
            look.phase = level.Cloak != null && level.Cloak.Phasing;
            // The EMP lightning on the own ship too.
            if (shock && ownSparks == null) ownSparks = new EmpSparks(localShip);
            ownSparks?.SetEmitting(shock);
            WritePools(hp != null && hp.maxShield > 0 ? hp.shield / hp.maxShield : -1f, hp != null && hp.maxArmor > 0 ? (float)hp.armor / hp.maxArmor : -1f);
            NetPoses.Tick(this);   // this game's poses (its ship, its orbit's NPCs and crates), as they are due
        }
    }
}
