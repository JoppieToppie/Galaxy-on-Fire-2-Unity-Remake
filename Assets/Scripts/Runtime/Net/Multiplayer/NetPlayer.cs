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
        readonly NetworkVariable<FixedString128Bytes> pilot = new NetworkVariable<FixedString128Bytes>(default, Read, Write);
        readonly NetworkVariable<int> station = new NetworkVariable<int>(-1, Read, Write);
        readonly NetworkVariable<byte> place = new NetworkVariable<byte>((byte)Place.None, Read, Write);
        readonly NetworkVariable<bool> authority = new NetworkVariable<bool>(false, Read, Write);   // its game built / runs its orbit's traffic
        readonly NetworkVariable<int> runsOrbit = new NetworkVariable<int>(-1);   // the server's: the orbit it runs (NetState.UpdateOrbitRunners)
        readonly NetworkVariable<bool> runsOrbitActive = new NetworkVariable<bool>(false);   // separate: -1 is also a valid Void orbit id
        readonly NetworkVariable<int> squad = new NetworkVariable<int>(0);   // the host's (NetSquad), 0 = none
        readonly NetworkVariable<bool> observer = new NetworkVariable<bool>(false);   // the server's: another device controls the profile
        readonly NetworkVariable<FixedString32Bytes> factionTag = new NetworkVariable<FixedString32Bytes>();   // the server's: NetFactions, "" = none
        readonly NetworkVariable<int> factionHome = new NetworkVariable<int>(-1);   // the server's: the faction's home station, -1 = none
        readonly NetworkVariable<int> tollStation = new NetworkVariable<int>(-1, Read, Write);   // NetFactionsClient.TollStation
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
        readonly NetworkVariable<bool> atObject = new NetworkVariable<bool>(false, Read, Write);   // docked at an object (ObjectDocking)
        readonly NetworkVariable<int> turretItem = new NetworkVariable<int>(-1, Read, Write);   // the mounted turrets (PackTurrets)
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

        public override void OnNetworkSpawn()
        {
            DontDestroyOnLoad(gameObject);
            All.Add(this);
            name = $"NetPlayer {OwnerClientId}";
            if (IsServer) collisionModeReportDeadline = Time.unscaledTime + CollisionModeReportGrace;
            if (IsServer) ship.OnValueChanged += (old, _) => PreviousShip = old;
            if (IsServer) SetStaffRole(NetModeration.RoleOfClient(OwnerClientId));   // signed in before the ship spawned
            if (IsServer) NetNews.SendAll(OwnerClientId);   // the sector's recent news for their ticker
            NetPoses.Register(this);
            if (IsOwner)
            {
                Local = this;
                spawnedAt = Time.unscaledTime;
                ship.Value = Session.ShipIndex;
                pilot.Value = NetGame.Clean(NetGame.PlayerName);
                NetModRaceStandings.Resend();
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
            turretItem.OnValueChanged += (_, _) => BuildTurret();
            weapons.OnValueChanged += (_, _) => BuildTurret();
            build.OnValueChanged += (_, _) => BuildModel(ship.Value);

            target = gameObject.AddComponent<Target>();
            target.isShip = true;
            target.netShipIndex = ship.Value;
            target.netCargo = ShownList(shownCargo.Value);
            target.netPilot = true;
            target.customDeath = true;
            target.maxHp = 100f;
            // This player's weapons hitting them count toward them being this player's enemy too (NetAggression, both ways); an NPC's shot
            // relayed by this orbit's authority isn't.
            target.RemoteDamage = (amount, hitVector, byNpc, shieldFactor) => { if (!byNpc) NetAggression.Hit(OwnerClientId, amount); HitUpRpc(amount, hitVector, byNpc, shieldFactor, -1, 0, 0); };
            target.RemoteHit = (amount, hitVector, byNpc, shieldFactor, weaponItem, sourceObjectId, shotId) =>
            { if (!byNpc) NetAggression.Hit(OwnerClientId, amount); HitUpRpc(amount, hitVector, byNpc, shieldFactor, weaponItem, sourceObjectId, shotId); };
            target.RemoteEmp = emp => { NetAggression.Hit(OwnerClientId, emp); EmpUpRpc(emp); };
            target.RemoteHeal = points => HealUpRpc(points);   // a squadmate's repair beam (NetPlayerEquipment)
            ApplyName();
            pilot.OnValueChanged += (_, _) => ApplyName();
            factionTag.OnValueChanged += (_, _) => ApplyName();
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
            // Host: a player going (disconnected: Netcode despawns the player object before OnClientDisconnectCallback) hands
            // what they carried for the squad's mission to a squadmate (not when the whole session closes).
            if (IsServer && !IsOwner && NetState.Instance != null && !NetworkManager.ShutdownInProgress) NetState.Instance.HandOverMission(this);
            All.Remove(this);
            NetPoses.Unregister(this);
            if (!IsOwner) NetPoses.Forget(OwnerClientId);
            if (Local == this) Local = null;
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
            other != null && ((NetState.Instance != null && NetState.Instance.FreePvp) || NetState.FreeForAll || NetArena.IsArenaOrbit(other.Station)
                              || (Local != null && NetFactionsClient.SiegePvp(other.Station, Local.FactionTag, other.FactionTag)));   // a faction siege

        /// <summary>This player's shots pass through their squadmates (the local player's ship included).</summary>
        bool ThroughSquad(Target t)
        {
            if (SquadId == 0 || t == null) return false;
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
            if (IsServer) CheckReportedCollisionMode();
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
                    joinAnnounced = true;
                    // Back within QuietRejoinSeconds of leaving (a dropped connection, a relog): no notice.
                    if (!lastLeft.TryGetValue(DisplayName, out float left) || Time.unscaledTime - left > QuietRejoinSeconds)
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
                    target.playerProof = mate || !PvpWith(this);   // free roam: no player hurts another (NetArena)
                    // An enemy after attacking this player, until one of them is destroyed (NetAggression): a red marker, the
                    // turrets and sentries fire at them (only where players may fight).
                    target.hostileToPlayer = !mate && PvpWith(this) && NetAggression.IsHostile(OwnerClientId);
                }
                mirror?.Update(Time.deltaTime * 1000f);
                return;
            }
            ReportCollisionModeIfNeeded();
            bool isMobile = Application.isMobilePlatform;
            bool usesTouch = isMobile && InputMode.Current == InputKind.Touch;
            if (mobilePlatform.Value != isMobile) mobilePlatform.Value = isMobile;
            if (mobileTouchControls.Value != usesTouch) mobileTouchControls.Value = usesTouch;
            if (target != null)
            {
                target.mobilePlatform = isMobile;
                target.mobileTouchControls = usesTouch;
            }
            NetProfileClient.Tick();   // the server profile's periodic upload
            WriteEquipment();   // max hull, emergency clock, sentries (NetPlayerEquipment)
            if (tollStation.Value != NetFactionsClient.TollStation) tollStation.Value = NetFactionsClient.TollStation;
            NetDistress.Tick(this);
            NetFollow.Tick(this);
            NetGunner.Tick(this, level);
            NetLead.Tick(this);   // a squad's travel leader: follow them, dock and launch with them
            if (distress.Value != NetDistress.Active) distress.Value = NetDistress.Active;
            if (ship.Value != Session.ShipIndex) ship.Value = Session.ShipIndex;   // bought another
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
                int turretNow = PackTurrets(PlayerTurret.TurretItems(NetGame.Db, Session.Equipment));   // also changed in the hangar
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
            bool flew = dock != null && dock.ArrivedFlying;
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
            long holdShown = CargoSpoof.ShownPacked(Session.Cargo, spoof);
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
                // Docked: repaired (the pools' presence stays as last seen in space).
                if (dock != null) { look.hull = WireQuant.Fraction(1f); WritePools(Shield < 0f ? -1f : 1f, Armor < 0f ? -1f : 1f); }
                return;
            }
            if (localShip == null)
            {
                if (level.Player == null) return;
                localShip = level.Player.transform;
            }
            if (level.Weapons != null) sender?.Hook(level.Weapons.Guns);
            foreach (var t in level.Turrets) if (t != null && t.Gun != null) sender?.Hook(new[] { t.Gun });
            foreach (var sentry in SentryGun.All) if (sentry != null && sentry.Gun != null) sender?.Hook(new[] { sentry.Gun });
            if (atObject.Value != ObjectDocking.PlayerDocked) atObject.Value = ObjectDocking.PlayerDocked;
            transform.SetPositionAndRotation(localShip.position, localShip.rotation);
            posePosition = localShip.position;
            poseRotation = localShip.rotation;
            hasPose = true;
            var hp = level.Health != null && level.Health.Target != null ? level.Health.Target.hitpoints : null;
            float h = level.Health != null && level.Health.Target != null ? level.Health.Target.HullFraction : 1f;
            look.hull = WireQuant.Fraction(h);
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
