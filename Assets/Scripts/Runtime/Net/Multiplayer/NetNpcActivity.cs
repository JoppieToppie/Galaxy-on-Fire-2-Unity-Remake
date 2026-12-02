using System;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using GoF2Remake.Flight;
using Unity.Netcode;
using Unity.Collections;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    internal sealed class NpcActivityView
    {
        public int Tag, Race, Ship, Hull, Role, Leader, Slot;
        public string Name;
        public bool Patrol;
        public NpcActivity.AmbientJob Ambient;
        public NpcActivity.Task Job;
    }

    public partial class NetState
    {
        internal const string NpcActivityOptions = "text/npc-activity.json";
        const int NpcActivityMaxRoutes = 64;
        readonly NpcAmbientWorld npcAmbientWorld = new NpcAmbientWorld();
        readonly NetworkVariable<FixedString4096Bytes> npcRaidPressure = new NetworkVariable<FixedString4096Bytes>();
        readonly NetworkVariable<FixedString4096Bytes> npcRaidDefeats = new NetworkVariable<FixedString4096Bytes>();
        readonly Dictionary<int, (int count, int target)> npcRaidPressureCache =
            new Dictionary<int, (int, int)>();
        string lastNpcRaidPressure;
        NpcActivity npcActivity;

        void PublishNpcRaidPressure()
        {
            var text = new System.Text.StringBuilder();
            foreach (var entry in npcAmbientWorld.RaidCounts())
            {
                if (entry.count == 0) continue;
                string pair = FormattableString.Invariant($"{entry.station}:{entry.count}:{entry.target};");
                if (text.Length + pair.Length > 4090) break;
                text.Append(pair);
            }
            var next = new FixedString4096Bytes(text.ToString());
            if (!npcRaidPressure.Value.Equals(next)) npcRaidPressure.Value = next;
            var defeats = new FixedString4096Bytes(";" + string.Join(";", npcActivity.DefeatedRaiders) + ";");
            if (!npcRaidDefeats.Value.Equals(defeats)) npcRaidDefeats.Value = defeats;
        }

        internal (int count, int target) NpcRaidPressure(int station)
        {
            if (!Settings.NpcActivityEnabled || !IsSpawned) return default;
            if (IsServer) return npcAmbientWorld.RaidThreat(station);
            string text = npcRaidPressure.Value.ToString();
            if (text != lastNpcRaidPressure)
            {
                lastNpcRaidPressure = text;
                npcRaidPressureCache.Clear();
                foreach (var pair in text.Split(';'))
                {
                    var fields = pair.Split(':');
                    if (fields.Length == 3 && int.TryParse(fields[0], out int orbit) &&
                        int.TryParse(fields[1], out int raids) && int.TryParse(fields[2], out int target))
                        npcRaidPressureCache[orbit] = (raids, target);
                }
            }
            return npcRaidPressureCache.TryGetValue(station, out var pressure) ? pressure : default;
        }
        internal bool NpcPirateDefeated(int tag) => IsServer ? npcActivity?.DefeatedRaiders.Contains(tag) == true :
            npcRaidDefeats.Value.ToString().Contains(FormattableString.Invariant($";{tag};"));

        bool ActiveNpcPirate(int tag, int orbit) => npcActivityBindings.TryGetValue(tag, out var binding) &&
            binding.Orbit == orbit && binding.View.Ambient == NpcActivity.AmbientJob.Raid && binding.Pilot.Hull > 0;

        List<NpcActivity.Route> npcActivityRoutes;
        float nextNpcActivityAt;
        bool npcActivityDirty;

        string NpcActivityPath => Path.Combine(NetProfiles.Folder, "npc-activity.json");

        void TickNpcActivity()
        {
            if (!Settings.NpcActivityEnabled || Time.unscaledTime < nextNpcActivityAt) return;
            nextNpcActivityAt = Time.unscaledTime + 60f;

            if (npcActivityRoutes == null)
            {
                if (Database.Shared == null) return;
                npcActivityRoutes = ReadNpcActivityRoutes(Database.Shared);
                if (npcActivityRoutes.Count == 0 && !TrafficPlan.ManagedAmbientTraffic) return;
                try
                {
                    npcActivity = NetProfiles.Enabled && File.Exists(NpcActivityPath)
                        ? NpcActivity.Read(File.ReadAllText(NpcActivityPath))
                        : new NpcActivity();
                    npcActivityDirty |= npcAmbientWorld.Step(Database.Shared, npcActivity, WarOrbitOccupied);
                    PublishNpcRaidPressure();
                    BuildNpcActivityRoster();
                    FlushNpcActivity();
                    return;
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
                {
                    Debug.LogError($"NPC activity could not load its snapshot: {e.Message}");
                    // Keep the damaged snapshot intact and stop the simulation for this session.
                    return;
                }
            }

            if (npcActivity == null) return;
            foreach (var proxy in NetProxy.Live)
                ObserveNpcActivity(proxy, proxy.Status, false);
            npcActivityDirty |= npcAmbientWorld.Step(Database.Shared, npcActivity, WarOrbitOccupied);
            PublishNpcRaidPressure();
            foreach (var route in npcActivityRoutes)
                npcActivityDirty |= npcActivity.Step(route, tag => npcActivityBindings.TryGetValue(tag, out var entry) && entry.Live, limit => UnityEngine.Random.Range(0, limit));
            BuildNpcActivityRoster();
            FlushNpcActivity();
            // Durable activity must reach disk before the economy consumes its cumulative deliveries.
            if (NetProfiles.Enabled && npcActivityDirty) return;
            foreach (var group in npcActivity.Groups)
            {
                var route = FindNpcActivityRoute(group);
                if (route == null || route.OreItem < 0) continue;
                string key = JsonConvert.SerializeObject(new[] { group.Home, group.Mine, group.Faction, group.Raiders });
                if (AdvancedEconomyLedger.ReceiveNpcOre(route.HomeOrbit, route.OreItem, key, group.Delivered))
                    dirtyStock.Add(route.HomeOrbit);
            }
        }

        // Only a server-issued identity in the expected orbit can write back status.
        sealed class NpcActivityBinding
        {
            public NpcActivity.Pilot Pilot;
            public NpcActivityView View;
            public int Orbit;
            public ulong? ProxyId;
            public bool Live;
        }

        readonly Dictionary<int, NpcActivityBinding> npcActivityBindings = new Dictionary<int, NpcActivityBinding>();

        NpcActivity.Route FindNpcActivityRoute(NpcActivity.Group group) =>
            npcActivityRoutes.Find(r => r.Home == group.Home && r.Mine == group.Mine &&
                r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol);

        void BuildNpcActivityRoster()
        {
            var old = new Dictionary<int, NpcActivityBinding>(npcActivityBindings);
            npcActivityBindings.Clear();
            npcActivityDirty |= BuildNpcActivityViews(Database.Shared, npcActivity, npcActivityRoutes, npcAmbientWorld,
                (pilot, orbit, view) =>
                {
                    var binding = new NpcActivityBinding { Pilot = pilot, Orbit = orbit, View = view };
                    if (old.TryGetValue(pilot.Tag, out var prior) && prior.Orbit == orbit)
                    {
                        binding.ProxyId = prior.ProxyId;
                        binding.Live = view.Job == prior.View.Job && prior.Live;
                    }
                    npcActivityBindings.Add(pilot.Tag, binding);
                });
        }

        internal static bool BuildNpcActivityViews(Database db, NpcActivity activity, List<NpcActivity.Route> routes,
            NpcAmbientWorld ambientWorld, Action<NpcActivity.Pilot, int, NpcActivityView> accept)
        {
            int slot = 0;
            bool changed = false;
            foreach (var group in activity.Groups)
            {
                var route = routes.Find(r => r.Home == group.Home && r.Mine == group.Mine &&
                    r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol);
                if (route == null || group.Job == NpcActivity.Task.Recovering) continue;
                int orbit = group.Job == NpcActivity.Task.Mining || group.Job == NpcActivity.Task.Returning ? route.MineOrbit : route.HomeOrbit;
                bool raid = group.Job == NpcActivity.Task.Returning && group.Interception && group.Raider.Hull > 0;
                Add(group.Miner, orbit, group.Job, 0, 0, group.Patrol);
                Add(group.Escort, orbit, group.Job, 1, group.Miner.Hull > 0 ? group.Miner.Tag : 0, group.Patrol);
                if (raid) Add(group.Raider, orbit, group.Job, 2, group.Miner.Hull > 0 ? group.Miner.Tag : group.Escort.Tag, group.Patrol);
            }
            foreach (var entry in activity.Ambient)
            {
                int orbit = ambientWorld.OrbitOf(entry.Orbit);
                if (orbit >= 0) Add(entry.Pilot, orbit, NpcActivity.Task.Mining, -1, 0, false, entry.Job);
            }
            return changed;

            void Add(NpcActivity.Pilot pilot, int orbit, NpcActivity.Task job, int role, int leader,
                bool patrol, NpcActivity.AmbientJob ambient = 0)
            {
                if (pilot.Hull == 0 || !ModRaces.TryResolve(pilot.Faction, null, out int race)) return;
                if (!ModContent.TryResolveShip(pilot.Ship, out int hull) || db.Ship(hull) == null)
                {
                    hull = ambient == NpcActivity.AmbientJob.Haul ? (ModRaces.Look(race) == 1 ? 13 : 15)
                        : NpcTables.RandomFighter(race);
                    if (db.Ship(hull) == null) return;
                    pilot.Ship = ModContent.FreightShipKey(hull);
                    changed = true;
                }
                accept(pilot, orbit, new NpcActivityView
                {
                    Tag = pilot.Tag, Race = race, Ship = hull, Name = pilot.Name, Hull = pilot.Hull,
                    Role = role, Leader = leader, Job = job, Slot = slot++, Patrol = patrol, Ambient = ambient
                });
            }
        }
        [Rpc(SendTo.Server)]
        internal void RequestNpcActivityRpc(int orbit, RpcParams rpc = default)
        {
            ulong client = rpc.Receive.SenderClientId;
            if (!NetRateLimit.Allow(client, NetRateLimit.Kind.Request) || !NetGuard.InOrbit(client, orbit) ||
                RunnerOf(orbit)?.OwnerClientId != client || NetArena.IsArenaOrbit(orbit)) return;
            if (npcActivity == null) return;

            // A stale local ship is retired by the runner when it sees the current roster.
            var roster = new List<NpcActivityView>();
            foreach (var binding in npcActivityBindings.Values)
            {
                if (!Settings.NpcActivityEnabled || binding.Orbit != orbit || binding.Pilot.Hull == 0) continue;
                binding.View.Hull = binding.Pilot.Hull;
                roster.Add(binding.View);
            }
            NpcActivityRosterRpc(orbit, JsonConvert.SerializeObject(roster), RpcTarget.Single(client, RpcTargetUse.Temp));
        }

        [Rpc(SendTo.SpecifiedInParams, InvokePermission = RpcInvokePermission.Server)]
        void NpcActivityRosterRpc(int orbit, string roster, RpcParams rpc = default) =>
            NetOrbit.Current?.ApplyNpcActivityRoster(orbit, JsonConvert.DeserializeObject<List<NpcActivityView>>(roster));

        internal void ObserveNpcActivity(NetProxy proxy, NetProxyStatus status, bool destroyed)
        {
            if (proxy == null || !proxy.IsSpawned || !NpcActivity.IsTag(proxy.EventTag) ||
                !npcActivityBindings.TryGetValue(proxy.EventTag, out var binding) || binding.Orbit != proxy.Station ||
                proxy.IsJunk || proxy.IsWingman || proxy.Spec?.spec?.ship != binding.View.Ship || status.race != binding.View.Race ||
                RunnerOf(proxy.Station)?.OwnerClientId != proxy.OwnerClientId || binding.Pilot.Hull == 0)
                return;

            if (binding.ProxyId.HasValue && binding.ProxyId.Value != proxy.NetworkObjectId)
            {
                if (NetworkManager.SpawnManager.SpawnedObjects.ContainsKey(binding.ProxyId.Value)) return;
                binding.ProxyId = null;
            }
            if (!destroyed && status.life != NetProxy.Flying) return;
            binding.ProxyId = proxy.NetworkObjectId;
            binding.Live = true;
            int hull = destroyed ? 0 : Mathf.Clamp(Mathf.RoundToInt(status.HullFraction * 100f), 1, 100);
            if (hull >= binding.Pilot.Hull) return;
            binding.Pilot.Hull = hull;
            if (destroyed && binding.View.Ambient == NpcActivity.AmbientJob.Raid)
            {
                npcActivity.RecordRaidDefeat(binding.Pilot.Tag);
                PublishNpcRaidPressure();
            }
            npcActivityDirty = true;
        }

        void FlushNpcActivity()
        {
            if (npcActivityDirty && (!NetProfiles.Enabled || NetProfiles.Write(NpcActivityPath, npcActivity.Snapshot())))
                npcActivityDirty = false;
        }

        internal static List<NpcActivity.Route> ReadNpcActivityRoutes(Database db)
        {
            var routes = new List<NpcActivity.Route>();
            foreach (var mod in ModManager.Active)
            {
                try
                {
                    var data = ModJson.Read(mod.Source, NpcActivityOptions);
                    if (data == null) continue;
                    if (!(data is JObject config)) throw new ModJsonException("Expected an object.");
                    if (!ModJson.Bool(config, "enabled", false, NpcActivityOptions)) continue;
                    if (!(ModJson.Get(config, "routes") is JArray rows) || rows.Count > NpcActivityMaxRoutes)
                        throw new ModJsonException($"Expected up to {NpcActivityMaxRoutes} routes.");

                    var parsed = new List<NpcActivity.Route>();
                    foreach (var entry in rows)
                    {
                        if (!(entry is JObject row)) throw new ModJsonException("Each route must be an object.");
                        string faction = NpcActivityRace(row, "faction", mod);
                        string raiders = ModJson.Get(row, "raiders") == null ? null : NpcActivityRace(row, "raiders", mod);
                        string home = NpcActivityStation(row, "home", mod, db, out int homeOrbit);
                        string mine = NpcActivityStation(row, "mine", mod, db, out int mineOrbit);
                        if (homeOrbit == mineOrbit || faction == raiders || !NpcGateReachable(db, homeOrbit, mineOrbit) || !NpcGateReachable(db, mineOrbit, homeOrbit))
                            throw new ModJsonException("A route needs two gate-connected orbits and any raider faction must differ from the miner faction.");
                        bool patrol = ModJson.Bool(row, "patrol", false, NpcActivityOptions);
                        int oreItem = NpcActivityOre(row, mod, db);
                        if (patrol && oreItem >= 0) throw new ModJsonException("Patrols cannot deliver ore.");
                        var route = new NpcActivity.Route
                        {
                            Home = home, Mine = mine, Faction = faction, Raiders = raiders,
                            HomeOrbit = homeOrbit, MineOrbit = mineOrbit, OreItem = oreItem, Patrol = patrol
                        };
                        if (!parsed.Exists(r => SameNpcActivityRoute(r, route))) parsed.Add(route);
                    }
                    foreach (var route in parsed)
                        if (routes.Count < NpcActivityMaxRoutes && !routes.Exists(r => SameNpcActivityRoute(r, route)))
                            routes.Add(route);
                }
                catch (Exception e) when (ModFileException.IsFileError(e) || e is ModJsonException || e is JsonException || e is UnauthorizedAccessException)
                {
                    Debug.LogWarning($"{mod.Id}: {NpcActivityOptions}: {e.Message}");
                }
            }
            return routes;
        }

        static bool NpcGateReachable(Database db, int homeOrbit, int destinationOrbit)
        {
            int from = Shop.SystemOf(db, homeOrbit), destination = Shop.SystemOf(db, destinationOrbit);
            var source = db.Systems.Find(system => system.index == from);
            var target = db.Systems.Find(system => system.index == destination);
            if (source?.jumpRoutesTo == null || source.jumpRoutesTo.Count == 0 ||
                target?.jumpRoutesTo == null || target.jumpRoutesTo.Count == 0) return false;
            var pending = new Queue<int>();
            var seen = new HashSet<int> { from };
            pending.Enqueue(from);
            while (pending.Count > 0)
            {
                int node = pending.Dequeue();
                if (node == destination) return true;
                var links = db.Systems.Find(s => s.index == node)?.jumpRoutesTo;
                if (links == null) continue;
                foreach (int link in links)
                    if (seen.Add(link)) pending.Enqueue(link);
            }
            return false;
        }

        static bool SameNpcActivityRoute(NpcActivity.Route a, NpcActivity.Route b) =>
            a.Home == b.Home && a.Mine == b.Mine && a.Faction == b.Faction && a.Raiders == b.Raiders && a.Patrol == b.Patrol;

        static string NpcActivityStation(JObject row, string field, ModInfo mod, Database db, out int index)
        {
            var reference = ModJson.Get(row, field)?.ToString();
            if (string.IsNullOrWhiteSpace(reference) ||
                (!ModWorld.TryResolveStation(reference, out index) && !ModWorld.TryResolveStation(mod.Id + ":" + reference, out index)))
                throw new ModJsonException($"Unknown route orbit '{reference}'.");
            int station = index;
            if (!db.Stations.Exists(s => s.index == station))
                throw new ModJsonException($"Unknown route orbit '{reference}'.");
            return ModWorld.StationKey(index) ?? index.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        static int NpcActivityOre(JObject row, ModInfo mod, Database db)
        {
            string reference = ModJson.Get(row, "oreItem")?.ToString();
            if (reference == null) return -1;
            if ((!ModContent.TryResolveItem(reference, out int item) &&
                !ModContent.TryResolveItem(mod.Id + ":" + reference, out item)) ||
                !ModAdvancedEconomy.Eligible(db, item))
                throw new ModJsonException($"Unknown or ineligible ore '{reference}'.");
            return item;
        }

        static string NpcActivityRace(JObject row, string field, ModInfo mod)
        {
            var reference = ModJson.Get(row, field)?.ToString();
            if (string.IsNullOrWhiteSpace(reference) || !ModRaces.TryResolve(reference, mod, out int race) || !ModNpcFactionWar.ValidRace(race))
                throw new ModJsonException($"Unknown route faction '{reference}'.");
            return ModRaces.Get(race)?.key ?? race.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
