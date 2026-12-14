// NetStateOrbits.cs
// NetState: who runs each orbit, hits, asteroids, the orbit authority's objects, a hangar's NPC ships (part of the partial NetState; its fields are in NetState.cs).

using System.Collections.Generic;
using GoF2Remake.Data;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using GoF2Remake.Events;

namespace GoF2Remake.Multiplayer
{
    public partial class NetState
    {
        /// <summary>Server, every RunnerSeconds: one player runs each orbit someone flies in. The runner stays while they fly
        /// there; when they leave (dock, jump, disconnect) the next one is picked: a player whose game built the traffic (the
        /// first to arrive; of two at once the lower client id, the other stands down, NetOrbit), else the lowest client id.
        /// The ships the old runner's game ran are handed to the new one (HandOver), so nothing vanishes in between.</summary>
        void UpdateOrbitRunners()
        {
            if ((runnerTimer -= Time.unscaledDeltaTime) > 0f) return;
            runnerTimer = RunnerSeconds;
            var here = new Dictionary<int, List<NetPlayer>>();
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                p.ObservePirateOrbit();
                if (!p.InSpace || p.Station < 0) continue;
                if (!here.TryGetValue(p.Station, out var list)) here[p.Station] = list = new List<NetPlayer>();
                list.Add(p);
            }
            List<int> empty = null;
            foreach (int orbit in orbitRunners.Keys) if (!here.ContainsKey(orbit)) (empty ??= new List<int>()).Add(orbit);
            if (empty != null) foreach (int orbit in empty)
            {
                randomEvents.Remove(orbit);
                orbitRunners.Remove(orbit);   // its objects go with the sweep
                siegeGrants.Remove(orbit);
                siegeFighterCounts.Remove(orbit);
                siegeObserved.Remove(orbit);
                siegeWins.Remove(orbit);
                if (NetKaamoInstances.Reserved(orbit)) { destroyed.Remove(orbit); emptySince.Remove(orbit); }
            }
            foreach (var pair in here)
            {
                NetPlayer runner = null;
                if (orbitRunners.TryGetValue(pair.Key, out ulong id))
                    foreach (var p in pair.Value) if (p.OwnerClientId == id) { runner = p; break; }
                if (runner != null) continue;
                foreach (var p in pair.Value)
                    if (p.OrbitAuthority && (runner == null || p.OwnerClientId < runner.OwnerClientId)) runner = p;
                if (runner == null)
                    foreach (var p in pair.Value)
                        if (runner == null || p.OwnerClientId < runner.OwnerClientId) runner = p;
                if (randomEvents.TryGetValue(pair.Key, out var active) && active.runner != runner.OwnerClientId)
                    randomEvents.Remove(pair.Key);
                orbitRunners[pair.Key] = runner.OwnerClientId;
            }
            foreach (var p in NetPlayer.All)
            {
                if (p == null || !p.IsSpawned) continue;
                bool active = p.InSpace && orbitRunners.TryGetValue(p.Station, out ulong id) && id == p.OwnerClientId;
                int orbit = active ? p.Station : -1;
                p.SetRunsOrbit(orbit, active);
            }
            // HandOver uses the current object list populated by UpdateInterest.
            UpdateInterest();
            HandOver(here);
        }

        /// <summary>Server: an orbit's NetProxy / NetCrate objects only for the players flying there and their owner
        /// (NetInterest): a player arriving gets them spawned with their state and the server's last pose (OnSynchronize),
        /// one leaving has them despawned. Before, every player of the session got every orbit's objects and updates.</summary>
        void UpdateInterest()
        {
            var manager = NetworkManager;
            interestObjects.Clear();
            interestObjects.AddRange(manager.SpawnManager.SpawnedObjectsList);
            foreach (var obj in interestObjects)
            {
                if (obj == null || !obj.IsSpawned) continue;
                var proxy = obj.GetComponent<NetProxy>();
                var crate = proxy == null ? obj.GetComponent<NetCrate>() : null;
                if (proxy == null && crate == null) continue;
                int station = proxy != null ? proxy.Station : crate.Station;
                foreach (ulong client in manager.ConnectedClientsIds)
                {
                    if (client == NetworkManager.ServerClientId) continue;   // the host has everything
                    bool want = NetInterest.Sees(client, obj.OwnerClientId, station), has = obj.IsNetworkVisibleTo(client);
                    if (want == has) continue;
                    try
                    {
                        if (want) obj.NetworkShow(client);
                        else obj.NetworkHide(client);
                    }
                    catch (System.Exception e) { Debug.LogWarning($"NetState: showing object {obj.NetworkObjectId} to {client}: {e.Message}"); }
                }
            }
        }

        readonly List<NetworkObject> interestObjects = new List<NetworkObject>();
        readonly Dictionary<ulong, float> handOverWait = new Dictionary<ulong, float>();
        /// <summary>Server: every orbit object (NetProxy: ships, fixed objects, turrets, capital ships and their parts, junk,
        /// wrecks; NetCrate) whose game left its orbit (docked, jumped, disconnected: the host holds those) goes to the orbit's
        /// runner, which rebuilds it from its description where it is and drives the same proxy from then on
        /// (NetOrbit.AdoptHandedOver, NetCrate's takeover), so the players still there see no change. Not a player's wingmen
        /// (they go with their player, the sweep); a squad mission's ships wait a moment for a squadmate's promotion.</summary>
        void HandOver(Dictionary<int, List<NetPlayer>> here)
        {
            if (orbitRunners.Count == 0) return;
            float now = Time.unscaledTime;
            foreach (var obj in interestObjects)
            {
                if (obj == null || !obj.IsSpawned) continue;
                var proxy = obj.GetComponent<NetProxy>();
                var crate = proxy == null ? obj.GetComponent<NetCrate>() : null;
                if ((proxy == null && crate == null) || (crate != null && crate.IsBountyDrop)) continue;
                int station = proxy != null ? proxy.Station : crate.Station;
                if (!orbitRunners.TryGetValue(station, out ulong runner) || !here.TryGetValue(station, out var players)) continue;
                bool siege = proxy?.Spec?.spec?.siegeMember == true;
                if (siege) siegeObserved.Add(station);
                bool ownerHere = players.Exists(p => p.OwnerClientId == obj.OwnerClientId) &&
                    (!siege || obj.OwnerClientId == runner);
                // A co-op story level's ship: the leader's level left with it (the crew there sees the level end).
                if (proxy != null && proxy.IsStoryShip && !ownerHere && proxy.Creator == obj.OwnerClientId)
                {
                    staleSince.Remove(obj.NetworkObjectId);
                    obj.Despawn();
                    continue;
                }
                // A disconnected player's object the host inherited while flying there: its game has no ship for it.
                bool inherited = proxy != null && proxy.InheritedOwnership;
                bool mission = proxy != null && (proxy.IsMissionShip || proxy.IsJunk) && players.Exists(p => NetSquad.SameClient(proxy.Creator, p));
                float waited = mission && handOverWait.TryGetValue(obj.NetworkObjectId, out float since) ? now - since : 0f;
                var act = NetHandOverRule.Decide(ownerHere, crate != null, inherited, proxy != null && proxy.IsWingman, proxy == null || proxy.HandOverable, mission, waited);
                if (act == NetHandOverRule.Act.Wait && !handOverWait.ContainsKey(obj.NetworkObjectId)) handOverWait[obj.NetworkObjectId] = now;
                if (act != NetHandOverRule.Act.HandOver) continue;   // its game runs it, a squadmate's promotion, or the sweep's
                handOverWait.Remove(obj.NetworkObjectId);
                try
                {
                    if (proxy != null) proxy.MarkHandedOver();
                    if (obj.OwnerClientId != runner)
                    {
                        if (runner != NetworkManager.ServerClientId && !obj.IsNetworkVisibleTo(runner)) obj.NetworkShow(runner);
                        obj.ChangeOwnership(runner);
                    }
                    proxy?.ExpectOwner(runner);
                    staleSince.Remove(obj.NetworkObjectId);
                }
                catch (System.Exception e)
                {
                    // One failed transfer must not prevent the rest of the orbit being handed over.
                    // Keep the old expected owner so the next sweep retries the transfer.
                    Debug.LogWarning($"[OrbitHandoff] station={station}, object={obj.NetworkObjectId}, runner={runner}: {e.Message}");
                }
            }
        }
        /// <summary>Server: 'shooter' hit the network object 'target' (a NetPlayer or a NetProxy) now.</summary>
        internal void NoteHit(ulong target, ulong shooter)
        {
            if (IsServer) hits[(target, shooter)] = Time.unscaledTime;
        }
        /// <summary>Server: 'shooter' hit 'target' within the last 'seconds'.</summary>
        internal bool HitRecently(ulong target, ulong shooter, float seconds) =>
            hits.TryGetValue((target, shooter), out float t) && Time.unscaledTime - t <= seconds;
        const float BountyCombatTimeout = NetAggression.HostileSeconds;
        readonly Dictionary<(ulong first, ulong second), (ulong aggressor, int station, float lastHit)> bountyCombat =
            new Dictionary<(ulong, ulong), (ulong, int, float)>();

        static (ulong first, ulong second) BountyCombatKey(NetPlayer a, NetPlayer b)
        {
            ulong first = a.NetworkObjectId, second = b.NetworkObjectId;
            return first < second ? (first, second) : (second, first);
        }

        internal void NoteBountyCombatHit(NetPlayer target, NetPlayer by)
        {
            if (!IsServer || !NetProfiles.Enabled || !Modding.ModPvpPiracy.Enabled) return;
            var key = BountyCombatKey(target, by);
            float now = Time.unscaledTime;
            if (!bountyCombat.TryGetValue(key, out var combat) || combat.station != target.Station || now - combat.lastHit > BountyCombatTimeout)
                combat = (by.NetworkObjectId, target.Station, now);
            combat.lastHit = now;
            bountyCombat[key] = combat;
        }

        bool ConsumeBountyCombat(NetPlayer victim, NetPlayer killer, out bool initiated)
        {
            var key = BountyCombatKey(victim, killer);
            bool registeredDeath = bountyCombat.TryGetValue(key, out var combat) &&
                combat.station == victim.Station && Time.unscaledTime - combat.lastHit <= BountyCombatTimeout;
            initiated = registeredDeath && combat.aggressor == killer.NetworkObjectId;
            if (!registeredDeath) return false;
            // The same hit evidence cannot support another bounty report, even with a different killer.
            var ended = new List<(ulong, ulong)>();
            foreach (var pair in bountyCombat.Keys)
                if (pair.first == victim.NetworkObjectId || pair.second == victim.NetworkObjectId) ended.Add(pair);
            foreach (var pair in ended) bountyCombat.Remove(pair);
            return true;
        }

        void PruneBountyCombat(float now)
        {
            if (bountyCombat.Count == 0) return;
            var expired = new List<(ulong, ulong)>();
            foreach (var pair in bountyCombat)
                if (now - pair.Value.lastHit > BountyCombatTimeout) expired.Add(pair.Key);
            foreach (var pair in expired) bountyCombat.Remove(pair);
        }

        /// <summary>Server: every player who hit 'target' within the last 'seconds' (assists, NetCareer.GiveAssists).</summary>
        internal List<ulong> RecentShooters(ulong target, float seconds)
        {
            var list = new List<ulong>();
            float now = Time.unscaledTime;
            foreach (var kv in hits) if (kv.Key.target == target && now - kv.Value <= seconds) list.Add(kv.Key.shooter);
            return list;
        }
        // ---- asteroids --------------------------------------------------------------------------------------
        /// <summary>A player destroyed asteroid 'index' of 'station' (shot, mined, rammed): only a player flying there (else
        /// one client could empty every field of the session).</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void AsteroidDestroyedRpc(int station, int index, bool mined, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Asteroid)) return;
            if (index < 0 || index >= MaxAsteroids || !NetGuard.InOrbit(client, station)) { NetRateLimit.Reject(client, $"asteroid {index} of orbit {station}"); return; }
            if (!destroyed.TryGetValue(station, out var set)) destroyed[station] = set = new HashSet<int>();
            var by = NetSquad.Find(client);
            if (!set.Add(index)) return;
            string name = by != null ? by.DisplayName : "";
            if (NetKaamoInstances.Reserved(station))
            {
                foreach (var p in NetPlayer.All)
                    if (p != null && p.IsSpawned && p.InSpace && p.Station == station)
                        AsteroidGonePrivateRpc(station, index, name, mined, RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
            }
            else AsteroidGoneRpc(station, index, name, mined);
        }
        /// <summary>'by': the pilot who destroyed it, 'mined': drilled out (else shot / rammed): a miner's message (Mining).</summary>
        [Rpc(SendTo.Everyone, InvokePermission = RpcInvokePermission.Server)]
        void AsteroidGoneRpc(int station, int index, string by, bool mined) => NetOrbit.Current?.OnAsteroidGone(station, index, by, mined);
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void AsteroidGonePrivateRpc(int station, int index, string by, bool mined, RpcParams rpc = default) =>
            NetOrbit.Current?.OnAsteroidGone(station, index, by, mined);
        /// <summary>A player arrived in 'station': the asteroids already gone there.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestDestroyedRpc(int station, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Request) || !NetGuard.Orbit(station) || !NetKaamoInstances.MayRequest(client, station)) return;
            var list = destroyed.TryGetValue(station, out var set) ? new List<int>(set).ToArray() : new int[0];
            DestroyedListRpc(station, list, RpcTarget.Single(client, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void DestroyedListRpc(int station, int[] indices, RpcParams rpc = default) => NetOrbit.Current?.OnDestroyedList(station, indices);
        /// <summary>An orbit authority shows its ship 'localId' (NetOrbit's list) of 'station' to the others.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SpawnProxyRpc(int station, int localId, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            RequestSpawn(rpc.Receive.SenderClientId, station, localId, false);
        }
        /// <summary>An orbit authority shows its crate 'localId' of 'station' to the others.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SpawnCrateRpc(int station, int localId, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            RequestSpawn(rpc.Receive.SenderClientId, station, localId, true);
        }
        /// <summary>A spawn request: limited per client (a flood of objects for everyone), only for the orbit the sender flies
        /// in (no objects planted in other orbits), at most MaxProxies / MaxCrates owned at once.</summary>
        void RequestSpawn(ulong client, int station, int localId, bool crate)
        {
            if (!NetRateLimit.Allow(client, crate ? NetRateLimit.Kind.CrateSpawn : NetRateLimit.Kind.ProxySpawn)) return;
            if (localId < 0 || !NetGuard.Orbit(station) || !NetKaamoInstances.MayRequest(client, station) || NetSquad.Find(client) == null) { NetRateLimit.Reject(client, $"a spawn {localId} in orbit {station}"); return; }
            if (AtSpawnLimit(client, crate)) return;
            var request = new SpawnRequest { client = client, station = station, localId = localId, crate = crate, time = Time.unscaledTime };
            if (NetGuard.InOrbit(client, station)) Spawn(request);
            else if (pendingSpawns.Count < MaxPendingSpawns) pendingSpawns.Add(request);
        }
        bool AtSpawnLimit(ulong client, bool crate)
        {
            owned.TryGetValue(client, out var n);
            if (crate ? n.crates >= MaxCrates : n.proxies >= MaxProxies + (Modding.ModNpcFactionWar.Enabled ? 2 * Mathf.Max(0, Modding.ModNpcFactionWar.ShipsPerSide - 24) : 0)) { NetRateLimit.Reject(client, crate ? "too many crates" : "too many ships"); return true; }
            return false;
        }
        void Spawn(SpawnRequest r)
        {
            if (!NetAdmission.Allowed(r.client) || AtSpawnLimit(r.client, r.crate)) return;
            owned.TryGetValue(r.client, out var n);
            if (r.crate)
            {
                if (cratePrefab == null) return;
                var go = Instantiate(cratePrefab);
                go.GetComponent<NetCrate>().Init(r.station, r.localId);
                var obj = go.GetComponent<NetworkObject>();
                obj.DontDestroyWithOwner = true;   // like the ships: the runner takes it over (HandOver)
                int station = r.station;
                obj.CheckObjectVisibility = client => NetInterest.Sees(client, obj.OwnerClientId, station);   // only that orbit's players
                obj.SpawnWithOwnership(r.client, false);
                n.crates++;
            }
            else
            {
                if (proxyPrefab == null) return;
                var go = Instantiate(proxyPrefab);
                go.GetComponent<NetProxy>().Init(r.station, r.localId);
                var obj = go.GetComponent<NetworkObject>();
                obj.DontDestroyWithOwner = true;   // an owner who disconnects leaves it to the host: the others can take it over
                int station = r.station;
                obj.CheckObjectVisibility = client => NetInterest.Sees(client, obj.OwnerClientId, station);   // only that orbit's players
                obj.SpawnWithOwnership(r.client, false);
                n.proxies++;
            }
            owned[r.client] = n;
        }
        /// <summary>The waiting spawn requests: their senders arrived in that orbit, or they go.</summary>
        void UpdatePendingSpawns()
        {
            if (hangarRequests.Count > 0)
                foreach (ulong id in new List<ulong>(hangarRequests.Keys))
                    if (hangarRequests[id].until < Time.unscaledTime) hangarRequests.Remove(id);
            if (pendingSpawns.Count == 0) return;
            float now = Time.unscaledTime;
            pendingSpawns.RemoveAll(r =>
            {
                if (NetGuard.InOrbit(r.client, r.station)) { Spawn(r); return true; }
                if (now - r.time < SpawnWaitSeconds) return false;
                NetRateLimit.Reject(r.client, $"a spawn in orbit {r.station}, where it isn't");
                return true;
            });
        }
        /// <summary>A player took a ship / junk / crate of another game over (NetOrbit, FreelanceOrbit.Promote): its old copy
        /// goes for everyone, and when its creator is still in that orbit their own ship goes too (TakenOverRpc). Only a
        /// player flying in that orbit takes its objects over, and from a creator still there only a squadmate the creator's
        /// mission objects (a mission orbit's takeover): no wiping other players' ships from anywhere.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void AdoptedRpc(ulong objectId, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Adopt)) return;
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(objectId, out var obj) || obj == null || !obj.IsSpawned) return;
            var proxy = obj.GetComponent<NetProxy>();
            var crate = proxy == null ? obj.GetComponent<NetCrate>() : null;
            if (crate != null && crate.IsBountyDrop) return;
            if (proxy == null && crate == null) { NetRateLimit.Reject(client, "a takeover of no ship or crate"); return; }
            int station = proxy != null ? proxy.Station : crate.Station;
            ulong creator = proxy != null ? proxy.Creator : obj.OwnerClientId;
            if (creator == client) return;
            if (!NetGuard.InOrbit(client, station)) { NetRateLimit.Reject(client, $"a takeover in orbit {station}, where it isn't"); return; }
            if (obj.OwnerClientId != creator && NetGuard.InOrbit(obj.OwnerClientId, station) &&
                (!orbitRunners.TryGetValue(station, out ulong runner) || runner != client))
            {
                var pilot = NetSquad.Find(client);
                if (proxy == null || !proxy.HandedOver || !proxy.FlyingMissionObject || pilot == null ||
                    pilot.MissionHeld == 0 || RecordOf(pilot.MissionHeld, client)?.ended != false) return;
            }
            if (NetOrbit.InOrbit(creator, station) && obj.OwnerClientId == creator)
            {
                // A mission orbit's takeover (FreelanceOrbit.Promote): the runner's squadmate, or anyone once the runner no
                // longer runs that mission (it left the squad and with it the mission).
                var owner = NetSquad.Find(creator);
                bool missionObject = proxy != null ? proxy.IsMissionShip || proxy.IsJunk : crate.IsMissionCrate;
                if (!missionObject || owner == null || (!NetSquad.SameClient(client, owner) && owner.MissionRun != 0))
                {
                    NetRateLimit.Reject(client, "a takeover of a ship its game still runs");
                    return;
                }
                if (proxy != null) proxy.TakenOverRpc();
                else crate.TakenOverRpc();
                return;   // the creator's game drops its own (NetOrbit's scan despawns it)
            }
            obj.Despawn();
        }
        // ---- a hangar's NPC ships (NetHangar) -------------------------------------------------------------------
        /// <summary>The game running 'station's hangar (docked there): an NPC ship lands (key, ship, yaw) or takes off (key):
        /// the others docked there do the same.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void HangarNpcRpc(int station, bool landing, int key, int ship, float yaw, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Hangar)) return;
            if (!NetGuard.Station(station) || !NetGuard.DockedAt(client, station) || (landing && (!NetGuard.Ship(ship) || !NetGuard.Finite(yaw))))
            {
                NetRateLimit.Reject(client, $"a hangar ship at {station}");
                return;
            }
            if (HangarRunner(client, station)?.OwnerClientId != client) return;
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.OwnerClientId != client && p.InHangar && p.Station == station && NetKaamoInstances.SameHangar(NetSquad.Find(client), p, station))
                    HangarNpcToRpc(landing, key, ship, yaw, RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void HangarNpcToRpc(bool landing, int key, int ship, float yaw, RpcParams rpc = default) => NetHangar.Current?.OnRemoteNpc(landing, key, ship, yaw);
        /// <summary>A player docked at 'station' wants its NPC ships as they are: the running game sends them.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void HangarSnapshotRequestRpc(int station, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Request) || !NetGuard.Station(station) || !NetGuard.DockedAt(client, station)) return;
            var runner = HangarRunner(client, station);
            if (runner == null || runner.OwnerClientId == client) return;
            hangarRequests[client] = (runner.OwnerClientId, station, Time.unscaledTime + 10f);
            HangarSnapshotAskRpc(client, RpcTarget.Single(runner.OwnerClientId, RpcTargetUse.Temp));
        }
        readonly Dictionary<ulong, (ulong runner, int station, float until)> hangarRequests = new();

        static NetPlayer HangarRunner(ulong client, int station)
        {
            NetPlayer runner = null;
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.InHangar && p.Station == station && p.HangarRun && NetKaamoInstances.SameHangar(NetSquad.Find(client), p, station)
                    && (runner == null || p.OwnerClientId < runner.OwnerClientId)) runner = p;
            return runner;
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void HangarSnapshotAskRpc(ulong requester, RpcParams rpc = default) => NetHangar.Current?.SendSnapshot(requester);
        /// <summary>The running game's answer: only for a player docked where the sender is, bounded in length.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void HangarSnapshotRpc(ulong requester, string data, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Hangar)) return;
            var to = NetSquad.Find(requester);
            if (to == null || to.OwnerClientId == client || !to.InHangar || !NetGuard.DockedAt(client, to.Station) || !NetKaamoInstances.SameHangar(NetSquad.Find(client), to, to.Station)
                || (data != null && data.Length > NetGuard.MaxSnapshot))
            {
                NetRateLimit.Reject(client, "a hangar snapshot");
                return;
            }
            if (!hangarRequests.TryGetValue(requester, out var request) || request.runner != client ||
                request.station != to.Station || request.until < Time.unscaledTime || HangarRunner(requester, to.Station)?.OwnerClientId != client) return;
            hangarRequests.Remove(requester);
            HangarSnapshotToRpc(data ?? "", RpcTarget.Single(requester, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void HangarSnapshotToRpc(string data, RpcParams rpc = default) => NetHangar.Current?.OnSnapshot(data);
        // Siege initialization belongs to the occupied orbit, not the pilot who happens
        // to run it. Only the selected runner can receive an initial spawn grant.
        readonly Dictionary<int, ulong> siegeGrants = new Dictionary<int, ulong>();
        readonly HashSet<int> siegeObserved = new HashSet<int>();
        readonly Dictionary<int, int> siegeFighterCounts = new Dictionary<int, int>();

        internal void RecordSiegeMember(int orbit)
        {
            if (IsServer && orbitRunners.ContainsKey(orbit)) siegeObserved.Add(orbit);
        }
        readonly HashSet<int> siegeWins = new HashSet<int>();

        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void RequestSiegeStateRpc(int station, bool wantsStart, int fighterCount, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Request) || !NetGuard.InOrbit(client, station) ||
                !orbitRunners.TryGetValue(station, out ulong runner) || runner != client) return;
            int system = NetGame.Db.Stations.Find(s => s.index == NetKaamoInstances.Physical(station))?.system ?? -1;
            if (NetKaamoInstances.Physical(station) != KaamoClub.Station && !PirateHold.Marked(station, system)) return;
            if (siegeWins.Contains(station))
            {
                SiegeStateToRpc(station, false, true, 0, new ulong[0], RpcTarget.Single(client, RpcTargetUse.Temp));
                return;
            }
            var survivors = new List<ulong>();
            foreach (var obj in NetworkManager.SpawnManager.SpawnedObjectsList)
            {
                var proxy = obj.GetComponent<NetProxy>();
                if (proxy == null || !proxy.IsSpawned || proxy.Station != station) continue;
                // A just-spawned proxy's description may be in flight. Do not grant
                // a fresh siege until the existing objects have been identified.
                var spec = proxy.Spec;
                if (spec == null && Time.unscaledTime - proxy.SpawnedAt < 3f) return;
                if (spec?.spec?.siegeMember != true) continue;
                siegeObserved.Add(station);
                if (!proxy.FlyingNow) continue;
                if (obj.OwnerClientId != client || proxy.InheritedOwnership) return;
                survivors.Add(obj.NetworkObjectId);
            }
            bool granted = siegeGrants.TryGetValue(station, out ulong previous);
            if (!wantsStart && !granted && !siegeObserved.Contains(station)) return;
            bool initial = NetHandOverRule.InitializeSiege(siegeObserved.Contains(station), granted, wantsStart);
            // Until any member has replicated, an interrupted initial spawn may be retried.
            // Once observed, an empty survivor set is a defeated siege, never a new one.
            if (initial && (!granted || previous != client))
            {
                siegeGrants[station] = client;
                siegeFighterCounts[station] = fighterCount >= 8 ? 8 : 6;
            }
            int slots = siegeFighterCounts.TryGetValue(station, out int count) ? count : 6;
            SiegeStateToRpc(station, initial, false, slots, survivors.ToArray(), RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void SiegeStateToRpc(int station, bool initial, bool won, int fighterCount, ulong[] survivors, RpcParams rpc = default) =>
            NetOrbit.Current?.ReceiveSiegeState(station, initial, won, fighterCount, survivors);

        /// <summary>The Kaamo siege won in a player's game (flying in the Kaamo Club's orbit): the others there (their siege
        /// view) win it too.</summary>
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        public void SiegeWonRpc(int station, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Siege)) return;
            int system = NetGame.Db.Stations.Find(s => s.index == NetKaamoInstances.Physical(station))?.system ?? -1;
            bool heldHere = PirateHold.Marked(NetKaamoInstances.Physical(station), system);   // remake mods: a pirate-held station's siege
            if ((NetKaamoInstances.Physical(station) != KaamoClub.Station && !heldHere) || !NetGuard.InOrbit(client, station) ||
                !orbitRunners.TryGetValue(station, out ulong runner) || runner != client) { NetRateLimit.Reject(client, $"a siege won at {station}"); return; }
            if ((!siegeGrants.ContainsKey(station) && !siegeObserved.Contains(station)) || !siegeWins.Add(station)) return;
            // The news: everyone fighting there broke it.
            var heroes = new List<string>();
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.InSpace && p.Station == station) heroes.Add(p.DisplayName);
            if (heldHere)
                NetNews.Post(NetNews.Kind.Defense, $"{NetNews.Names(heroes)} {(heroes.Count == 1 ? "drives" : "drive")} the pirates out of {NetNews.Place(station)}",
                             station, "pirateHold" + station, 1800f);
            else
                NetNews.Post(NetNews.Kind.Defense, $"{NetNews.Names(heroes)} {(heroes.Count == 1 ? "breaks" : "break")} the pirate siege of the Kaamo Club ({NetNews.Place(NetKaamoInstances.Physical(station))})",
                             NetKaamoInstances.Physical(station), "kaamo", 1800f);
            foreach (var p in NetPlayer.All)
                if (p != null && p.IsSpawned && p.OwnerClientId != client && p.InSpace && p.Station == station)
                    SiegeWonToRpc(station, RpcTarget.Single(p.OwnerClientId, RpcTargetUse.Temp));
        }
        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void SiegeWonToRpc(int station, RpcParams rpc = default)
        {
            if (NetOrbit.Current != null && NetOrbit.Current.Station == station && NetPlayer.Local != null && NetPlayer.Local.Station == station)
                World.KaamoSiege.Current?.OnRemoteWin();
        }
    }
}
