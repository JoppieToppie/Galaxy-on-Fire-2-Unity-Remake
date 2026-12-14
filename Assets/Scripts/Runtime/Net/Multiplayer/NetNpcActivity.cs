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
        NpcResponseBoard npcResponseBoard;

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

        NpcActivity ReadNpcActivitySnapshot()
        {
            if (!NetProfiles.Enabled) return new NpcActivity();
            string path = NpcActivityPath;
            if (!File.Exists(path) && !File.Exists(path + ".bak")) return new NpcActivity();
            try
            {
                return NpcActivity.Read(File.ReadAllText(path));
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
            {
                if (!File.Exists(path + ".bak")) throw;
                var restored = NpcActivity.Read(File.ReadAllText(path + ".bak"));
                Debug.LogWarning($"A-Life recovered its previous snapshot: {e.Message}");
                npcActivityDirty = true;
                return restored;
            }
        }

        void TickNpcActivity()
        {
            if (!Settings.NpcActivityEnabled || Time.unscaledTime < nextNpcActivityAt) return;
            nextNpcActivityAt = Time.unscaledTime + 60f;

            if (npcActivityRoutes == null)
            {
                if (Database.Shared == null) return;
                npcActivityRoutes = ReadNpcActivityRoutes(Database.Shared);
                try
                {
                    npcActivity = ReadNpcActivitySnapshot();
                    npcActivityDirty |= npcActivity.ResolveOre(npcActivityRoutes);
                    npcResponseBoard = new NpcResponseBoard(npcActivity);
                    npcActivityDirty |= npcAmbientWorld.Step(Database.Shared, npcActivity, WarOrbitOccupied, npcResponseBoard.PatrolReassigned);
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
            npcActivityDirty |= npcAmbientWorld.Step(Database.Shared, npcActivity, WarOrbitOccupied, npcResponseBoard.PatrolReassigned);
            PublishNpcRaidPressure();
            foreach (var route in npcActivityRoutes)
            {
                var group = npcActivity.Groups.Find(g => FindNpcActivityRoute(g) == route);
                if (group != null && (npcResponseBoard.EscortHolding(route, group) || npcResponseBoard.ReplacementHolding(route, group)))
                {
                    npcActivityDirty = true;
                    continue;
                }
                npcActivityDirty |= npcActivity.Step(route,
                    tag => npcActivityBindings.TryGetValue(tag, out var entry) && entry.Live,
                    limit => UnityEngine.Random.Range(0, limit), npcAmbientWorld.TryCoverRaid, RecordNpcCargoLoss);
                if (group != null)
                {
                    npcResponseBoard.EscortHolding(route, group);
                    npcResponseBoard.UpdateEscort(group);
                }
            }
            RefreshNpcResponseOffers();
            BuildNpcActivityRoster();
            FlushNpcActivity();
            // Durable activity must reach disk before the economy consumes its cumulative deliveries.
            if (NetProfiles.Enabled && npcActivityDirty) return;
            foreach (var group in npcActivity.Groups)
            {
                var route = FindNpcActivityRoute(group);
                if (route == null || route.OreItem < 0) continue;
                int received = AdvancedEconomyLedger.ReceiveNpcOre(route.HomeOrbit, route.OreItem, group.DeliveryKey, group.Delivered, group.LegacyReceipt);
                if (received > 0)
                {
                    dirtyStock.Add(route.HomeOrbit);
                    NetNews.NpcDelivery(route.HomeOrbit, route.OreItem, received);
                }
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
                r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol && r.OreItem == group.OreItem);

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

        // Lower-cost cargo hulls from the Privateer and Midorian catalogues.
        static readonly int[] MinerHulls = { 11, 24, 19 }; // Hernstein, Velasco, Nuyang II
        const int MinerMinimumCargo = 75;
        const int MinerMaximumPrice = 750000;

        static bool ValidMinerHull(Database db, int hull)
        {
            var ship = db.Ship(hull);
            int maker = Shop.ShipMakerRace(hull);
            return ship != null && (maker == Standing.Pirate || maker == 3) &&
                ship.cargo >= MinerMinimumCargo && ship.price > 0 && ship.price <= MinerMaximumPrice;
        }

        static int PickMinerHull(Database db)
        {
            var eligible = new List<int>();
            foreach (int hull in MinerHulls)
                if (ValidMinerHull(db, hull)) eligible.Add(hull);
            return eligible.Count == 0 ? -1 : eligible[UnityEngine.Random.Range(0, eligible.Count)];
        }

        internal static bool BuildNpcActivityViews(Database db, NpcActivity activity, List<NpcActivity.Route> routes,
            NpcAmbientWorld ambientWorld, Action<NpcActivity.Pilot, int, NpcActivityView> accept)
        {
            var slotsByOrbit = new Dictionary<int, int>();
            bool changed = false;
            foreach (var group in activity.Groups)
            {
                var route = routes.Find(r => r.Home == group.Home && r.Mine == group.Mine &&
                    r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol && r.OreItem == group.OreItem);
                if (route == null || group.Job == NpcActivity.Task.Recovering) continue;
                int orbit = NpcActivity.GroupOrbit(group, route);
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
                bool miner = role == 0 && !patrol;
                if (!ModContent.TryResolveShip(pilot.Ship, out int hull) || db.Ship(hull) == null ||
                    (miner && !ValidMinerHull(db, hull)))
                {
                    hull = miner ? PickMinerHull(db) : ambient == NpcActivity.AmbientJob.Haul ? (ModRaces.Look(race) == 1 ? 13 : 15)
                        : NpcTables.RandomFighter(race);
                    if (db.Ship(hull) == null) return;
                    pilot.Ship = ModContent.FreightShipKey(hull);
                    changed = true;
                }
                slotsByOrbit.TryGetValue(orbit, out int slot);
                slotsByOrbit[orbit] = slot + 1;
                accept(pilot, orbit, new NpcActivityView
                {
                    Tag = pilot.Tag, Race = race, Ship = hull, Name = pilot.Name, Hull = pilot.Hull,
                    Role = role, Leader = leader, Job = job, Slot = slot, Patrol = patrol, Ambient = ambient
                });
            }
        }
        [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
        internal void RequestNpcActivityRpc(int orbit, RpcParams rpc = default)
        {
            if (!NetAdmission.Allowed(rpc.Receive.SenderClientId)) return;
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
            if (destroyed) PublishNpcLoss(binding.Orbit, binding.Pilot, binding.View);
            if (destroyed && binding.View.Ambient == NpcActivity.AmbientJob.Raid)
            {
                npcActivity.RecordRaidDefeat(binding.Pilot.Tag);
                ResolveShippingRaider(proxy, status.killer);
                PublishNpcRaidPressure();
            }
            npcActivityDirty = true;
        }

        internal static void PublishNpcLoss(int orbit, NpcActivity.Pilot pilot, NpcActivityView view)
        {
            if (view.Ambient == NpcActivity.AmbientJob.Raid || view.Role == 2)
                NetNews.NpcLoss(orbit, pilot.Name, "Raider defeated");
            else if (view.Ambient == NpcActivity.AmbientJob.Haul)
                NetNews.NpcLoss(orbit, pilot.Name, "Hauler lost");
            else if (view.Role == 0 && !view.Patrol)
                NetNews.NpcLoss(orbit, pilot.Name, "Miner lost");
        }

        void RecordNpcCargoLoss(NpcActivity.Route route, int orbit, int amount)
        {
            NetNews.NpcCargoLost(route, orbit, amount);
            npcResponseBoard.CargoLost(route, orbit, amount);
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
                        var outbound = NpcGatePath(db, homeOrbit, mineOrbit);
                        var inbound = NpcGatePath(db, mineOrbit, homeOrbit);
                        if (homeOrbit == mineOrbit || faction == raiders || outbound == null || inbound == null)
                            throw new ModJsonException("A route needs two gate-connected orbits and any raider faction must differ from the miner faction.");
                        bool patrol = ModJson.Bool(row, "patrol", false, NpcActivityOptions);
                        int oreItem = NpcActivityOre(row, mod, db);
                        if (patrol && oreItem >= 0) throw new ModJsonException("Patrols cannot deliver ore.");
                        var route = new NpcActivity.Route
                        {
                            Home = home, Mine = mine, Faction = faction, Raiders = raiders,
                            OreKey = oreItem < 0 ? "" : ModContent.ItemKey(oreItem) ?? oreItem.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            HomeOrbit = homeOrbit, MineOrbit = mineOrbit, OreItem = oreItem, Patrol = patrol, Outbound = outbound, Inbound = inbound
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

        // Endpoints are represented by departure/arrival phases. Each intermediate gate gets a simulation step of its own.
        internal static int[] NpcGatePath(Database db, int homeOrbit, int destinationOrbit)
        {
            int from = Shop.SystemOf(db, homeOrbit), destination = Shop.SystemOf(db, destinationOrbit);
            var systems = new Dictionary<int, SystemData>();
            foreach (var system in db.Systems) systems[system.index] = system;
            if (!systems.TryGetValue(from, out var source) || !systems.TryGetValue(destination, out var target) ||
                source.jumpRoutesTo == null || source.jumpRoutesTo.Count == 0 ||
                target.jumpRoutesTo == null || target.jumpRoutesTo.Count == 0) return null;
            var pending = new Queue<int>();
            var previous = new Dictionary<int, int> { [from] = from };
            pending.Enqueue(from);
            while (pending.Count > 0)
            {
                int node = pending.Dequeue();
                if (node == destination)
                {
                    var path = new List<int>();
                    for (int hop = node == from ? from : previous[node]; hop != from; hop = previous[hop])
                        path.Add(systems[hop].jumpgateStation);
                    path.Reverse();
                    return path.ToArray();
                }
                var links = systems[node].jumpRoutesTo;
                if (links == null) continue;
                foreach (int link in links)
                {
                    if (previous.ContainsKey(link) || !systems.TryGetValue(link, out var neighbour)) continue;
                    if (link != destination && (neighbour.stations?.Contains(neighbour.jumpgateStation) != true ||
                        ModWorld.NoTraffic(neighbour.index))) continue;
                    previous.Add(link, node);
                    pending.Enqueue(link);
                }
            }
            return null;
        }
        static bool SameNpcActivityRoute(NpcActivity.Route a, NpcActivity.Route b) =>
            a.Home == b.Home && a.Mine == b.Mine && a.Faction == b.Faction && a.Raiders == b.Raiders && a.Patrol == b.Patrol && a.OreItem == b.OreItem;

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
