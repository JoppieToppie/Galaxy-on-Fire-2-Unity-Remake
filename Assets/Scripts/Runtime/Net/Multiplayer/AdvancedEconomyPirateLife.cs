// Persistent pirate crews use the existing freight raid jobs for combat and rewards.
using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using GoF2Remake.World;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public static partial class AdvancedEconomyLedger
    {
        const int MaxPirateCrews = 1024;
        const int CrewSize = ModAdvancedEconomy.FreightRaidSize;
        sealed class PirateCrew
        {
            public string Id, Home, Station;
            public int Slot, Dead;
            public bool Returning;
            public long ReadyAt;
            public string[] MemberIds, Ships;
            public int[] Health;
        }

        static long CrewTravelReady(long now) => Math.Min(DateTime.MaxValue.Ticks, now + TimeSpan.FromSeconds(60).Ticks);
        static long CrewBaseReady(long now) => Math.Min(DateTime.MaxValue.Ticks, now + TimeSpan.FromSeconds(120).Ticks);
        static long CrewReplacementReady(long now) => Math.Min(DateTime.MaxValue.Ticks, now + TimeSpan.FromSeconds(ModAdvancedEconomy.LifeReplacementSeconds).Ticks);
        static bool CrewDestroyed(PirateCrew c) => c.Dead == (1 << CrewSize) - 1;
        static bool PirateCrewEnabled => LifeActive && ModAdvancedEconomy.LifePirateCrewsPerBase > 0 && ModAdvancedEconomy.FreightPirateRaids;

        static bool PiratePresence(int system, int orbit) =>
            LocalActive ? PirateReports.HasFreightRaidPresence(system, orbit) :
                PirateReports.ServerHasFreightRaidPresence(system, orbit);

        static bool CrewCanRaid(Database db, PirateCrew crew)
        {
            for (int i = 0; i < CrewSize; i++)
                if ((crew.Dead & (1 << i)) == 0 &&
                    (!ModContent.TryResolveShip(crew.Ships[i], out int hull) || db.Ship(hull) == null)) return false;
            return true;
        }

        static void RefitCrew(Database db, PirateCrew crew, bool fresh)
        {
            if (fresh)
            {
                crew.Id = Guid.NewGuid().ToString("N");
                crew.MemberIds = new string[CrewSize];
                crew.Ships = new string[CrewSize];
                crew.Health = new int[CrewSize];
                crew.Dead = (1 << CrewSize) - 1;
            }
            for (int i = 0; i < CrewSize; i++)
            {
                if ((crew.Dead & (1 << i)) != 0 || !ModContent.TryResolveShip(crew.Ships[i], out int hull) || db.Ship(hull) == null)
                {
                    crew.MemberIds[i] = Guid.NewGuid().ToString("N");
                    crew.Ships[i] = ModContent.FreightShipKey(NpcTables.RandomFighter(Standing.Pirate));
                }
                crew.Health[i] = 65535;
            }
            crew.Dead = 0;
            dirty = true;
        }

        static void TickPirateCrews(Database db, long now)
        {
            if (!PirateCrewEnabled) return;
            foreach (var system in db.Systems)
            {
                if (system.raceId != Standing.Pirate && system.index != 25) continue;
                int home = db.Stations.Where(s => s.system == system.index &&
                    !Shop.UsesPlayerMarketplace(s.index) &&
                    !OrbitLayout.IsEmptyOrbit(s.index, Session.CompletedWorld ? 20 : Session.CampaignMission))
                    .Select(s => s.index).DefaultIfEmpty(-1).Min();
                if (home < 0) continue;
                string key = PilotStation(home);
                for (int slot = 0; slot < ModAdvancedEconomy.LifePirateCrewsPerBase; slot++)
                {
                    if (life.Crews.Count >= MaxPirateCrews) break;
                    if (life.Crews.Exists(c => c.Home == key && c.Slot == slot)) continue;
                    var crew = new PirateCrew { Home = key, Station = key, Slot = slot };
                    RefitCrew(db, crew, true);
                    life.Crews.Add(crew);
                }
            }
            var busy = new HashSet<string>(shipments.Values.Where(s => s.RaidBase != 0 && s.RaidCrewId != null)
                .Select(s => s.RaidCrewId), StringComparer.Ordinal);
            var targets = shipments.Values.Where(s => s.Amount > 0 && s.FreightTag != 0 && s.RaidOrbit != s.Orbit &&
                s.RaidBase == 0).Select(s => (ship: s, station: db.Stations.Find(st => st.index == s.Orbit)))
                .Where(x => x.station != null && PiratePresence(x.station.system, x.station.index)).ToArray();
            var graph = AdvancedEconomyRoutes.Cached(db);
            var reserved = new HashSet<int>();
            foreach (var crew in life.Crews.OrderBy(c => c.Id, StringComparer.Ordinal))
            {
                if (crew.Slot >= ModAdvancedEconomy.LifePirateCrewsPerBase || busy.Contains(crew.Id) || crew.ReadyAt > now ||
                    !ModWorld.TryResolveStation(crew.Home, out int home) || !ModWorld.TryResolveStation(crew.Station, out int current)) continue;
                if (CrewDestroyed(crew))
                {
                    crew.Station = crew.Home;
                    crew.Returning = false;
                    crew.ReadyAt = CrewBaseReady(now);
                    RefitCrew(db, crew, true); // new group and new individuals, not resurrected casualties
                    continue;
                }
                if (!crew.Returning && !CrewCanRaid(db, crew)) { crew.Returning = true; dirty = true; }
                if (crew.Returning && current == home)
                {
                    RefitCrew(db, crew, false); // surviving registrations retained, lost pilots replaced
                    crew.Returning = false;
                    crew.ReadyAt = CrewBaseReady(now);
                    continue;
                }
                var here = db.Stations.Find(s => s.index == current);
                if (here == null) continue;
                int goal = home;
                if (!crew.Returning)
                {
                    var target = targets.Where(x => !reserved.Contains(x.ship.FreightTag))
                        .Select(x => (x.ship, x.station, distance: graph.Distance(here.system, x.station.system)))
                        .Where(x => x.distance >= 0).OrderBy(x => x.distance).ThenBy(x => x.ship.FreightTag).FirstOrDefault();
                    if (target.ship != null)
                    {
                        goal = target.station.index;
                        reserved.Add(target.ship.FreightTag);
                    }
                    else if (current != home) { crew.Returning = true; dirty = true; }
                }
                if (goal == current) continue;
                var there = db.Stations.Find(s => s.index == goal);
                if (there == null) continue;
                var path = graph.Path(here.system, there.system);
                if (path == null || path.Count == 0) continue;
                int next = goal;
                if (path.Count > 2)
                {
                    int system = path[1];
                    next = db.Systems.Find(s => s.index == system)?.jumpgateStation ?? -1;
                    if (next < 0 || !db.Stations.Exists(s => s.index == next && s.system == system))
                        next = db.Stations.Where(s => s.system == system && !Shop.UsesPlayerMarketplace(s.index))
                            .Select(s => s.index).DefaultIfEmpty(-1).Min();
                }
                if (next < 0) continue;
                crew.Station = PilotStation(next);
                crew.ReadyAt = CrewTravelReady(now);
                dirty = true;
            }
        }

        static PirateCrew AvailablePirateCrew(Database db, Shipment ship)
        {
            string station = PilotStation(ship.Orbit);
            long now = DateTime.UtcNow.Ticks;
            return life.Crews.Where(c => c.Station == station && !c.Returning && c.ReadyAt <= now &&
                c.Slot < ModAdvancedEconomy.LifePirateCrewsPerBase && !CrewDestroyed(c) && CrewCanRaid(db, c))
                .OrderBy(c => c.Id, StringComparer.Ordinal).FirstOrDefault();
        }

        static void AssignPirateCrew(Shipment ship, PirateCrew crew)
        {
            if (crew == null) return;
            ship.RaidCrewId = crew.Id;
            ship.RaidDead = crew.Dead;
            crew.Returning = true; // the crew returns to its home after the job ends
            crew.ReadyAt = CrewTravelReady(DateTime.UtcNow.Ticks);
            dirty = true;
        }

        static PirateCrew CrewOf(Shipment ship) => ship.RaidCrewId == null ? null :
            life.Crews.Find(c => c.Id == ship.RaidCrewId);

        static void RecordCrewDeath(Shipment ship, int slot)
        {
            var crew = CrewOf(ship);
            if (crew == null) return;
            crew.Dead |= 1 << slot;
            crew.Health[slot] = 0;
            if (CrewDestroyed(crew)) crew.ReadyAt = CrewReplacementReady(DateTime.UtcNow.Ticks);
            dirty = true;
        }

        internal static void RecordFreightRaidHull(int orbit, int tag, int hull)
        {
            if (!Physical || hull <= 0 || hull > 65535 || !ModAdvancedEconomy.IsFreightRaidTag(tag)) return;
            int root = ModAdvancedEconomy.FreightRaidBase(tag);
            var ship = shipments.Values.FirstOrDefault(s => s.Orbit == orbit && s.RaidBase == root);
            if (ship == null) return;
            var crew = CrewOf(ship);
            int slot = tag - root;
            if (crew == null || (crew.Dead & (1 << slot)) != 0 || crew.Health[slot] == hull) return;
            crew.Health[slot] = hull;
            dirty = true;
        }

        static string PirateCrewManifest(Database db, Shipment ship)
        {
            var crew = CrewOf(ship);
            if (crew == null) return "";
            var members = new List<string>();
            for (int i = 0; i < CrewSize; i++)
            {
                int hull;
                if (!ModContent.TryResolveShip(crew.Ships[i], out hull) || db.Ship(hull) == null)
                {
                    if ((crew.Dead & (1 << i)) == 0) return "";
                    hull = -1;
                }
                members.Add($"{hull}:{crew.MemberIds[i]}:{crew.Health[i]}");
            }
            return "," + crew.Id + "," + string.Join("/", members);
        }

        static void ReadPirateCrews(JObject root, LifeRoster roster, Dictionary<string, Shipment> cargo)
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            var members = new HashSet<string>(StringComparer.Ordinal);
            var slots = new HashSet<(string, int)>();
            if (root["lifePirateCrews"] != null)
            {
                if (!(root["lifePirateCrews"] is JArray rows) || rows.Count > MaxPirateCrews)
                    throw new JsonException("Invalid pirate crew roster.");
                foreach (var token in rows)
                {
                    if (!(token is JObject row) || row["id"]?.Type != JTokenType.String || row["home"]?.Type != JTokenType.String ||
                        row["station"]?.Type != JTokenType.String || row["slot"]?.Type != JTokenType.Integer ||
                        row["dead"]?.Type != JTokenType.Integer || row["returning"]?.Type != JTokenType.Boolean ||
                        row["readyAt"]?.Type != JTokenType.Integer || !(row["members"] is JArray pilots) ||
                        pilots.Count != CrewSize) throw new JsonException("Invalid pirate crew.");
                    string id = (string)row["id"], home = (string)row["home"], station = (string)row["station"];
                    int slot = (int)row["slot"], dead = (int)row["dead"];
                    long ready = (long)row["readyAt"];
                    if (!ValidFreightPilotId(id) || !ids.Add(id) || string.IsNullOrEmpty(home) || home.Length > 256 ||
                        string.IsNullOrEmpty(station) || station.Length > 256 || slot < 0 || slot >= 8 ||
                        !slots.Add((home, slot)) || dead < 0 || dead >= 1 << CrewSize || ready < 0 || ready > DateTime.MaxValue.Ticks)
                        throw new JsonException("Invalid or duplicate pirate crew.");
                    var crew = new PirateCrew { Id = id, Home = home, Station = station, Slot = slot, Dead = dead,
                        Returning = (bool)row["returning"], ReadyAt = ready, MemberIds = new string[CrewSize],
                        Ships = new string[CrewSize], Health = new int[CrewSize] };
                    for (int i = 0; i < CrewSize; i++)
                    {
                        if (!(pilots[i] is JObject pilot) || pilot["id"]?.Type != JTokenType.String ||
                            pilot["ship"]?.Type != JTokenType.String || pilot["hull"]?.Type != JTokenType.Integer)
                            throw new JsonException("Invalid pirate crew member.");
                        string member = (string)pilot["id"], ship = (string)pilot["ship"];
                        int hull = (int)pilot["hull"];
                        if (!ValidFreightPilotId(member) || !members.Add(member) || string.IsNullOrEmpty(ship) || ship.Length > 256 ||
                            hull < 0 || hull > 65535 || (hull == 0) != ((dead & (1 << i)) != 0))
                            throw new JsonException("Invalid pirate member identity or casualty.");
                        crew.MemberIds[i] = member; crew.Ships[i] = ship; crew.Health[i] = hull;
                    }
                    roster.Crews.Add(crew);
                }
            }
            var busy = new HashSet<string>(StringComparer.Ordinal);
            foreach (var ship in cargo.Values)
            {
                if (ship.RaidCrewId == null) continue;
                var crew = roster.Crews.Find(c => c.Id == ship.RaidCrewId);
                if (ship.RaidBase == 0 || crew == null || !crew.Returning || crew.Dead != ship.RaidDead || !busy.Add(crew.Id))
                    throw new JsonException("Invalid or duplicate active pirate crew assignment.");
            }
        }

        static void WritePirateCrews(JObject root)
        {
            root["lifePirateCrews"] = new JArray(life.Crews.Select(c => new JObject
            {
                ["id"] = c.Id, ["home"] = c.Home, ["station"] = c.Station, ["slot"] = c.Slot,
                ["dead"] = c.Dead, ["returning"] = c.Returning, ["readyAt"] = c.ReadyAt,
                ["members"] = new JArray(Enumerable.Range(0, CrewSize).Select(i => new JObject
                { ["id"] = c.MemberIds[i], ["ship"] = c.Ships[i], ["hull"] = c.Health[i] }))
            }));
        }
    }
}
