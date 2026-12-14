// NetOrbit.cs
// Multiplayer: the local player's Space level in the shared world (SpaceLevel adds it while a session runs).
//   Asteroids: the field is built from the orbit's seed (SpaceLevel.SpawnNetworkAsteroids), the same for every player
//     there; on arrival the ones already destroyed this session are removed (NetState's list), and a destruction here
//     (shot, mined, rammed) or elsewhere in this orbit reaches everyone (by index in the field). An Ore Mining mission's
//     remote site (FreelanceOrbit.SiteAsteroids, built from the mission's seed in every game of its squad) has a field of
//     its own, indexed from its MiningSite.IndexBase so its indices never clash with the orbit's field (other players here
//     don't have it and ignore them).
//   The orbit authority (the first player in an empty orbit, SpaceLevel.NetAuthority: only then is new traffic built) runs
//   the orbit's NPC traffic and shows it to the
//     others: one NetProxy per living ship (by its index in Traffic.Ships) and one NetCrate per crate, spawned for it by
//     the host and owned by this player; despawned when the ship is gone or the crate taken / expired. The server says who
//     runs each orbit (NetState.UpdateOrbitRunners, NetPlayer.RunsOrbit): of two players who built its traffic at once one
//     stands down, and when the runner leaves the server picks the next player there and hands them every object it ran
//     (NetState.HandOver: ships, fixed objects, turrets, capital ships and their parts, mission ships, junk, wrecks,
//     crates); the new runner rebuilds each from its description and status where its copy is, with the copy's speed
//     (AdoptHandedOver: Traffic.Adopt with the whole spec, hull, cargo, waypoint, EMP, sleep), a capital ship's parts made
//     with it bound to the old parts' proxies, a wreck or a dying ship kept as it is, a crate's copy made its real crate
//     (NetCrate), and drives the same proxies on (NetProxy.Bind), so the others see no change.
//   A freelance mission's orbit (FreelanceOrbit) is this player's own NPCs whether or not they run the orbit: its ships and
//     junk are shown to everyone here the same way (never taken over), and they spawn out of the others' view
//     (OutOfSight).

using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public sealed class NetOrbit : MonoBehaviour, World.ISharedOrbit
    {
        const float ScanSeconds = 0.25f;
        /// <summary>Proxy ids from here on are a freelance mission's space junk (FreelanceOrbit.Junk), below it ships.</summary>
        public const int JunkBase = 100000;
        const float SightCos = 0.42f, SightRange = 60000f * OrbitLayout.MetersPerUnit, NearRange = 1500f * OrbitLayout.MetersPerUnit;

        /// <summary>The local player's orbit, null outside a multiplayer Space level.</summary>
        public static NetOrbit Current { get; private set; }

        SpaceLevel level;
        bool localFreight;
        bool npcActivityAtEntry;
        internal static NetOrbit LocalFreightOrbit { get; private set; }
        readonly Dictionary<int, Target> asteroids = new Dictionary<int, Target>();
        readonly Dictionary<Target, int> asteroidIndex = new Dictionary<Target, int>();
        readonly HashSet<int> requestedShips = new HashSet<int>();
        readonly Dictionary<NpcShip, NetProxy> proxies = new Dictionary<NpcShip, NetProxy>();
        readonly Dictionary<int, Crate> crates = new Dictionary<int, Crate>();
        readonly Dictionary<Crate, NetCrate> netCrates = new Dictionary<Crate, NetCrate>();
        readonly Dictionary<Crate, int> crateIds = new Dictionary<Crate, int>();
        readonly HashSet<int> requestedJunk = new HashSet<int>();
        readonly Dictionary<Target, NetProxy> junkProxies = new Dictionary<Target, NetProxy>();
        readonly Dictionary<Target, float> junkDeadSince = new Dictionary<Target, float>();
        int nextCrateId;
        bool applyingRemote, requestedList;
        float scanTimer;
        NetOrbitWorld world;   // a world event's battle here (NetWorld)

        public int Station => level != null && level.Layout != null ? level.NetOrbitId : -1;   // an arena: the match's own id
        /// <summary>The orbit's system race (a remote kill's standing, Standing.ApplyKill).</summary>
        public int SystemRace => level != null && level.Traffic != null ? level.Traffic.SystemRace : -1;
        bool Authority => level != null && (localFreight || level.NetAuthority);

        /// <summary>NetProxy: a mission ship's role in this player's freelance mission (FreelanceOrbit.RoleFlags).</summary>
        public int MissionRole(NpcShip ship) => level != null && level.FreelanceOrbit != null ? level.FreelanceOrbit.RoleFlags(ship) : 0;

        /// <summary>Another player's game still runs 'client's ships here (they are in this orbit).</summary>
        public static bool InOrbit(ulong client, int station)
        {
            var p = NetSquad.Find(client);
            return p != null && p.InSpace && p.Station == station;
        }

        internal void SetupLocalFreight(SpaceLevel spaceLevel)
        {
            level = spaceLevel;
            npcActivityAtEntry = Settings.NpcActivityEnabled;
            localFreight = true;
            LocalFreightOrbit = this;
            if (Settings.NpcActivityEnabled) AddField(level.Asteroids, 0);
        }

        public void Setup(SpaceLevel spaceLevel)
        {
            level = spaceLevel;
            npcActivityAtEntry = Settings.NpcActivityEnabled;
            Current = this;
            AddField(level.Asteroids, 0);
            var mission = level.FreelanceOrbit;
            if (mission != null && mission.SiteAsteroids != null) AddField(mission.SiteAsteroids, mission.SiteIndexBase);
        }

        /// <summary>A field's asteroids by their place in it, from 'baseIndex' (the same in every game that builds it).</summary>
        void AddField(Transform field, int baseIndex)
        {
            if (field == null || baseIndex < 0) return;
            int index = baseIndex;
            foreach (Transform t in field)
            {
                var target = t.GetComponent<Target>();
                int i = index++;
                asteroids[i] = target;
                if (target == null) continue;
                asteroidIndex[target] = i;
                target.Died += _ => OnLocalAsteroidDied(i);
            }
        }

        Target AsteroidAt(int index) => asteroids.TryGetValue(index, out var t) ? t : null;

        void OnDestroy()
        {
            if (localFreight)
            {
                if (LocalFreightOrbit == this) LocalFreightOrbit = null;
                if (watchedTraffic != null) watchedTraffic.ShipDied -= OnLocalFreightDeath;
                return;
            }
            foreach (var state in npcMiningEffects.Values)
                if (state.effect != null) Destroy(state.effect.gameObject);
            npcMiningEffects.Clear();
            if (Current == this) Current = null;
            ClearNpcHooks();
            if (watchedTraffic != null) watchedTraffic.ShipDied -= OnShipDied;
        }

        // ---- the raid news (NetNews) -------------------------------------------------------------------------

        Traffic watchedTraffic;
        readonly HashSet<ulong> raidKillers = new HashSet<ulong>();
        int raidKills, raidRace = -1;

        /// <summary>The orbit's traffic (made after Setup, or anew on a takeover): its deaths watched.</summary>
        void WatchTraffic()
        {
            var t = level != null ? level.Traffic : null;
            if (t == watchedTraffic) return;
            if (watchedTraffic != null) watchedTraffic.ShipDied -= OnShipDied;
            watchedTraffic = t;
            if (t != null) t.ShipDied += OnShipDied;
        }

        /// <summary>A raider went down: who downed it (this player, or another one: Target.remoteKiller). Once none of the
        /// orbit's raiders is left, the authority reports the raid's defenders to the server for the news.</summary>
        void OnShipDied(NpcShip ship, bool byPlayer)
        {
            if (Authority && ship != null && ship.Spec.eventTag == GarrisonTag)
            {
                // A garrison fighter: the server's count goes down (it comes back after its cooldown, NetFactions).
                garrisonHoldUntil = Time.unscaledTime + GarrisonHoldSeconds;
                if (NetState.Instance != null && NetState.Instance.IsSpawned) NetState.Instance.GarrisonKillRpc(Station);
                return;
            }
            if (Authority && ship != null && ship.Spec.eventTag == SiegeDefenderTag)
            {
                // A siege's free defender: back after its cooldown (this game's own count, nothing to report).
                defenderBack.Add(Time.unscaledTime + NetFactions.SiegeDefenderRespawnSeconds);
                return;
            }
            if (!Authority || ship == null || ship.Spec.group != NpcGroup.Raider || watchedTraffic == null) return;
            bool credited = false;
            if (byPlayer && NetPlayer.Local != null) { raidKillers.Add(NetPlayer.Local.OwnerClientId); credited = true; }
            else if (ship.Target.killedByRemote && ship.Target.remoteKiller != ulong.MaxValue) { raidKillers.Add(ship.Target.remoteKiller); credited = true; }
            if (credited) { raidKills++; raidRace = ship.Race; }
            if (watchedTraffic.Ships.Exists(s => s != ship && s.Spec.group == NpcGroup.Raider && !s.Gone && s.Target != null && s.Target.Alive)) return;
            if (raidKills >= NetNews.MinDefenseKills && NetState.Instance != null && NetState.Instance.IsSpawned)
                NetState.Instance.DefenseReportRpc(Station, raidRace, raidKills, new List<ulong>(raidKillers).ToArray());
            raidKills = 0;   // a new wave is a new raid
            raidKillers.Clear();
        }

        // ---- the NPCs and the other players (the authority's NpcShip hooks) --------------------------------------

        readonly List<Target> remotePlayers = new List<Target>();

        void UpdateNpcHooks()
        {
            remotePlayers.Clear();
            foreach (var p in NetPlayer.All)
                if (p != null && p.SharesOrbit && p.LocalTarget != null && p.LocalTarget.Alive) remotePlayers.Add(p.LocalTarget);
            // The other players' wingmen here: in the line of fire and attacked like their players.
            foreach (var w in NetProxy.Live)
                if (w != null && w.IsSpawned && w.IsWingman && w.Station == Station && w.LocalTarget != null && w.LocalTarget.Alive && w.LocalTarget.enabled && !w.IsOwner
                    && w.gameObject.activeInHierarchy)   // (as FindObjectsByType, which skipped inactive objects)
                    remotePlayers.Add(w.LocalTarget);
            // Their deployed sentries (copies here, NetPlayerEquipment): attacked like their players (a KIPlayer of the level,
            // Level::createSentryGuns), in the line of fire too; the hits go to the owner's sentry.
            foreach (var p in NetPlayer.All)
                if (p != null && p.SharesOrbit) p.SentriesTo(remotePlayers);
            NpcShip.RemotePlayers = remotePlayers;
            NpcShip.HostileToRemote = HostileToRemoteHook;
            NpcShip.HostileToLocalBySquad = HostileToLocalBySquadHook;
            NpcShip.TerritoryToLocal = TerritoryToLocalHook;
            NpcShip.RemoteDockedAtObject = RemoteDockedAtObjectHook;
        }

        // The hooks made once (a method group makes a new delegate at each assignment, every frame).
        static readonly System.Func<NpcShip, Target, bool> HostileToRemoteHook = HostileToRemote;
        static readonly System.Func<NpcShip, bool> HostileToLocalBySquadHook = HostileToLocalBySquad;
        static readonly System.Func<NpcShip, int> TerritoryToLocalHook = TerritoryToLocal;
        static readonly System.Func<Target, bool> RemoteDockedAtObjectHook = t => t != null && t.GetComponent<NetPlayer>() is NetPlayer p && p.DockedAtObject;

        static void ClearNpcHooks()
        {
            NpcShip.RemotePlayers = null;
            NpcShip.HostileToRemote = null;
            NpcShip.HostileToLocalBySquad = null;
            NpcShip.TerritoryToLocal = null;
            NpcShip.RemoteDockedAtObject = null;
        }

        /// <summary>An always-hostile race (pirates, the Void, Specters), a race their own standing makes an enemy, a ship their
        /// squad turned on, or one hostile to the local player (this orbit's authority) while they are in its squad.</summary>
        static bool HostileToRemote(NpcShip ship, Target t)
        {
            // Another player's sentry: hostile when the ship is hostile to that player.
            var sentryOwner = NetPlayer.SentryOwner(t);
            if (sentryOwner != null) return sentryOwner.LocalTarget != null && HostileToRemote(ship, sentryOwner.LocalTarget);
            var p = t != null ? t.GetComponent<NetPlayer>() : null;
            if (p == null)
            {
                // Another player's wingman: hostile when the ship is hostile to that player.
                var w = t != null ? t.GetComponent<NetProxy>() : null;
                var owner = w != null && w.IsWingman ? NetSquad.Find(w.Creator) : null;
                return owner != null && owner.LocalTarget != null && HostileToRemote(ship, owner.LocalTarget);
            }
            int r = ship.Race;
            if (p.IsPirate && !ship.IsWingman)
            {
                if (r != Standing.Pirate) return r >= 0;
                foreach (var id in ship.aggressors) if (NetSquad.SameClient(id, p)) return true;
                return ship.turnedEnemy && p == NetPlayer.Local;
            }
            if (ship.alwaysNeutral && !ship.turnedEnemy)
            {
                foreach (var id in ship.aggressors) if (NetSquad.SameClient(id, p)) return true;
                return false;
            }
            if (r == Standing.Pirate || r == Standing.Void || r == Standing.Specter) return true;
            // A faction's held station: its own race's fighters spare its members and attack other factions' pilots without the toll.
            int territory = Territory(ship, p.Station, p.FactionTag, p.TollStation);
            if (territory != 0) return territory < 0;
            if (Standing.IsEnemyWith(r, p.Standing0, p.Standing1, p.Signature, p.ModRaceStandings)) return true;   // their own standing toward the race
            foreach (var id in ship.aggressors) if (NetSquad.SameClient(id, p)) return true;
            return ship.Target != null && ship.Target.hostileToPlayer && NetSquad.Same(p, NetPlayer.Local);
        }

        /// <summary>NetFactions' station defence: a fighter of the held station's race (the system's), toward a pilot. A siege's
        /// garrison fighter: the attackers' enemy, the holders' friend, the others' as the system's fighters always are.</summary>
        static int Territory(NpcShip ship, int station, string tag, int tollAt)
        {
            var orbit = Current;
            if (orbit == null || orbit.level == null || orbit.level.Layout == null || ship.Race != (orbit.level.Traffic?.SystemRace ?? orbit.level.Layout.raceId)) return 0;
            if (ship.Spec.eventTag == GarrisonTag || ship.Spec.eventTag == SiegeDefenderTag) return NetFactionsClient.GarrisonRelation(station, tag);
            return NetFactionsClient.Relation(station, tag, tollAt);
        }

        // ---- a siege's garrison (NetFactions) ---------------------------------------------------------------

        /// <summary>SpawnSpec.eventTag of the garrison fighters (no event's batch tag reaches it; kept by a takeover's AdoptSpec,
        /// and like an event's ship never relaunched by the traffic).</summary>
        public const int GarrisonTag = 0x3FFFFFF0;
        /// <summary>SpawnSpec.eventTag of an armed siege's free station defenders (UpdateSiegeDefenders).</summary>
        public const int SiegeDefenderTag = 0x3FFFFFF1;
        readonly List<float> defenderBack = new List<float>();   // when each dead siege defender may be flown in again
        const float GarrisonHoldSeconds = 3f;   // after a death: the server's count catches up before more are flown in
        const int GarrisonSpawnPerTick = 4;
        float garrisonHoldUntil, garrisonTimer;

        /// <summary>The authority flies the besieged station's garrison: as many as the server counts alive (NetState.Sieges),
        /// swarming in front of the station; the siege over, they jump out.</summary>
        void UpdateGarrison()
        {
            if ((garrisonTimer -= Time.unscaledDeltaTime) > 0f) return;
            garrisonTimer = 1f;
            var traffic = level != null ? level.Traffic : null;
            if (!Authority || traffic == null || level.Layout == null) return;
            var siege = NetFactionsClient.SiegeAt(Station);
            UpdateSiegeDefenders(traffic, siege);
            int want = siege != null && siege.armed ? siege.garrisonAlive : 0;
            var alive = traffic.Ships.FindAll(x => x != null && x.Spec.eventTag == GarrisonTag && !x.Gone && x.Target != null && x.Target.Alive);
            if (want == 0)
            {
                foreach (var x in alive) x.JumpOut();
                return;
            }
            if (alive.Count >= want || Time.unscaledTime < garrisonHoldUntil) return;
            int lvl = Mathf.Clamp(siege.garrisonLevel, 1, NetFactions.MaxGarrisonLevel);
            int race = level.Layout.raceId;
            int count = Mathf.Min(want - alive.Count, GarrisonSpawnPerTick);
            for (int i = 0; i < count; i++)
            {
                int ship = lvl >= 3 ? NpcTables.StrongFighter(level.Database, race) : NpcTables.RandomFighter(race);
                traffic.SpawnShip(new SpawnSpec
                {
                    group = NpcGroup.Local, race = race, ship = ship, eventTag = GarrisonTag, noLoot = true,
                    position = new Vector3(Random.Range(-20000f, 20000f), Random.Range(-8000f, 8000f), Random.Range(15000f, 45000f)),
                    hitpoints = Mathf.RoundToInt(NpcTables.Hull(0, ship) * (1f + 0.5f * (lvl - 1))),
                    gunItem = NpcTables.GunItem(race), gunFactor = 1f + 0.25f * (lvl - 1),
                    name = string.Format(Localization.Extra("mpGarrisonName", "[{0}] Garrison"), siege.defender),
                });
            }
            traffic.ConnectPlayers();
        }

        /// <summary>An armed siege's orbit (waiting for both sides or fighting) gets the server's count of station defenders
        /// (NetFactions.DefenderCount, growing until the fight) of the system's race on top of the paid garrison, free for the
        /// holders, at its level (NetFactions.DefenderLevel: the dearer fighters, hull and gun as a garrison of that level, the
        /// gun NetFactions.DefenderGunBonus harder from DefenderGunLevel), the garrison's relation (the attackers' enemy, the
        /// holders' friend), each back NetFactions.SiegeDefenderRespawnSeconds after its death; they jump out when the siege
        /// ends. Any orbit, also those with no traffic of their own (Thynome, the deep science stations).</summary>
        void UpdateSiegeDefenders(Traffic traffic, NetFactionsClient.SiegeInfo siege)
        {
            var alive = traffic.Ships.FindAll(x => x != null && x.Spec.eventTag == SiegeDefenderTag && !x.Gone && x.Target != null && x.Target.Alive);
            if (siege == null || !siege.armed)
            {
                foreach (var x in alive) x.JumpOut();
                defenderBack.Clear();
                return;
            }
            float now = Time.unscaledTime;
            defenderBack.RemoveAll(t => now >= t);
            int want = siege.defenders - defenderBack.Count;
            if (alive.Count >= want) return;
            int lvl = Mathf.Clamp(siege.defenderLevel, 1, NetFactions.MaxGarrisonLevel);
            float gunBonus = lvl >= NetFactions.DefenderGunLevel ? NetFactions.DefenderGunBonus : 1f;
            int race = level.Layout.raceId;
            int count = Mathf.Min(want - alive.Count, GarrisonSpawnPerTick);
            for (int i = 0; i < count; i++)
            {
                int ship = NpcTables.StrongFighter(level.Database, race);
                traffic.SpawnShip(new SpawnSpec
                {
                    group = NpcGroup.Local, race = race, ship = ship, eventTag = SiegeDefenderTag, noLoot = true,
                    position = new Vector3(Random.Range(-30000f, 30000f), Random.Range(-12000f, 12000f), Random.Range(12000f, 60000f)),
                    hitpoints = Mathf.RoundToInt(NpcTables.Hull(0, ship) * (1f + 0.5f * (lvl - 1))),
                    gunItem = NpcTables.GunItem(race), gunFactor = (1f + 0.25f * (lvl - 1)) * gunBonus,
                    name = string.Format(Localization.Extra("mpSiegeDefenderName", "[{0}] Defender"), siege.defender),
                });
            }
            traffic.ConnectPlayers();
        }

        static int TerritoryToLocal(NpcShip ship)
        {
            var me = NetPlayer.Local;
            return me == null ? 0 : Territory(ship, me.Station, me.FactionTag, NetFactionsClient.TollStation);
        }

        /// <summary>Another member of the local player's squad shot it, or an event turned it on the local player (/provoke).</summary>
        static bool HostileToLocalBySquad(NpcShip ship)
        {
            var me = NetPlayer.Local;
            if (me == null) return false;
            if (ship.aggressors.Contains(me.OwnerClientId)) return true;
            if (me.SquadId == 0) return false;
            foreach (var id in ship.aggressors) if (id != me.OwnerClientId && NetSquad.SameClient(id, me)) return true;
            return false;
        }

        // ---- asteroids --------------------------------------------------------------------------------------

        void OnLocalAsteroidDied(int index)
        {
            if (applyingRemote || NetState.Instance == null || !NetState.Instance.IsSpawned) return;
            NetState.Instance.AsteroidDestroyedRpc(Station, index, Mining.MiningOut);
        }

        /// <summary>An asteroid of 'station' was destroyed by someone ('by': their pilot name; 'mined': they drilled it out,
        /// else shot / rammed / a blast): gone here too (with its explosion).</summary>
        public void OnAsteroidGone(int station, int index, string by, bool mined)
        {
            if (station != Station) return;
            var t = AsteroidAt(index);
            if (t == null || !t.Alive || !t.isActiveAndEnabled) return;
            goneBy[t] = (by ?? "", mined);
            applyingRemote = true;
            t.Explode();
            applyingRemote = false;
        }

        readonly Dictionary<Target, (string by, bool mined)> goneBy = new Dictionary<Target, (string, bool)>();

        /// <summary>Mining: another player's game destroyed this asteroid: their pilot name and whether they mined it out
        /// (else shot or rammed it); false = not another player.</summary>
        public bool DestroyedBy(Target asteroid, out string by, out bool mined)
        {
            by = null;
            mined = false;
            if (asteroid == null || !goneBy.TryGetValue(asteroid, out var g)) return false;
            by = g.by;
            mined = g.mined;
            return true;
        }

        /// <summary>This orbit's index of an asteroid (the same for every player: the seeded field), -1 = none.</summary>
        public int IndexOf(Target asteroid) => asteroid != null && asteroidIndex.TryGetValue(asteroid, out int i) ? i : -1;

        readonly HashSet<int> held = new HashSet<int>(), heldNow = new HashSet<int>();

        /// <summary>The asteroids another player here lands on or drills stop spinning here too (the miner's own game stops
        /// its spin, Mining.BeginLanding / Docked); they spin on once nobody is on them (not while this player mines one).</summary>
        void UpdateHeldAsteroids()
        {
            heldNow.Clear();
            foreach (var p in NetPlayer.All)
                if (p != null && !p.IsOwner && p.IsSpawned && p.InSpace && p.Station == Station && p.LandedAsteroid >= 0) heldNow.Add(p.LandedAsteroid);
            var mining = level != null ? level.Mining : null;
            var mine = mining != null && mining.State != Mining.Phase.Idle ? mining.Target : null;
            foreach (int i in heldNow)
                if (!held.Contains(i)) SetSpin(i, false);
            foreach (int i in held)
                if (!heldNow.Contains(i) && (mine == null || IndexOf(mine) != i)) SetSpin(i, true);
            held.Clear();
            held.UnionWith(heldNow);
        }

        void SetSpin(int index, bool on)
        {
            var t = AsteroidAt(index);
            if (t == null) return;
            var spin = t.GetComponent<GoF2Remake.Visuals.Spin>();
            if (on) t.HoldMiningRadius(false);
            if (spin != null) spin.enabled = on;
        }

        /// <summary>Mining: another player here is landing on, sits on or drills this asteroid.</summary>
        public bool OthersOn(Target asteroid)
        {
            int index = IndexOf(asteroid);
            return index >= 0 && held.Contains(index);
        }

        /// <summary>Mining: how many other players here are drilling this asteroid right now (NetPlayer.MiningAsteroid).</summary>
        public int OtherMiners(Target asteroid)
        {
            int index = IndexOf(asteroid), n = 0;
            if (index < 0) return 0;
            foreach (var p in NetPlayer.All)
                if (p != null && !p.IsOwner && p.IsSpawned && p.InSpace && p.Station == Station && p.MiningAsteroid == index) n++;
            return n;
        }

        /// <summary>Arriving: the asteroids destroyed here before, removed without a trace.</summary>
        public void OnDestroyedList(int station, int[] indices)
        {
            if (station != Station || indices == null) return;
            foreach (int i in indices)
            {
                var t = AsteroidAt(i);
                if (t != null) t.gameObject.SetActive(false);
            }
        }

        // ---- the authority's ships and crates ---------------------------------------------------------------

        /// <summary>Ship 'localId' (its index in the traffic), null = none.</summary>
        public NpcShip Ship(int localId)
        {
            var ships = level != null && level.Traffic != null ? level.Traffic.Ships : null;
            return ships != null && localId >= 0 && localId < ships.Count ? ships[localId] : null;
        }

        public Crate Crate(int localId) => crates.TryGetValue(localId, out var c) ? c : null;

        /// <summary>Junk 'localId' (JunkBase + its index in the freelance mission's list), null = none.</summary>
        public Target Junk(int localId)
        {
            var junk = level != null && level.FreelanceOrbit != null ? level.FreelanceOrbit.Junk : null;
            int i = localId - JunkBase;
            return junk != null && i >= 0 && i < junk.Count ? junk[i] : null;
        }

        public int JunkKind(int localId) => level != null && level.FreelanceOrbit != null ? level.FreelanceOrbit.JunkKind(localId - JunkBase) : 0;

        public void Register(NetProxy proxy, Target junk) => junkProxies[junk] = proxy;

        // ---- out of sight -----------------------------------------------------------------------------------

        /// <summary>A spawn point (game units) out of the other players' view here: one inside a player's view (a 65 deg cone
        /// along their ship within 60 km, or closer than 1.5 km) is mirrored to behind them, a few passes over everyone.
        /// Outside a session (or alone) the point itself.</summary>
        public static Vector3 OutOfSight(Vector3 gamePos)
        {
            if (!NetGame.Active) return gamePos;
            var u = OrbitLayout.ToUnity(gamePos);
            for (int pass = 0; pass < 4; pass++)
            {
                bool moved = false;
                foreach (var p in NetPlayer.All)
                {
                    if (p == null || !p.SharesOrbit) continue;
                    var eye = p.transform.position;
                    var f = p.transform.forward;
                    var v = u - eye;
                    float dist = v.magnitude;
                    bool seen = dist < NearRange || (dist < SightRange && Vector3.Dot(v / Mathf.Max(dist, 0.001f), f) > SightCos);
                    if (!seen) continue;
                    // Behind them (the mirror image across the plane at their ship), and not right on top of them.
                    var back = v - 2f * Vector3.Dot(v, f) * f;
                    if (Vector3.Dot(back, f) > -NearRange) back -= f * (NearRange * 2f);
                    u = eye + back;
                    moved = true;
                }
                if (!moved) break;
            }
            bool stillSeen = false;
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.SharesOrbit) continue;
                var v = u - p.transform.position;
                float dist = v.magnitude;
                if (dist < NearRange || (dist < SightRange && Vector3.Dot(v / Mathf.Max(dist, 0.001f), p.transform.forward) > SightCos)) { stillSeen = true; break; }
            }
            if (stillSeen)
            {
                foreach (var p in NetPlayer.All)
                    if (p != null && p.SharesOrbit)
                        u.y = Mathf.Max(u.y, p.transform.position.y + SightRange + NearRange);
            }
            return new Vector3(u.x, u.y, -u.z) / OrbitLayout.MetersPerUnit;
        }

        public void Register(NetProxy proxy, NpcShip ship) => proxies[ship] = proxy;
        public void Register(NetCrate net, Crate crate) => netCrates[crate] = net;

        /// <summary>The proxy showing 'ship' to the others (for shot targets), null = none.</summary>
        public NetProxy ProxyOf(NpcShip ship) => ship != null && proxies.TryGetValue(ship, out var p) ? p : null;

        bool changingInstance;
        void Update()
        {
            if (localFreight)
            {
                if (AdvancedEconomyLedger.LocalActive) UpdateLocalFreight();
                UpdateLocalNpcActivity();
                return;
            }
            var state = NetState.Instance;
            if (state == null || !state.IsSpawned) return;
            // A squad membership change invalidates this scene's orbit identity. Rebuild the local simulation;
            // never relabel existing NPCs, crates or asteroid state into the new instance.
            if (level != null && level.Layout != null && level.Layout.stationIndex == KaamoClub.Station &&
                NetPlayer.Local != null && NetKaamoInstances.LocalOrbit(KaamoClub.Station) != Station)
            {
                ClearNpcHooks();
                level.Siege?.SuspendNetworkSiege();
                if (!changingInstance && !level.Leaving && !level.DockedInOrbit && level.Health != null && !level.Health.Dead)
                {
                    changingInstance = true;
                    Session.LaunchedFromStation = false;
                    UnityEngine.SceneManagement.SceneManager.LoadScene("Space");
                }
                return;
            }
            if (!requestedList) { requestedList = true; state.RequestDestroyedRpc(Station); }
            WatchTraffic();
            UpdateHeldAsteroids();
            UpdateGarrison();
            FollowRunner();
            FollowSiege(state);
            RequestFactionBattle(state);
            RequestNpcActivity(state);
            RequestFreight(state);
            UpdateDerelictStandIns();
            (world ??= new NetOrbitWorld(level)).Tick(Authority, Station);   // a world event's battle in this orbit
            // This player's own NPCs: the orbit's traffic (the authority) or a freelance mission's (anyone).
            bool ownNpcs = Authority || (level.Traffic != null && level.Traffic.Ships.Count > 0) || level.FreelanceOrbit != null
                           || takenJunk.Count > 0 || crateIds.Count > 0;
            if (ownNpcs) UpdateNpcHooks(); else ClearNpcHooks();
            if (!ownNpcs) return;
            if ((scanTimer -= Time.unscaledDeltaTime) > 0f) return;
            scanTimer = ScanSeconds;
            if (Authority) AdoptHandedOver();
            DropOwnStale(state);
            ScanShips(state);
            ScanJunk(state);
            ScanCrates(state);
        }

        void OnLocalFreightDeath(NpcShip ship, bool byPlayer)
        {
            if (ship == null) return;
            int tag = ship.Spec.eventTag;
            if (Modding.ModAdvancedEconomy.IsFreightTag(tag))
                AdvancedEconomyLedger.ReportFreightLoss(Station, tag, ship.Race, ship.transform.position);
            else if (Modding.ModAdvancedEconomy.IsFreightRaidTag(tag))
                AdvancedEconomyLedger.RecordFreightRaidDeath(Station, tag, byPlayer ? 0UL : ulong.MaxValue);
            else if (AdvancedEconomyLedger.IsLifeTag(tag)) AdvancedEconomyLedger.RecordLifeHull(Station, tag, ship.Race, 0);
        }

        void UpdateLocalFreight()
        {
            if (!AdvancedEconomyLedger.LocalActive || level == null || level.Leaving || Time.timeScale <= 0f) return;
            NetStock.TickLocal();
            var traffic = level.Traffic;
            if (traffic == null || level.Layout == null || level.Layout.interstellar || level.IsStoryOrbit || Station < 0) return;
            if (watchedTraffic != traffic)
            {
                if (watchedTraffic != null) watchedTraffic.ShipDied -= OnLocalFreightDeath;
                watchedTraffic = traffic;
                traffic.ShipDied += OnLocalFreightDeath;
            }
            if (Time.time < freightRequestAt) return;
            freightRequestAt = Time.time + 5f;
            foreach (var ship in traffic.Ships)
                if (ship != null && !ship.Gone && ship.Target != null && ship.Target.Alive &&
                    Modding.ModAdvancedEconomy.IsFreightTag(ship.Spec.eventTag))
                    AdvancedEconomyLedger.RecordFreightHull(Station, ship.Spec.eventTag,
                        Mathf.Clamp(Mathf.RoundToInt(65535f * ship.Hp.hull / Mathf.Max(1, ship.Hp.maxHull)), 1, 65535));
            foreach (var ship in traffic.Ships)
                if (ship != null && !ship.Gone && ship.Target != null && ship.Target.Alive && AdvancedEconomyLedger.IsLifeTag(ship.Spec.eventTag))
                    AdvancedEconomyLedger.RecordLifeHull(Station, ship.Spec.eventTag, ship.Race,
                        Mathf.Clamp(Mathf.RoundToInt(65535f * ship.Hp.hull / Mathf.Max(1, ship.Hp.maxHull)), 1, 65535));
            foreach (var ship in traffic.Ships)
                if (ship != null && !ship.Gone && ship.Target != null && ship.Target.Alive && Modding.ModAdvancedEconomy.IsFreightRaidTag(ship.Spec.eventTag))
                    AdvancedEconomyLedger.RecordFreightRaidHull(Station, ship.Spec.eventTag,
                        Mathf.Clamp(Mathf.RoundToInt(65535f * ship.Hp.hull / Mathf.Max(1, ship.Hp.maxHull)), 1, 65535));
            var life = AdvancedEconomyLedger.LifeManifest(Station);
            if (life != null) ApplyLifeManifest(life);
            string manifest = AdvancedEconomyLedger.FreightManifest(Station);
            if (manifest != null) ApplyFreightManifest(manifest);
            string wrecks = AdvancedEconomyLedger.FreightWreckManifest(Station);
            if (wrecks != null) ApplyFreightWreckManifest(wrecks);
        }

        internal void LocalFreightLeg(int orbit, int tag, out bool materialized, out bool ready)
        {
            materialized = false; ready = true;
            if (Station != orbit || level?.Traffic == null) return;
            var ship = level.Traffic.Ships.Find(s => s != null && !s.Gone && s.Target != null &&
                s.Target.Alive && s.Spec.eventTag == tag);
            if (ship == null || ship.Current == NpcShip.State.JumpingOut) return;
            materialized = true;
            var route = ship.Spec.route;
            if (route == null || route.points.Count == 0) { ready = false; return; }
            Vector3 end = OrbitLayout.ToUnity(level.Layout.Place(route.points[0]));
            ready = (ship.transform.position - end).sqrMagnitude < 500f * 500f;
        }

        internal bool TryLocalMinerPosition(int orbit, int tag, out Vector3 position)
        {
            position = Vector3.zero;
            if (Station != orbit || level?.Traffic == null) return false;
            var miner = level.Traffic.Ships.Find(s => s != null && !s.Gone && s.Target != null && s.Target.Alive &&
                s.Spec.eventTag == tag && s.Current == NpcShip.State.Fly && s.Hp != null && !s.Hp.empDisabled);
            if (miner == null) return false;
            position = miner.transform.position;
            return true;
        }

        internal bool LocalFreightEscort(int orbit, int tag, float range)
        {
            var traffic = level?.Traffic;
            if (Station != orbit || traffic?.Player == null || !traffic.Player.Alive) return false;
            var ship = traffic.Ships.Find(s => s != null && !s.Gone && s.Target != null &&
                s.Target.Alive && s.Spec.eventTag == tag && s.Current != NpcShip.State.JumpingOut);
            return ship != null && (traffic.Player.transform.position - ship.transform.position).sqrMagnitude <= range * range;
        }

        const float FreightInitialRequestSeconds = 0.25f, FreightRefreshSeconds = 5f;
        static uint nextFreightEpoch;
        uint freightEpoch;
        int freightOrbit = -1;
        bool freightAuthority, freightManifestReceived;
        float freightRequestAt, freightWreckRequestAt;
        int freightAmbientReplacements;

        internal void FreightDistressRadio(string title, string text, int race)
        {
            if (level?.Traffic == null) return;
            // The existing portrait generator also respects custom races' configured appearance.
            bool male = Standing.Look(race) != 0 || Random.value < 0.5f;
            level.Traffic.Say(new Traffic.Chatter { text = text,
                speaker = string.IsNullOrEmpty(title) ? "Freight distress" : title,
                portrait = AgentGenerator.CreatePortrait(male, race) });
        }

        void RequestFreight(NetState state)
        {
            var me = NetPlayer.Local;
            int orbit = Station;
            if (!Modding.ModAdvancedEconomy.PhysicalFreight || level.Traffic == null || orbit < 0 ||
                NetArena.IsArenaOrbit(orbit) || me == null || !me.InSpace || me.Station != orbit)
            {
                freightOrbit = -1;
                freightAuthority = freightManifestReceived = false;
                return;
            }
            // Local authority can be provisional on arrival. Wait for the server's runner assignment.
            bool confirmed = Authority && NetState.RunnerOf(orbit) == me;
            if (freightOrbit != orbit || freightAuthority != confirmed)
            {
                freightOrbit = orbit;
                freightAuthority = confirmed;
                freightManifestReceived = false;
                freightEpoch = unchecked(++nextFreightEpoch);
                freightRequestAt = freightWreckRequestAt = 0f;
            }
            float now = Time.unscaledTime;
            bool ships = confirmed && now >= freightRequestAt;
            bool wrecks = now >= freightWreckRequestAt;
            if (!ships && !wrecks) return;
            bool initial = ships && !freightManifestReceived;
            // Set deadlines before the RPC: the host may receive its reply synchronously.
            if (ships) freightRequestAt = now + (initial ? FreightInitialRequestSeconds : FreightRefreshSeconds);
            if (wrecks) freightWreckRequestAt = now + FreightRefreshSeconds;
            state.RequestFreightRpc(orbit, freightEpoch, ships, wrecks, initial);
        }

        bool CurrentFreightEpoch(uint epoch)
        {
            var me = NetPlayer.Local;
            return !localFreight && epoch == freightEpoch && freightOrbit >= 0 && freightOrbit == Station &&
                Modding.ModAdvancedEconomy.PhysicalFreight && me != null && me.InSpace && me.Station == Station;
        }

        internal void ReceiveFreightManifest(uint epoch, bool initial, string manifest)
        {
            // Ignore replies from an earlier visit/runner assignment and the remaining initial
            // retry replies once the first snapshot has been applied.
            if (!CurrentFreightEpoch(epoch) || !freightAuthority || !Authority ||
                NetState.RunnerOf(Station) != NetPlayer.Local || level.Traffic == null || level.Layout == null ||
                manifest == null || initial == freightManifestReceived) return;
            ApplyFreightManifest(manifest);
            freightManifestReceived = true; // An empty string is a valid authoritative snapshot.
            freightRequestAt = Time.unscaledTime + FreightRefreshSeconds;
        }

        internal void ReceiveFreightWreckManifest(uint epoch, string manifest)
        {
            if (CurrentFreightEpoch(epoch) && level.Layout != null && manifest != null)
                ApplyFreightWreckManifest(manifest);
        }

        internal void ReceiveLifeManifest(uint epoch, string manifest)
        {
            if (CurrentFreightEpoch(epoch) && freightAuthority && Authority &&
                NetState.RunnerOf(Station) == NetPlayer.Local && manifest != null) ApplyLifeManifest(manifest);
        }

        internal void ApplyLifeManifest(string manifest)
        {
            var traffic = level?.Traffic;
            if ((!Authority && !localFreight) || traffic?.CanHostLife != true || level.Layout == null ||
                level.IsStoryOrbit || level.Layout.interstellar || string.IsNullOrEmpty(manifest)) return;
            var rows = manifest.Split(';');
            if (!int.TryParse(rows[0], out int replace) || replace < 0 || replace > 16) return;
            var active = new HashSet<int>();
            for (int i = 1; i < rows.Length; i++)
            {
                var f = rows[i].Split(',');
                if ((f.Length != 6 && f.Length != 9) || !int.TryParse(f[0], out int tag) || !AdvancedEconomyLedger.IsLifeTag(tag) ||
                    !int.TryParse(f[1], out int role) || (role != AdvancedEconomyLedger.PatrolRole && role != AdvancedEconomyLedger.MinerRole) ||
                    !int.TryParse(f[2], out int slot) || slot < 0 || slot >= 16 ||
                    !int.TryParse(f[3], out int race) || (race < 0 || race > 10 && Modding.ModRaces.Get(race) == null) ||
                    !int.TryParse(f[4], out int hullType) || level.Database.Ship(hullType) == null ||
                    !int.TryParse(f[5], out int hull) || hull < 1 || hull > 65535 || !active.Add(tag)) continue;
                bool miner = role == AdvancedEconomyLedger.MinerRole;
                if (miner && level.Layout.asteroidCount <= 0) continue;
                int phase = 0, remaining = 0;
                long cargo = 0;
                if (f.Length == 9 && (!int.TryParse(f[6], out phase) || phase < 0 || phase > 2 ||
                    !long.TryParse(f[7], out cargo) || cargo < 0 || !int.TryParse(f[8], out remaining) ||
                    remaining < 0 || remaining > AdvancedEconomyLedger.MaxMiningTravelSeconds ||
                    (!miner && (phase != 0 || cargo != 0 || remaining != 0)))) continue;
                var existing = traffic.Ships.Find(x => x != null && !x.Gone && x.Spec.eventTag == tag);
                if (existing != null)
                {
                    if (miner && existing.Target != null && existing.Target.Alive) ApplyMiningOrder(existing, phase, cargo);
                    continue;
                }
                if (!localFreight && NetProxy.Live.Exists(x => x != null && x.IsSpawned && x.Station == Station && x.EventTag == tag)) continue;
                float angle = slot * 2.399963f;
                Vector3 centre = miner ? level.Layout.asteroidCentre : new Vector3(0, 8000, 90000);
                Vector3 offset = new Vector3(Mathf.Cos(angle), 0.15f, Mathf.Sin(angle)) * (miner ? level.Layout.asteroidSpread * 0.65f : 40000f);
                var route = new Route(true);
                route.points.Add(centre + offset);
                route.points.Add(centre + new Vector3(-offset.z, offset.y, offset.x));
                route.points.Add(centre - offset);
                route.points.Add(centre + new Vector3(offset.z, offset.y, -offset.x));
                Vector3 position = route.points[0];
                if (miner)
                {
                    route.points.Clear();
                    Vector3 destination = AdvancedEconomyLedger.MiningEndpoint(level.Layout, phase);
                    Vector3 source = AdvancedEconomyLedger.MiningEndpoint(level.Layout,
                        phase == AdvancedEconomyLedger.MiningHaul ? AdvancedEconomyLedger.MiningReturn : AdvancedEconomyLedger.MiningHaul);
                    float fraction = phase == AdvancedEconomyLedger.MiningExtract ? 1f :
                        1f - Mathf.Clamp01(remaining / (float)Modding.ModAdvancedEconomy.LifeMiningTravelSeconds);
                    position = Vector3.Lerp(source, destination, fraction);
                    route.points.Add(destination);
                }
                var npc = traffic.SpawnShip(new SpawnSpec { group = NpcGroup.Special, race = race, ship = hullType,
                    freighter = miner, eventTag = tag, noLoot = true, position = position, route = route,
                    name = (miner ? "Miner " : "Patrol ") + "#" + (tag - AdvancedEconomyLedger.LifeTagStart).ToString("D6") });
                if (npc != null && npc.Hp != null) npc.Target.hp = npc.Hp.hull =
                    Mathf.Clamp(Mathf.RoundToInt(npc.Hp.maxHull * (hull / 65535f)), 1, npc.Hp.maxHull);
                if (miner && npc != null) ApplyMiningOrder(npc, phase, cargo);
            }
            foreach (var npc in traffic.Ships)
            {
                if (npc == null || npc.Gone || npc.Target == null || !npc.Target.Alive) continue;
                if (AdvancedEconomyLedger.IsLifeTag(npc.Spec.eventTag) && !active.Contains(npc.Spec.eventTag) &&
                    npc.Current != NpcShip.State.JumpingOut) npc.JumpOut();
                if (traffic.LifeReplacedPatrols.Count >= replace || npc.Spec.group != NpcGroup.Local ||
                    npc.Spec.eventTag != 0 || npc.Spec.wantedIndex >= 0 || npc.Spec.name != null || npc.Spec.nameText >= 0 ||
                    npc.Spec.npcType != null || npc.Spec.convoyRole != 0 || npc.Current != NpcShip.State.Fly) continue;
                traffic.LifeReplacedPatrols.Add(npc);
                npc.JumpOut();
            }
            traffic.ConnectPlayers();
        }

        readonly Dictionary<NpcShip, int> lifeMiningOrders = new Dictionary<NpcShip, int>();
        void ApplyMiningOrder(NpcShip npc, int phase, long cargo)
        {
            npc.Spec.name = npc.Target.displayName = "Miner #" + (npc.Spec.eventTag - AdvancedEconomyLedger.LifeTagStart).ToString("D6") +
                (phase == AdvancedEconomyLedger.MiningHaul ? $" ({cargo} t ore)" : phase == AdvancedEconomyLedger.MiningReturn ? " (Returning)" : " (Mining)");
            if (lifeMiningOrders.TryGetValue(npc, out int previous) && previous == phase) return;
            lifeMiningOrders[npc] = phase;
            if (phase == AdvancedEconomyLedger.MiningExtract) { npc.SetHold(); return; }
            var order = new NpcOrder { kind = NpcOrder.Kind.Move, then = NpcOrder.Then.Hold, radius = 4000f };
            order.points.Add(OrbitLayout.ToUnity(level.Layout.Place(AdvancedEconomyLedger.MiningEndpoint(level.Layout, phase))));
            npc.SetOrder(order);
        }

        internal void ApplyFreightManifest(string manifest)
        {
            var traffic = level?.Traffic;
            if ((!Authority && !localFreight) || traffic == null || level.Layout == null) return;
            var active = new HashSet<int>();
            var activeRaiders = new HashSet<int>();
            int slot = 0;
            foreach (string row in (manifest ?? "").Split(';'))
            {
                string[] fields = row.Split(',');
                if ((fields.Length != 10 && fields.Length != 12 && fields.Length != 13 && fields.Length != 14 && fields.Length != 16) || !int.TryParse(fields[0], out int tag) ||
                    !int.TryParse(fields[1], out int item) || !int.TryParse(fields[2], out int amount) ||
                    !int.TryParse(fields[3], out int source) || !int.TryParse(fields[4], out int destination) ||
                    !int.TryParse(fields[7], out int race) || !int.TryParse(fields[8], out int ship) ||
                    !int.TryParse(fields[9], out int speed) || speed < 10 || speed > 500 ||
                    (race < 0 || (race > 10 && Modding.ModRaces.Get(race) == null)) || level.Database.Ship(ship) == null ||
                    !int.TryParse(fields[6], out int hull) || hull < 1 || hull > 65535 ||
                    !Modding.ModAdvancedEconomy.IsFreightTag(tag) || amount <= 0 ||
                    amount > Modding.ModAdvancedEconomy.MaxStock || level.Database.Item(item) == null) continue;
                var cargo = new List<ItemStack>();
                if (fields.Length >= 14 && !AdvancedEconomyLedger.ValidFreightPilotId(fields[13])) continue;
                if (fields.Length >= 13 && !string.IsNullOrEmpty(fields[12]))
                {
                    var kinds = new HashSet<int>();
                    var entries = fields[12].Split('/');
                    if (entries.Length < 2 || entries.Length > Modding.ModAdvancedEconomy.MaxFreightCargoKinds) continue;
                    long sum = 0;
                    foreach (string entry in entries)
                    {
                        var values = entry.Split(':');
                        if (values.Length != 2 || !int.TryParse(values[0], out int cargoItem) ||
                            !int.TryParse(values[1], out int quantity) || quantity <= 0 ||
                            level.Database.Item(cargoItem) == null || !kinds.Add(cargoItem)) { cargo.Clear(); break; }
                        cargo.Add(new ItemStack(cargoItem, quantity));
                        sum += quantity;
                    }
                    if (cargo.Count != entries.Length || cargo[0].item != item || sum != amount) continue;
                }
                else cargo.Add(new ItemStack(item, amount));
                if (!active.Add(tag)) continue;
                int index = slot++;
                int raidBase = 0, raidDead = 0;
                if (fields.Length >= 12) { int.TryParse(fields[10], out raidBase); int.TryParse(fields[11], out raidDead); }
                int[] raidHulls = null, raidHealth = null;
                string[] raidMembers = null;
                if (fields.Length == 16)
                {
                    if (!AdvancedEconomyLedger.ValidFreightPilotId(fields[14])) continue;
                    var members = fields[15].Split('/');
                    int size = Modding.ModAdvancedEconomy.FreightRaidSize;
                    if (members.Length != size) continue;
                    raidHulls = new int[size]; raidHealth = new int[size]; raidMembers = new string[size];
                    bool valid = true;
                    for (int i = 0; i < size; i++)
                    {
                        var member = members[i].Split(':');
                        bool dead = (raidDead & (1 << i)) != 0;
                        if (member.Length != 3 || !int.TryParse(member[0], out raidHulls[i]) ||
                            (!dead && level.Database.Ship(raidHulls[i]) == null) ||
                            !AdvancedEconomyLedger.ValidFreightPilotId(member[1]) || !int.TryParse(member[2], out raidHealth[i]) ||
                            raidHealth[i] < 0 || raidHealth[i] > 65535 || (raidHealth[i] == 0) != dead) { valid = false; break; }
                        raidMembers[i] = member[1];
                    }
                    if (!valid) continue;
                }
                // Retain surviving raiders while the corresponding freight proxy is still being adopted.
                if (Modding.ModAdvancedEconomy.IsFreightRaidTag(raidBase) && raidBase % 4 == 0)
                    for (int i = 0; i < Modding.ModAdvancedEconomy.FreightRaidSize; i++)
                        if ((raidDead & (1 << i)) == 0) activeRaiders.Add(raidBase + i);
                // Handed-over proxies are adopted by the normal orbit takeover; never spawn a second hull.
                string hullName = ship == 13 || ship == 15 ? "Freighter" : GameNames.Ship(ship);
                string registration = fields.Length >= 14 ? " #" + fields[13].Substring(0, 8).ToUpperInvariant() : "";
                string label = hullName + registration + (cargo.Count > 1 ? " Mixed Freight (" : " Freight (") + amount + " t)";
                var existing = traffic.Ships.Find(x => x != null && x.Spec.eventTag == tag && !x.Gone);
                if (existing != null)
                {
                    if (existing.Target != null && existing.Target.Alive)
                    {
                        bool differs = existing.CargoList.Count != cargo.Count;
                        if (!differs)
                            for (int i = 0; i < cargo.Count; i++)
                                if (existing.CargoList[i].item != cargo[i].item || existing.CargoList[i].amount != cargo[i].amount)
                                { differs = true; break; }
                        if (differs) existing.SetLoot(cargo);
                        existing.Spec.lootItem = item;
                        existing.Spec.lootAmount = amount;
                        existing.Target.displayName = existing.Spec.name = label;
                    }
                    if (existing.Target != null && existing.Target.Alive) ApplyFreightRaid(traffic, existing, raidBase, raidDead, activeRaiders, raidHulls, raidMembers, raidHealth);
                    continue;
                }
                if (!localFreight && System.Array.Exists(FindObjectsByType<NetProxy>(), x => x != null && x.IsSpawned && x.Station == Station && x.EventTag == tag)) continue;
                // Freighters fly straight. Keep them in parallel lanes outside the station's hull.
                Vector3 offset = new Vector3((index % 2 == 0 ? 1f : -1f) * (1800f + 800f * index),
                    350f + index * 100f, 2300f);
                Vector3 at = traffic.StationPosition + offset;
                bool fromStation = source == Station;
                bool toStation = destination == Station;
                Vector3 gate = level.Layout.hasJumpgate ? OrbitLayout.ToUnity(level.Layout.Place(level.Layout.jumpgate)) :
                    OrbitLayout.ToUnity(level.Layout.Place(level.Layout.hiddenJumpgate));
                Vector3 direction = gate - traffic.StationPosition;
                if (direction.sqrMagnitude < 10000f) direction = Vector3.forward * 10000f;
                direction.Normalize();
                Vector3 lateral = Vector3.Cross(Vector3.up, direction).normalized;
                if (lateral.sqrMagnitude < 0.01f) lateral = Vector3.right;
                Vector3 lane = lateral * offset.x + Vector3.up * offset.y;
                if (fromStation) at = traffic.StationPosition + direction * 2200f + lane;
                else if (toStation) at = gate + lane;
                else at = gate - direction * 1800f + lane;
                Vector3 end = toStation ? traffic.StationPosition + direction * 1800f + lane : gate + direction * 1800f + lane;
                var freightRoute = new Route(false);
                freightRoute.points.Add(level.Layout.Unplace(GamePosition(end)));
                var npc = traffic.SpawnShip(new SpawnSpec
                {
                    group = NpcGroup.Freighter, race = race, ship = ship, freighter = true,
                    eventTag = tag, noLoot = true, lootItem = item, lootAmount = amount,
                    position = level.Layout.Unplace(GamePosition(at)), route = freightRoute,
                    scale = 1f,
                    hitpoints = NpcTables.Hull(1, ship), speed = NpcTables.FreighterSpeed * speed / 100f,
                    name = label
                });
                npc.SetLoot(cargo);
                if (toStation && !fromStation && level.Layout.hasJumpgate) traffic.FlashIncomingFreight();
                if (localFreight) npc.Target.CollectFreight = room => AdvancedEconomyLedger.ClaimLocalFreight(Station, tag, room, false);
                // Fly along the lane, not through the station; abstract gate travel remains server timed.
                npc.transform.rotation = Quaternion.LookRotation(toStation ? -direction : direction);
                npc.Target.hp = npc.Hp.hull = Mathf.Clamp(Mathf.RoundToInt(npc.Hp.maxHull * (hull / 65535f)), 1, npc.Hp.maxHull);
                ApplyFreightRaid(traffic, npc, raidBase, raidDead, activeRaiders, raidHulls, raidMembers, raidHealth);
            }
            foreach (var npc in traffic.Ships.FindAll(x => x != null && !x.Gone && Modding.ModAdvancedEconomy.IsFreightRaidTag(x.Spec.eventTag)))
                if (!activeRaiders.Contains(npc.Spec.eventTag) && npc.Target != null && npc.Target.Alive && npc.Current != NpcShip.State.JumpingOut) npc.JumpOut();
            foreach (var npc in traffic.Ships.FindAll(x => x != null && !x.Gone &&
                Modding.ModAdvancedEconomy.IsFreightTag(x.Spec.eventTag) && x.Target != null && x.Target.Alive))
                if (!active.Contains(npc.Spec.eventTag) && npc.Current != NpcShip.State.JumpingOut) npc.JumpOut();
            // Remove only the same number of ordinary ambient freighters; mission and custom
            // traffic are untouched, and no decorative ships are removed without economic traffic.
            int ordinary = Modding.ModAdvancedEconomy.EconomyOnlyFreighters ? 0 : Mathf.Max(0, active.Count - freightAmbientReplacements);
            foreach (var npc in traffic.Ships)
            {
                if (ordinary <= 0) break;
                if (npc == null || npc.Gone || npc.Current != NpcShip.State.Fly || npc.Spec.group != NpcGroup.Freighter ||
                    npc.Spec.eventTag != 0 || npc.Spec.convoyRole != 0 || (npc.Spec.ship != 13 && npc.Spec.ship != 15)) continue;
                npc.JumpOut();
                freightAmbientReplacements++;
                ordinary--;
            }
            traffic.ConnectPlayers();
        }

        void ApplyFreightRaid(Traffic traffic, NpcShip freight, int raidBase, int dead, HashSet<int> active,
            int[] hulls, string[] members, int[] health)
        {
            if (!Modding.ModAdvancedEconomy.IsFreightRaidTag(raidBase) || raidBase % 4 != 0) return;
            for (int i = 0; i < Modding.ModAdvancedEconomy.FreightRaidSize; i++)
            {
                int tag = raidBase + i;
                if ((dead & (1 << i)) != 0) continue;
                active.Add(tag);
                if (traffic.Ships.Exists(x => x != null && !x.Gone && x.Spec.eventTag == tag) ||
                    (!localFreight && System.Array.Exists(FindObjectsByType<NetProxy>(), x => x != null && x.IsSpawned && x.Station == Station && x.EventTag == tag))) continue;
                Vector3 at = freight.transform.position + new Vector3((i - 1) * 900f, 350f + i * 150f, -1200f);
                var pirate = traffic.SpawnShip(new SpawnSpec { group = NpcGroup.Special, race = Standing.Pirate,
                    ship = hulls == null ? NpcTables.RandomFighter(Standing.Pirate) : hulls[i], eventTag = tag, alwaysEnemy = true, noLoot = true,
                    name = members == null ? "Freight Raider" : "Freight Raider #" + members[i].Substring(0, 8).ToUpperInvariant(),
                    position = level.Layout.Unplace(GamePosition(at)) });
                if (health != null && pirate.Hp != null) pirate.Target.hp = pirate.Hp.hull =
                    Mathf.Clamp(Mathf.RoundToInt(pirate.Hp.maxHull * (health[i] / 65535f)), 1, pirate.Hp.maxHull);
                pirate.SetOrder(new NpcOrder { kind = NpcOrder.Kind.Attack, target = freight.Target });
            }
        }

        readonly Dictionary<int, Crate> freightWrecks = new Dictionary<int, Crate>();
        internal void ApplyFreightWreckManifest(string manifest)
        {
            var active = new HashSet<int>();
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            foreach (string row in (manifest ?? "").Split(';'))
            {
                string[] fields = row.Split(',');
                if (fields.Length != 7 || !int.TryParse(fields[0], out int tag) ||
                    !int.TryParse(fields[1], out int item) || !int.TryParse(fields[2], out int amount) ||
                    !int.TryParse(fields[3], out int race) || !Modding.ModAdvancedEconomy.IsFreightTag(tag) ||
                    amount <= 0 || level.Database.Item(item) == null ||
                    !float.TryParse(fields[4], System.Globalization.NumberStyles.Float, culture, out float x) ||
                    !float.TryParse(fields[5], System.Globalization.NumberStyles.Float, culture, out float y) ||
                    !float.TryParse(fields[6], System.Globalization.NumberStyles.Float, culture, out float z) ||
                    !active.Add(tag)) continue;
                var position = new Vector3(x, y, z);
                if (!NetGuard.Position(position)) continue;
                if (!freightWrecks.TryGetValue(tag, out var crate) || crate == null)
                {
                    crate = GoF2Remake.Flight.Crate.Spawn(position, new[] { new ItemStack(item, amount) }, race, GoF2Remake.Flight.Crate.LookContainer);
                    crate.transform.position = position;
                    crate.remote = true;
                    crate.keep = true;
                    crate.name = "Freight salvage";
                    crate.CollectStationSalvage = room =>
                    {
                        if (localFreight) AdvancedEconomyLedger.ClaimLocalFreight(Station, tag, room, true);
                        else NetProfileClient.RequestFreightClaim(tag, ulong.MaxValue, room);
                    };
                    freightWrecks[tag] = crate;
                }
                else
                {
                    crate.loot.Clear();
                    crate.loot.Add(new ItemStack(item, amount));
                    if (!crate.pulled) crate.transform.position = position;
                }
            }
            foreach (int tag in new List<int>(freightWrecks.Keys))
            {
                if (active.Contains(tag)) continue;
                if (freightWrecks[tag] != null) Destroy(freightWrecks[tag].gameObject);
                freightWrecks.Remove(tag);
            }
        }

        float factionWarRequestAt;

        void RequestFactionBattle(NetState state)
        {
            var me = NetPlayer.Local;
            if (!Authority || level.Traffic?.CanHostFactionBattle != true || me == null || NetState.RunnerOf(Station) != me ||
                Time.unscaledTime < factionWarRequestAt) return;
            factionWarRequestAt = Time.unscaledTime + 20f;
            state.RequestFactionBattleRpc(Station);
        }

        internal void BeginFactionBattle(NpcFactionWar.Battle battle, int[] casualties)
        {
            if (Authority && level.Traffic != null && battle.orbit == Station) level.Traffic.BeginFactionBattle(battle, casualties);
        }

        internal void EndFactionBattle(NpcFactionWar.Battle battle)
        {
            if (level.Traffic != null && battle.orbit == Station) level.Traffic.EndFactionBattle(battle);
        }

        /// <summary>The server's word on who runs this orbit (NetPlayer.RunsOrbit): this player takes it over when it is them,
        /// and stands down when another player is (two built its traffic at once: theirs is shown, this one's goes).</summary>
        void FollowRunner()
        {
            var me = NetPlayer.Local;
            if (me == null || !me.InSpace || me.Station != Station) return;
            var runner = NetState.RunnerOf(Station);
            if (runner == null) return;   // the server hasn't seen this player here yet
            if (Authority && runner != me) level.DropNetAuthority();
            else if (!Authority && runner == me) level.TakeOverNetAuthority();
        }

        internal bool TryActivityPlayerPosition(out Vector3 position)
        {
            position = level.Player != null ? level.Player.transform.position : default;
            return level.Player != null && level.StartSequenceOver && level.Health?.Dead != true;
        }

        internal Vector3? NpcActivityTargetPosition(int tag)
        {
            var local = level.Traffic?.Ships.Find(ship => ship != null && !ship.Gone &&
                ship.Spec.eventTag == tag && ship.Target?.Alive == true);
            if (local != null) return local.Model.position;
            var remote = NetProxy.Live.Find(proxy => proxy != null && proxy.IsSpawned &&
                proxy.Station == Station && proxy.EventTag == tag && proxy.ScanVisible);
            return remote?.ShownPosition;
        }

        float localNpcActivityAt;

        void UpdateLocalNpcActivity()
        {
            if (!npcActivityAtEntry || level.Traffic == null || level.Traffic.IsStoryOrbit || Time.time < localNpcActivityAt) return;
            localNpcActivityAt = Time.time + 2f;
            foreach (var ship in level.Traffic.Ships)
                if (ship != null && NpcActivity.IsTag(ship.Spec.eventTag))
                    LocalNpcActivity.Observe(ship, Station);
            ApplyNpcActivityRoster(Station, LocalNpcActivity.Roster(Station));
        }

        float npcActivityRequestAt;
        readonly Dictionary<int, (NpcShip ship, NpcActivity.Task job)> npcActivityOrders = new Dictionary<int, (NpcShip, NpcActivity.Task)>();

        void RequestNpcActivity(NetState state)
        {
            if (!npcActivityAtEntry || !Authority || level.Traffic == null || level.Traffic.IsStoryOrbit ||
                NetState.RunnerOf(Station) != NetPlayer.Local || Time.unscaledTime < npcActivityRequestAt) return;
            npcActivityRequestAt = Time.unscaledTime + 5f;
            state.RequestNpcActivityRpc(Station);
        }

        internal void ApplyNpcActivityRoster(int orbit, List<NpcActivityView> roster)
        {
            var traffic = level.Traffic;
            if (!Authority || orbit != Station || roster == null || traffic == null || traffic.IsStoryOrbit) return;

            var active = new HashSet<int>();
            var ships = new Dictionary<int, NpcShip>();
            foreach (var view in roster) active.Add(view.Tag);
            npcMiningAssignments.Clear();
            foreach (int tag in new List<int>(npcActivityOrders.Keys))
                if (!active.Contains(tag)) npcActivityOrders.Remove(tag);
            foreach (var ship in traffic.Ships)
            {
                if (ship == null || ship.Gone || !NpcActivity.IsTag(ship.Spec.eventTag)) continue;
                if (!active.Contains(ship.Spec.eventTag))
                {
                    npcActivityOrders.Remove(ship.Spec.eventTag);
                    ship.Vanish();
                }
                else if (ship.Target != null && ship.Target.Alive) ships[ship.Spec.eventTag] = ship;
            }

            Vector3 station = traffic.StationPosition;
            Vector3 gate = level.Layout.hasJumpgate ? OrbitLayout.ToUnity(level.Layout.Place(level.Layout.jumpgate)) :
                station + Vector3.forward * 6000f;
            Vector3 direction = (gate - station).normalized;
            if (direction.sqrMagnitude < 0.5f) direction = Vector3.forward;
            Vector3 lateral = Vector3.Cross(Vector3.up, direction).normalized;
            if (lateral.sqrMagnitude < 0.5f) lateral = Vector3.right;

            bool spawned = false;
            foreach (var view in roster)
            {
                if (ships.ContainsKey(view.Tag) || NetProxy.Live.Exists(x => x != null && x.IsSpawned &&
                    x.Station == Station && x.EventTag == view.Tag)) continue;
                var lane = lateral * ((view.Slot % 16 - 8) * 260f) + Vector3.up * (350f + view.Slot / 16 * 170f);
                Vector3 anchor = view.Job == NpcActivity.Task.Arriving ? gate : station + direction * 2400f;
                if (view.Ambient == 0 && !view.Patrol && (view.Job == NpcActivity.Task.Mining || view.Job == NpcActivity.Task.Returning) &&
                    level.Layout.asteroidCount > 0)
                    anchor = OrbitLayout.ToUnity(level.Layout.Place(level.Layout.asteroidCentre));
                Vector3 at = anchor + direction * (view.Role * 450f) + lane;
                var route = new Route(true);
                route.points.Add(level.Layout.Unplace(GamePosition(at)));
                route.points.Add(level.Layout.Unplace(GamePosition(at + direction * 950f + lateral * 650f)));
                route.points.Add(level.Layout.Unplace(GamePosition(at + direction * 450f - lateral * 650f)));

                var npc = traffic.Adopt(new SpawnSpec
                {
                    group = view.Ambient == NpcActivity.AmbientJob.Haul ? NpcGroup.Freighter :
                        view.Ambient == NpcActivity.AmbientJob.Raid ? NpcGroup.Raider : NpcGroup.Special,
                    freighter = view.Ambient == NpcActivity.AmbientJob.Haul,
                    race = view.Race, ship = view.Ship, eventTag = view.Tag,
                    name = view.Name, position = level.Layout.Unplace(GamePosition(at)), route = route, noLoot = true
                }, Quaternion.LookRotation(direction), view.Hull / 100f);
                if (npc != null)
                {
                    ships[view.Tag] = npc;
                    spawned = true;
                    if (localFreight) npc.Target.Died += _ => LocalNpcActivity.Observe(npc, Station, true);
                }
            }

            var interceptedPatrols = ApplyNpcRaidInterventions(roster, ships);
            foreach (var view in roster)
            {
                if (!ships.TryGetValue(view.Tag, out var ship)) continue;
                if (view.Ambient != 0 || view.Role == 2 || interceptedPatrols.Contains(view.Tag)) continue;
                ships.TryGetValue(view.Leader, out var leader);
                if (view.Role == 1 && leader != null && ship.Order?.leader != leader.transform)
                    ship.SetOrder(new NpcOrder { kind = NpcOrder.Kind.Follow, leader = leader.transform, fight = true });
                if (view.Role == 0 && view.Job == NpcActivity.Task.Mining && !view.Patrol)
                {
                    AssignNpcMining(ship);
                    continue;
                }
                if (view.Role != 0 || (npcActivityOrders.TryGetValue(view.Tag, out var current) && current.ship == ship && current.job == view.Job))
                    continue;
                npcActivityOrders[view.Tag] = (ship, view.Job);
                if (view.Job == NpcActivity.Task.Mining) continue;
                var travel = new NpcOrder { kind = NpcOrder.Kind.Move, then = NpcOrder.Then.Hold, speed = 1f };
                travel.points.Add(view.Job != NpcActivity.Task.Arriving
                    ? gate + lateral * 350f
                    : station + direction * 1750f + lateral * 350f);
                ship.SetOrder(travel);
            }
            if (spawned) traffic.ConnectPlayers();
        }

        const float PatrolResponseRangeMetres = 6500f;

        HashSet<int> ApplyNpcRaidInterventions(List<NpcActivityView> roster, Dictionary<int, NpcShip> ships)
        {
            var responding = new HashSet<int>();
            foreach (var view in roster)
            {
                if ((view.Ambient != NpcActivity.AmbientJob.Raid && view.Role != 2) ||
                    !ships.TryGetValue(view.Tag, out var raider) || raider.Hp?.empDisabled == true) continue;

                NpcShip victim = null;
                if (view.Role == 2) ships.TryGetValue(view.Leader, out victim);
                else
                {
                    float best = float.PositiveInfinity;
                    foreach (var other in roster)
                    {
                        bool civilian = other.Ambient == NpcActivity.AmbientJob.Haul || (other.Role == 0 && !other.Patrol);
                        if (!civilian || other.Race == view.Race || !ships.TryGetValue(other.Tag, out var candidate))
                            continue;
                        float gap = (candidate.transform.position - raider.transform.position).sqrMagnitude;
                        if (gap >= best) continue;
                        victim = candidate;
                        best = gap;
                    }
                    foreach (var candidate in level.Traffic.Ships)
                    {
                        if (candidate == null || candidate.Gone || candidate.Race == view.Race ||
                            candidate.Target?.Alive != true || !Modding.ModAdvancedEconomy.IsFreightTag(candidate.Spec.eventTag)) continue;
                        float gap = (candidate.transform.position - raider.transform.position).sqrMagnitude;
                        if (gap >= best) continue;
                        victim = candidate;
                        best = gap;
                    }
                }
                if (victim == null || victim.Race == raider.Race) continue;

                NpcShip patrol = null;
                int patrolTag = 0;
                float distance = PatrolResponseRangeMetres * PatrolResponseRangeMetres;
                foreach (var other in roster)
                {
                    bool combatPatrol = other.Ambient == NpcActivity.AmbientJob.Patrol ||
                        (other.Patrol && (other.Role == 0 || other.Role == 1));
                    if (!combatPatrol || other.Race == view.Race || responding.Contains(other.Tag) ||
                        !ships.TryGetValue(other.Tag, out var candidate) || candidate == victim ||
                        candidate.Hp?.empDisabled == true) continue;
                    float gap = (candidate.transform.position - raider.transform.position).sqrMagnitude;
                    if (gap >= distance) continue;
                    patrol = candidate;
                    patrolTag = other.Tag;
                    distance = gap;
                }

                if (patrol != null)
                {
                    responding.Add(patrolTag);
                    npcActivityOrders.Remove(patrolTag);
                    EngageNpc(patrol, raider);
                }
                EngageNpc(raider, patrol ?? victim);
            }
            return responding;
        }

        static void EngageNpc(NpcShip attacker, NpcShip target)
        {
            if (attacker.Order?.kind != NpcOrder.Kind.Attack || attacker.Order.target != target.Target)
                attacker.SetOrder(new NpcOrder { kind = NpcOrder.Kind.Attack, target = target.Target });
        }

        const float NpcMiningRangeMetres = 650f;
        readonly Dictionary<NpcShip, int> npcMiningAssignments = new Dictionary<NpcShip, int>();
        readonly Dictionary<Transform, (MiningBeamFx effect, float nextChunk)> npcMiningEffects =
            new Dictionary<Transform, (MiningBeamFx, float)>();
        readonly HashSet<Transform> visibleNpcMining = new HashSet<Transform>();
        readonly List<Transform> staleNpcMining = new List<Transform>();

        void AssignNpcMining(NpcShip ship)
        {
            int best = -1;
            float distance = float.PositiveInfinity;
            Vector3 from = ship.Model.position;
            foreach (var pair in asteroids)
            {
                if (pair.Key < 0 || pair.Key >= ushort.MaxValue || !UsableMiningRock(pair.Value)) continue;
                var rock = pair.Value;
                float gap = Mathf.Max(0f, (from - rock.CombatCenter()).magnitude - MiningRockSurface(rock));
                if (gap >= distance) continue;
                best = pair.Key;
                distance = gap;
            }
            if (best < 0) return;
            npcMiningAssignments[ship] = best;
            if (distance < NpcMiningRangeMetres)
            {
                if (ship.Order?.kind == NpcOrder.Kind.Move || ship.Order == null) ship.SetHold();
                return;
            }

            var center = AsteroidAt(best).CombatCenter();
            Vector3 away = (from - center).normalized;
            var approach = new NpcOrder { kind = NpcOrder.Kind.Move, then = NpcOrder.Then.Hold, radius = 1600f, speed = 1f };
            approach.points.Add(center + away * (MiningRockSurface(AsteroidAt(best)) + NpcMiningRangeMetres * 0.5f));
            ship.SetOrder(approach);
        }

        static float MiningRockSurface(Target rock) => Mathf.Max(1f, rock.radius * (0.85f / 0.7f));

        static bool UsableMiningRock(Target rock) => rock != null && rock.Alive && rock.isActiveAndEnabled;

        internal ushort NpcMiningAsteroid(NpcShip ship)
        {
            if (!Authority || ship == null || ship.Gone || ship.Target == null || !ship.Target.Alive ||
                ship.Hidden || ship.ScriptRadarHidden || ship.CloakPercent >= 25f || ship.Hp?.empDisabled == true ||
                !npcMiningAssignments.TryGetValue(ship, out int index)) return 0;
            var rock = AsteroidAt(index);
            return UsableMiningRock(rock) && (ship.Model.position - rock.CombatCenter()).magnitude - MiningRockSurface(rock) <= NpcMiningRangeMetres
                ? (ushort)(index + 1) : (ushort)0;
        }

        void LateUpdate()
        {
            if (level == null) return;
            visibleNpcMining.Clear();
            foreach (var pair in npcMiningAssignments)
            {
                ushort index = NpcMiningAsteroid(pair.Key);
                if (index != 0) DrawNpcMining(pair.Key.Model, pair.Key.Spec.ship, AsteroidAt(index - 1));
            }
            foreach (var proxy in NetProxy.Live)
            {
                if (proxy == null || proxy.IsOwner || !proxy.IsSpawned || proxy.Station != Station ||
                    !NpcActivity.IsTag(proxy.EventTag) || !proxy.ScanVisible || proxy.Status.miningAsteroid == 0) continue;
                var spec = proxy.Spec?.spec;
                if (spec != null) DrawNpcMining(proxy.MiningModel, spec.ship, AsteroidAt(proxy.Status.miningAsteroid - 1));
            }

            staleNpcMining.Clear();
            foreach (var pair in npcMiningEffects)
                if (!visibleNpcMining.Contains(pair.Key)) staleNpcMining.Add(pair.Key);
            foreach (var model in staleNpcMining)
            {
                var effect = npcMiningEffects[model].effect;
                if (effect != null) Destroy(effect.gameObject);
                npcMiningEffects.Remove(model);
            }
        }

        void DrawNpcMining(Transform model, int hull, Target rock)
        {
            if (model == null || !UsableMiningRock(rock)) return;
            Vector3 center = rock.CombatCenter();
            Vector3 delta = model.position - center;
            if (delta.sqrMagnitude < 0.001f || delta.magnitude - MiningRockSurface(rock) > NpcMiningRangeMetres + 100f) return;
            Vector3 normal = delta.normalized;
            Vector3 contact = center + normal * Mathf.Min(MiningRockSurface(rock), delta.magnitude * 0.9f);
            visibleNpcMining.Add(model);
            if (!npcMiningEffects.TryGetValue(model, out var fx) || fx.effect == null)
            {
                var anchor = new GameObject("NPC mining beam");
                anchor.transform.SetParent(model, false);
                var effect = anchor.AddComponent<MiningBeamFx>();
                effect.SetupNpc(model, level.Database, hull);
                fx = (effect, Time.time + 0.75f);
            }
            fx.effect.Aim(contact - normal * 2f, contact, normal, true);
            if (Time.time >= fx.nextChunk)
            {
                fx.effect.Launch(rock, contact, normal, -1, false);
                fx.nextChunk = Time.time + 2f;
            }
            npcMiningEffects[model] = fx;
        }

        float siegeRequestAt;
        void FollowSiege(NetState state)
        {
            var me = NetPlayer.Local;
            bool confirmed = Authority && me != null && me.InSpace && me.Station == Station &&
                NetState.RunnerOf(Station) == me;
            if (!confirmed || level.Leaving || level.DockedInOrbit)
            {
                level.Siege?.SuspendNetworkSiege();
                siegeRequestAt = 0f;
                return;
            }
            if (level.Siege != null && (!level.Siege.Active || level.Siege.Running)) return;
            if (NetKaamoInstances.Physical(Station) != KaamoClub.Station && !PirateHold.Marked(Station, level.Layout.systemIndex)) return;
            if (Time.unscaledTime < siegeRequestAt) return;
            siegeRequestAt = Time.unscaledTime + 1f;
            state.RequestSiegeStateRpc(Station, level.Siege != null && level.Siege.Active, Session.IsExtreme ? 8 : 6);
        }

        internal void ReceiveSiegeState(int station, bool initial, bool won, int fighterCount, ulong[] survivors)
        {
            var me = NetPlayer.Local;
            if (station != Station || !Authority || me == null || !me.InSpace ||
                NetState.RunnerOf(Station) != me || level.Leaving || level.DockedInOrbit) return;
            if (won) { level.Siege?.OnRemoteWin(); return; }
            if (level.Siege != null && (!level.Siege.Active || level.Siege.Running)) return;
            var ships = new List<NpcShip>();
            foreach (ulong id in survivors)
            {
                var manager = Unity.Netcode.NetworkManager.Singleton;
                if (manager == null || !manager.SpawnManager.SpawnedObjects.TryGetValue(id, out var obj)) return;
                var proxy = obj.GetComponent<NetProxy>();
                if (proxy == null || !proxy.IsOwner) return;
                if (!proxy.FlyingNow) continue;
                if (proxy.BoundShip == null) return; // adoption not finished; request a fresh list next second
                ships.Add(proxy.BoundShip);
            }
            level.EnsureNetworkSiege().BeginNetworkSiege(initial, ships, fighterCount);
        }

        /// <summary>How long a squad mission's own ships wait for FreelanceOrbit's promotion (with their roles) before they
        /// are rebuilt as plain ships.</summary>
        const float MissionPromotionSeconds = 5f;
        readonly Dictionary<NetProxy, float> handedSince = new Dictionary<NetProxy, float>();
        readonly List<NetProxy> handed = new List<NetProxy>();

        /// <summary>The objects the server handed this player (their game left the orbit, NetState.HandOver), every kind:
        /// each rebuilt from its description where its copy is drawn here, at the copy's speed, with its hull, cargo,
        /// waypoint, sleep, EMP and the players it was after, driving the same proxy on (so the others see no change). A
        /// capital ship first, then its parts: the parts its creation makes again (turrets, subsystems) take the old parts'
        /// proxies, one already destroyed stays destroyed. A dying ship finishes dying, a wreck stays one (kept as they are).</summary>
        void AdoptHandedOver()
        {
            if (level.Traffic == null) return;
            handed.Clear();
            float now = Time.unscaledTime;
            var proxies = FindObjectsByType<NetProxy>();
            foreach (var proxy in proxies)
            {
                if (!proxy.IsSpawned || !proxy.HandedOver || !proxy.Orphan || proxy.Kept || proxy.Adopted || proxy.Station != Station) continue;
                if (!handedSince.ContainsKey(proxy)) handedSince[proxy] = now;
                // A squad mission's ships while this game follows that mission: its promotion takes them with their roles.
                if (level.FreelanceOrbit != null && (proxy.IsMissionShip || proxy.IsJunk) && now - handedSince[proxy] < MissionPromotionSeconds) continue;
                handed.Add(proxy);
            }
            if (handed.Count == 0) return;
            bool awaitingDescriptions = handed.Exists(other => other.Life == NetProxy.Flying && !other.IsJunk && other.Spec == null);
            // Hosts before their parts (a part's spec points at its host's).
            handed.Sort((a, b) => Depth(a).CompareTo(Depth(b)));
            var built = new Dictionary<ulong, NpcShip>();
            var taken = new HashSet<NetProxy>();
            bool adopted = false;
            foreach (var proxy in handed)
            {
                if (taken.Contains(proxy)) continue;
                var p = proxy.Spec;
                // Dying, dead or a wreck: as it is (its owner here finishes the death; a wreck stays where it is).
                if (proxy.Life != NetProxy.Flying) { handedSince.Remove(proxy); proxy.KeepAsIs(); continue; }
                if (p == null && !proxy.IsJunk)
                {
                    // The description can arrive after ownership. Keep trying rather
                    // than permanently marking a live ship as a non-simulated wreck.
                    if (now - handedSince[proxy] >= 5f)
                    {
                        Debug.LogWarning($"[OrbitHandoff] station={Station}, proxy={proxy.NetworkObjectId}: awaiting ship description");
                        handedSince[proxy] = now;
                    }
                    continue;
                }
                if (awaitingDescriptions && !proxy.IsJunk) continue;
                handedSince.Remove(proxy);
                var at = GamePosition(proxy.ShownPosition);
                if (proxy.IsJunk)
                {
                    proxy.Bind(TakeJunk(p != null ? p.junkKind : 0, proxy.ShownPosition, proxy.ShownRotation));
                    continue;
                }
                if (p.spec == null || p.wingman) { proxy.KeepAsIs(); continue; }
                var spec = proxy.AdoptSpec(at);
                spec.capitalHost = SpecOf(built, p.hostRef);
                spec.battleFoe = SpecOf(built, p.foeRef);
                spec.routeAround = SpecOf(built, p.aroundRef);
                spec.escortLeader = SpecOf(built, p.escortRef);
                if (p.escortRef != 0 && spec.escortLeader == null)
                {
                    var leader = System.Array.Find(proxies, x => x != proxy && x.IsSpawned && x.NetworkObjectId == p.escortRef
                        && x.Station == Station && x.Life == NetProxy.Flying && !x.Kept && !x.Adopted);
                    if (leader != null)
                    {
                        if (leader.BoundShip == null) continue;   // ownership can arrive in a later transfer
                        spec.escortLeader = leader.BoundShip.Spec;
                    }
                }
                if (spec.capitalHost == null) spec.capitalPart = spec.capitalPart && p.hostRef == 0;   // its host is gone: a ship of its own
                int before = level.Traffic.Ships.Count;
                var st = proxy.Status;
                var ship = level.Traffic.Adopt(spec, proxy.ShownRotation, st.HullFraction);
                Restore(ship, proxy, p);
                built[proxy.NetworkObjectId] = ship;
                requestedShips.Add(level.Traffic.Ships.IndexOf(ship));   // its proxy is this one (no new spawn)
                proxy.Bind(ship);
                if (ship.Spec.siegeMember && level.Siege?.Running == true) level.Siege.RegisterTransferred(ship);
                adopted = true;
                // The parts its creation made again (a fighter turret, a mod capital ship's subsystems): the old parts' proxies.
                for (int i = before; i < level.Traffic.Ships.Count; i++)
                {
                    var part = level.Traffic.Ships[i];
                    if (part == null || part == ship) continue;
                    NetProxy match = null;
                    float best = float.MaxValue;
                    foreach (var other in handed)
                    {
                        var op = other.Spec;
                        if (taken.Contains(other) || other == proxy || op == null || op.hostRef != proxy.NetworkObjectId || op.model != (part.ModelPath ?? "")) continue;
                        float d = (other.ShownPosition - part.transform.position).sqrMagnitude;
                        if (d < best) { best = d; match = other; }
                    }
                    if (match != null)
                    {
                        taken.Add(match);
                        handedSince.Remove(match);
                        if (match.Life != NetProxy.Flying) { part.Vanish(); match.KeepAsIs(); continue; }
                        var ms = match.Status;
                        if (part.Hp != null && part.Hp.maxHull > 0) part.SetHull(Mathf.Clamp(Mathf.RoundToInt(part.Hp.maxHull * ms.HullFraction), 1, part.Hp.maxHull), false);
                        Restore(part, match, match.Spec);
                        built[match.NetworkObjectId] = part;
                        requestedShips.Add(i);
                        match.Bind(part);
                    }
                    // Destroyed before the handover (it had a proxy like every shown part): it stays destroyed.
                    else if (!part.LocalOnly && !string.IsNullOrEmpty(part.ModelPath)) part.Vanish();
                }
            }
            if (adopted) level.Traffic.ConnectPlayers();   // Level::connectPlayers: the adopted ships' enemy lists
        }

        /// <summary>Tests (MultiplayerSessionTests): this game hands its whole orbit to itself as if another game had run it
        /// and left: every ship and junk let go (the proxies kept as copies at their last poses, marked handed over), every
        /// crate a copy again; AdoptHandedOver and the crates' takeover then rebuild them.</summary>
        internal void SimulateHandOverForTest()
        {
            foreach (var proxy in FindObjectsByType<NetProxy>())
            {
                if (!proxy.IsSpawned || !proxy.IsOwner || proxy.Station != Station) continue;
                var ship = proxy.BoundShip;
                if (ship != null) { proxies.Remove(ship); requestedShips.Remove(level.Traffic.Ships.IndexOf(ship)); }
                proxy.ReleaseForTest();
                proxy.MarkHandedOver();
            }
            foreach (var pair in new List<KeyValuePair<Crate, NetCrate>>(netCrates))
            {
                if (pair.Key == null || pair.Value == null) continue;
                ForgetCrate(pair.Key);
                pair.Key.remote = true;
            }
        }

        static int Depth(NetProxy p)
        {
            var s = p.Spec;
            return s == null ? 0 : (s.escortRef != 0 ? 4 : 0) + (s.hostRef != 0 ? 2 : 0) + (s.foeRef != 0 || s.aroundRef != 0 ? 1 : 0);
        }

        static SpawnSpec SpecOf(Dictionary<ulong, NpcShip> built, ulong proxyId) =>
            proxyId != 0 && built.TryGetValue(proxyId, out var s) && s != null ? s.Spec : null;

        static Vector3 GamePosition(Vector3 unity) => new Vector3(unity.x, unity.y, -unity.z) / OrbitLayout.MetersPerUnit;

        /// <summary>A rebuilt ship as it was in the old game: the players it was after, its cargo, speed, waypoint, sleep,
        /// EMP and (a capital ship) its waves.</summary>
        static void Restore(NpcShip ship, NetProxy proxy, ProxySpec p)
        {
            proxy.RestoreShield(ship);
            var st = proxy.Status;
            foreach (var id in proxy.Aggressors) ship.aggressors.Add(id);   // still hostile to whom it was
            if (p != null && p.cargo != null && p.spec != null &&
                (Modding.ModAdvancedEconomy.IsFreightTag(p.spec.eventTag) || (!p.spec.noLoot && p.spec.lootItem < 0)))
            {
                var cargo = new List<ItemStack>();
                foreach (var c in p.cargo) if (c.amount > 0 && NetGuard.Item(c.item)) cargo.Add(new ItemStack(c.item, c.amount));
                ship.SetLoot(cargo);
            }
            // The copy's speed (Unity m/s) in game units per ms.
            float speed = proxy.ShownVelocity.magnitude / OrbitLayout.MetersPerUnit / 1000f;
            ship.RestoreState(speed, st.routeIndex, st.Has(NetProxyStatus.Asleep), st.Has(NetProxyStatus.Inactive), st.Has(NetProxyStatus.Turned),
                              st.Has(NetProxyStatus.EmpDisabled), st.empMs * 100f);
            if (p != null && (p.capitalLaunched > 0 || p.capitalProvoked)) ship.GetComponent<CapitalShip>()?.Restore(p.capitalLaunched, p.capitalProvoked);
            if (p != null && p.spec != null && p.spec.derelict && !st.Has(NetProxyStatus.Hackable)) ship.DockingType = 0;   // hacked before the handover
        }

        // ---- derelict freighters (Settings.DerelictWrecks) --------------------------------------------------------------

        readonly Dictionary<NetProxy, NpcShip> derelictStandIns = new Dictionary<NetProxy, NpcShip>();
        readonly HashSet<NetProxy> derelictReported = new HashSet<NetProxy>();
        readonly List<NetProxy> derelictDone = new List<NetProxy>();
        float derelictTimer;

        /// <summary>Another game's derelict freighter is hacked here too: object docking takes this game's own ships
        /// (ObjectDocking), so each open one (NetProxy.OpenDerelict) gets a hidden stand-in of this game at its copy's pose,
        /// like a follower's mining plant (FreelanceOrbit). Hacked here (Traffic.OnHackWon: this player's crate), the owner's
        /// wreck closes for everyone (NetProxy.ReportHacked); once it is closed, gone or handed to this game the stand-in
        /// goes, after the player has undocked. A blueprint wreck (NetProxy.OpenBlueprintWreck) likewise, but each player's
        /// own: open here while this player hasn't its blueprint, whatever its owner did, and no word to the owner.</summary>
        void UpdateDerelictStandIns()
        {
            if (level == null || level.Traffic == null || (derelictTimer -= Time.unscaledDeltaTime) > 0f) return;
            derelictTimer = ScanSeconds;
            foreach (var proxy in FindObjectsByType<NetProxy>())
            {
                if (!OpenWreck(proxy) || proxy.Station != Station || derelictStandIns.ContainsKey(proxy)) continue;
                var spec = proxy.AdoptSpec(GamePosition(proxy.ShownPosition));
                spec.dockingType = ObjectDocking.Hackable;   // (a blueprint wreck its owner had found is closed there)
                var standIn = level.Traffic.Adopt(spec, proxy.ShownRotation, 1f);
                standIn.LocalOnly = true;   // never a proxy of its own
                foreach (var r in standIn.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
                derelictStandIns[proxy] = standIn;
            }
            if (derelictStandIns.Count == 0) return;
            derelictDone.Clear();
            foreach (var pair in derelictStandIns)
            {
                NetProxy proxy = pair.Key;
                NpcShip standIn = pair.Value;
                bool open = OpenWreck(proxy);
                if (standIn != null && open && standIn.DockingType == 0 && proxy.OpenDerelict && derelictReported.Add(proxy)) proxy.ReportHacked();
                if (standIn != null && open) continue;   // (hacked here: until the owner's word arrives)
                if (standIn != null && level.Docking != null && level.Docking.Target == standIn) continue;
                if (standIn != null && !standIn.Gone) { standIn.Vanish(); standIn.gameObject.SetActive(false); }
                derelictDone.Add(proxy);
            }
            foreach (var proxy in derelictDone) { derelictStandIns.Remove(proxy); derelictReported.Remove(proxy); }
        }

        static bool OpenWreck(NetProxy proxy) => proxy != null && (proxy.OpenDerelict || proxy.OpenBlueprintWreck);

        // ---- junk and crates taken over ---------------------------------------------------------------------------

        readonly List<Target> takenJunk = new List<Target>();

        /// <summary>A freelance mission's space junk handed to this game outside that mission (its game left): the same
        /// one-hit, always hostile target (FreelanceOrbit.SpawnJunk), counted for nobody's mission.</summary>
        Target TakeJunk(int kind, Vector3 position, Quaternion rotation)
        {
            var assets = CombatAssets.Load();
            var prefab = assets != null && assets.junk != null && kind >= 0 && kind < assets.junk.Length ? assets.junk[kind] : null;
            var go = prefab != null ? Instantiate(prefab, position, rotation, level.transform) : new GameObject("Junk");
            go.name = "Space junk (taken over)";
            var t = go.AddComponent<Target>();
            t.hp = t.maxHp = 1f;
            t.radius = 600f * OrbitLayout.MetersPerUnit;
            t.race = Standing.Pirate;
            t.hostileToPlayer = true;
            t.destroyedSound = CombatAssets.Pick(assets?.garbageExplosion);
            t.displayName = Target.JunkName;
            t.plateNameOnly = t.plateNoIcon = true;
            t.Died += dead =>
            {
                ShipBurn.ManualBurst(dead.transform.position, 1f, 1600f, 1800f, 500f);   // FreelanceOrbit.SpawnJunk's burst
                Target.RadarObjects.Remove(dead);
            };
            Target.RadarObjects.Add(t);
            takenJunk.Add(t);
            return t;
        }

        /// <summary>NetCrate: a crate handed to this game (its copy made the real crate): kept like this game's own.</summary>
        public void AdoptCrate(NetCrate net, Crate crate)
        {
            if (crate == null || crateIds.ContainsKey(crate)) return;
            int id = nextCrateId++;
            crateIds[crate] = id;
            crates[id] = crate;
            netCrates[crate] = net;
        }

        /// <summary>NetCrate: handed on to another game while still here: its copy again, not this game's.</summary>
        public void ForgetCrate(Crate crate)
        {
            if (crate == null || !crateIds.TryGetValue(crate, out int id)) return;
            crates.Remove(id);
            crateIds.Remove(crate);
            netCrates.Remove(crate);
        }

        /// <summary>This game's ship made from 'spec' (a capital ship's reference), null = none.</summary>
        public NpcShip ShipOf(SpawnSpec spec)
        {
            var ships = level != null && level.Traffic != null ? level.Traffic.Ships : null;
            return spec == null || ships == null ? null : ships.Find(x => x != null && x.Spec == spec);
        }

        /// <summary>This player's own proxies of this orbit left from an earlier visit (or spawned after their ship went): they
        /// go. Only this orbit's: the ones left in the orbit just flown out of (a planet / gate / Khador jump) are the server's
        /// to hand to the players still there (NetState.HandOver), else its sweep removes them; dropped here at once, every
        /// ship there vanished before it could. Not one handed to this player and not rebuilt yet (AdoptHandedOver).</summary>
        void DropOwnStale(NetState state)
        {
            ulong me = NetGame.LocalId;
            foreach (var proxy in FindObjectsByType<NetProxy>())
                if (proxy.IsSpawned && proxy.IsOwner && proxy.Creator == me && proxy.Station == Station && proxy.Orphan && !proxy.Adopted && !proxy.HandedOver && !proxy.Kept)
                    state.DespawnRpc(proxy.NetworkObjectId);
        }

        void ScanShips(NetState state)
        {
            var ships = level.Traffic != null ? level.Traffic.Ships : null;
            if (ships == null) return;
            for (int i = 0; i < ships.Count; i++)
            {
                var ship = ships[i];
                bool alive = ship != null && !ship.Gone && !ship.LocalOnly && !string.IsNullOrEmpty(ship.ModelPath);
                if (alive && requestedShips.Add(i)) state.SpawnProxyRpc(Station, i);
                if (alive || !requestedShips.Contains(i)) continue;
                // Gone (dead after its explosion, jumped out): its proxy goes; a relaunch asks for a new one.
                if (ship != null && proxies.TryGetValue(ship, out var proxy))
                {
                    if (proxy != null && proxy.IsSpawned) state.DespawnRpc(proxy.NetworkObjectId);
                    proxies.Remove(ship);
                    requestedShips.Remove(i);
                }
            }
        }

        void ScanJunk(NetState state)
        {
            // Junk taken over from another game: its proxy goes a moment after it was destroyed.
            for (int i = takenJunk.Count - 1; i >= 0; i--)
            {
                var t = takenJunk[i];
                if (t != null && t.Alive) continue;
                if (t != null && !junkDeadSince.TryGetValue(t, out float dead)) { junkDeadSince[t] = Time.unscaledTime; continue; }
                if (t != null && Time.unscaledTime - junkDeadSince[t] < 1.5f) continue;
                if (t != null && junkProxies.TryGetValue(t, out var jp))
                {
                    if (jp != null && jp.IsSpawned) state.DespawnRpc(jp.NetworkObjectId);
                    junkProxies.Remove(t);
                }
                takenJunk.RemoveAt(i);
            }
            var junk = level.FreelanceOrbit != null ? level.FreelanceOrbit.Junk : null;
            if (junk == null) return;
            for (int i = 0; i < junk.Count; i++)
            {
                var t = junk[i];
                if (t != null && t.Alive && requestedJunk.Add(i)) state.SpawnProxyRpc(Station, JunkBase + i);
                if (t != null && t.Alive) continue;
                // Destroyed: its proxy goes a moment later (the others see the explosion first).
                if (t == null || !junkProxies.TryGetValue(t, out var proxy)) continue;
                if (!junkDeadSince.TryGetValue(t, out float since)) { junkDeadSince[t] = Time.unscaledTime; continue; }
                if (Time.unscaledTime - since < 1.5f) continue;
                if (proxy != null && proxy.IsSpawned) state.DespawnRpc(proxy.NetworkObjectId);
                junkProxies.Remove(t);
            }
        }

        void ScanCrates(NetState state)
        {
            foreach (var crate in FindObjectsByType<Crate>(FindObjectsInactive.Exclude))
            {
                // A crate made by a cargo steal is the stealer's already (pulled at once, the ship keeps the rest): not shared.
                if (crate.remote || crate.Stolen || crateIds.ContainsKey(crate)) continue;
                int id = nextCrateId++;
                crateIds[crate] = id;
                crates[id] = crate;
                state.SpawnCrateRpc(Station, id);
            }
            List<Crate> gone = null;
            foreach (var pair in crateIds) if (pair.Key == null) (gone ??= new List<Crate>()).Add(pair.Key);
            if (gone == null) return;
            foreach (var crate in gone)
            {
                crates.Remove(crateIds[crate]);
                crateIds.Remove(crate);
                if (netCrates.TryGetValue(crate, out var net))
                {
                    if (net != null && net.IsSpawned) state.DespawnRpc(net.NetworkObjectId);
                    netCrates.Remove(crate);
                }
            }
        }
    }
}
