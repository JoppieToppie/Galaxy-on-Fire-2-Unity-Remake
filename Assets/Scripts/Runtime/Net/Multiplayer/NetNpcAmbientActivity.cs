using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.Modding;
using UnityEngine;
using Random = UnityEngine.Random;

namespace GoF2Remake.Multiplayer
{
    internal sealed class NpcAmbientWorld
    {
        sealed class AmbientActivityOrbit
        {
            public string Key;
            public int Station;
            public SystemData System;
            public int Owner;
            public int Capacity;
            public bool PirateBase;
            public bool Isolated;
            public int Minimum;
            public readonly List<NpcActivity.AmbientPilot> Ships = new List<NpcActivity.AmbientPilot>();
        }

        readonly Dictionary<string, AmbientActivityOrbit> ambientActivityOrbits =
            new Dictionary<string, AmbientActivityOrbit>(StringComparer.Ordinal);

        internal IEnumerable<(int station, int count, int target)> RaidCounts()
        {
            foreach (var orbit in ambientActivityOrbits.Values)
            {
                var threat = Threat(orbit);
                yield return (orbit.Station, threat.count, threat.target);
            }
        }

        static (int count, int target) Threat(AmbientActivityOrbit orbit)
        {
            int count = 0, target = 0;
            foreach (var entry in orbit.Ships)
            {
                if (entry.Job != NpcActivity.AmbientJob.Raid || entry.Pilot.Hull == 0) continue;
                count++;
                if (target == 0) target = entry.Pilot.Tag;
            }
            return (count, target);
        }

        internal (int count, int target) RaidThreat(int station)
        {
            foreach (var orbit in ambientActivityOrbits.Values)
                if (orbit.Station == station) return Threat(orbit);
            return default;
        }

        internal NpcActivity.Pilot ShippingRaider(int station, int tag = 0)
        {
            foreach (var orbit in ambientActivityOrbits.Values)
                if (orbit.Station == station)
                    return orbit.Ships.Find(entry => entry.Job == NpcActivity.AmbientJob.Raid && entry.Pilot.Hull > 0 &&
                        (tag == 0 || entry.Pilot.Tag == tag))?.Pilot;
            return null;
        }
        internal int OrbitOf(string key) =>
            ambientActivityOrbits.TryGetValue(key, out var orbit) ? orbit.Station : -1;

        internal bool Step(Database db, NpcActivity activity, Func<int, bool> occupied, Action<int> patrolReassigned = null)
        {
            if (!TrafficPlan.ManagedAmbientTraffic) return false;
            bool changed = false;
            int minimum = ModContent.RemakeFeatureValue("npcActivityMinimumPopulation", 2);
            ambientActivityOrbits.Clear();
            var bySystem = new Dictionary<int, List<AmbientActivityOrbit>>();
            foreach (var system in db.Systems)
            {
                if (system.stations == null) continue;
                foreach (int station in system.stations)
                {
                    if (!TrafficPlan.ManagedAmbientOrbit(station, system)) continue;
                    bool? traffic = GameHooks.PlayerStationTraffic?.Invoke(station);
                    float population = traffic == false ? 0f :
                        Mathf.Clamp(traffic == true && system.ambientPopulation <= 0f ? 1f : system.ambientPopulation, 0f, 4f);
                    bool isolated = TrafficPlan.NpcPirateException(station);
                    if (population <= 0f && !isolated) continue;
                    bool hideout = system.index == 25 || system.index == 32 || system.index == 33 ||
                        ModWorld.PirateHideout(system.index);
                    var orbit = new AmbientActivityOrbit
                    {
                        Key = ModWorld.StationKey(station) ?? station.ToString(CultureInfo.InvariantCulture),
                        Station = station, System = system, Owner = NpcFactionWar.OrbitOwner(system, station),
                        Capacity = Mathf.Clamp(Mathf.CeilToInt(population * (hideout ? 6 : 2 + system.securityLevel)), minimum, 16),
                        PirateBase = hideout || isolated, Isolated = isolated, Minimum = minimum
                    };
                    if (ambientActivityOrbits.ContainsKey(orbit.Key)) continue;
                    ambientActivityOrbits.Add(orbit.Key, orbit);
                    if (!bySystem.TryGetValue(system.index, out var orbits)) bySystem[system.index] = orbits = new List<AmbientActivityOrbit>();
                    orbits.Add(orbit);
                }
            }

            if (activity.Ambient.RemoveAll(s => s.Pilot.Hull == 0) > 0) changed = true;
            foreach (var entry in activity.Ambient)
                if (ambientActivityOrbits.TryGetValue(entry.Orbit, out var orbit)) orbit.Ships.Add(entry);

            foreach (var orbit in ambientActivityOrbits.Values)
            {
                if (!occupied(orbit.Station)) changed |= ResolveAmbientSkirmish(activity, orbit);
                orbit.Ships.RemoveAll(ship => ship.Pilot.Hull == 0);
                while (orbit.Ships.Count < orbit.Minimum && RecruitAmbientPilot(db, activity, orbit))
                    changed = true;
                if (orbit.Ships.Count >= orbit.Capacity || (orbit.Ships.Count > 0 && Random.value >= 0.45f)) continue;
                changed |= RecruitAmbientPilot(db, activity, orbit);
            }

            if (!Settings.GateTraffic) return changed;
            foreach (var entry in activity.Ambient)
            {
                if (entry.Job == NpcActivity.AmbientJob.Raid || entry.Pilot.Hull == 0 || !ambientActivityOrbits.TryGetValue(entry.Orbit, out var orbit)) continue;
                if (entry.Stay > 0) { entry.Stay--; changed = true; continue; }
                if (orbit.PirateBase || orbit.Ships.Count <= orbit.Minimum || orbit.System.jumpRoutesTo == null) continue;
                var destinations = new List<AmbientActivityOrbit>();
                foreach (int next in orbit.System.jumpRoutesTo)
                {
                    if (!bySystem.TryGetValue(next, out var neighbours)) continue;
                    foreach (var destination in neighbours)
                        if (!destination.Isolated && !destination.PirateBase && destination.Ships.Count < destination.Capacity &&
                            (entry.Job == NpcActivity.AmbientJob.Haul || destination.Owner == orbit.Owner))
                            destinations.Add(destination);
                }
                if (destinations.Count == 0) continue;
                var pressured = entry.Job == NpcActivity.AmbientJob.Patrol
                    ? destinations.FindAll(destination => Threat(destination).count > 0 &&
                        !destination.Ships.Exists(ship => ship.Job == NpcActivity.AmbientJob.Patrol && ship.Pilot.Hull > 0))
                    : null;
                bool dispatched = pressured != null && pressured.Count > 0;
                if (!dispatched && Random.value >= 0.25f) continue;
                var choices = dispatched ? pressured : destinations;
                var target = choices[Random.Range(0, choices.Count)];
                orbit.Ships.Remove(entry);
                target.Ships.Add(entry);
                if (entry.Job == NpcActivity.AmbientJob.Patrol && (dispatched || orbit.Ships.Count <= orbit.Minimum))
                    patrolReassigned?.Invoke(orbit.Station);
                entry.Orbit = target.Key;
                entry.Stay = 3;
                changed = true;
            }
            return changed;
        }

        internal bool SendRelief(Database db, NpcActivity activity, int station)
        {
            foreach (var orbit in ambientActivityOrbits.Values)
                if (orbit.Station == station && !orbit.PirateBase && orbit.Ships.Count(s => s.Pilot.Hull > 0) < orbit.Capacity)
                    return RecruitAmbientPilot(db, activity, orbit, true);
            return false;
        }

        bool RecruitAmbientPilot(Database db, NpcActivity activity, AmbientActivityOrbit orbit, bool relief = false)
        {
            var job = NpcActivity.AmbientJob.Patrol;
            int race = orbit.Owner;
            var raiders = ModWorld.Raiders(orbit.System.index, orbit.Station);
            var locals = ModWorld.Locals(orbit.System.index, orbit.Station);
            bool hasHauler = orbit.Ships.Exists(x => x.Job == NpcActivity.AmbientJob.Haul);
            bool hasRaider = orbit.Ships.Exists(x => x.Job == NpcActivity.AmbientJob.Raid);
            bool modOnly = ModWorld.ModTrafficOnly(orbit.System.index);
            if (!relief && (orbit.PirateBase || (!hasRaider && orbit.System.securityLevel < 3 && Random.value < 0.2f)))
            {
                job = NpcActivity.AmbientJob.Raid;
                race = !orbit.Isolated && raiders != null && raiders.Count > 0 ? raiders[Random.Range(0, raiders.Count)] : Standing.Pirate;
            }
            else if (!relief && !hasHauler && !modOnly && !ModAdvancedEconomy.EconomyOnlyFreighters && Random.value < 0.25f)
            {
                job = NpcActivity.AmbientJob.Haul;
            }
            else if (locals != null && locals.Count > 0 && !NpcFactionWar.HasCapturedOrbit(orbit.System, orbit.Station))
                race = locals[Random.Range(0, locals.Count)];

            if (!ModNpcFactionWar.ValidRace(race)) return false;
            int hull = job == NpcActivity.AmbientJob.Haul ? (ModRaces.Look(race) == 1 ? 13 : 15) :
                modOnly ? ModTraffic.Pick(race, -1) : NpcTables.RandomFighter(race);
            if (db.Ship(hull) == null) return false;
            var pilot = activity.RecruitAmbient(ModRaces.Get(race)?.key ?? race.ToString(CultureInfo.InvariantCulture));
            if (pilot == null) return false;
            string name = AgentGenerator.RandomName(race, Random.value < 0.5f);
            if (!string.IsNullOrWhiteSpace(name)) pilot.Name = name;
            pilot.Ship = ModContent.FreightShipKey(hull);
            var entry = new NpcActivity.AmbientPilot { Pilot = pilot, Home = orbit.Key, Orbit = orbit.Key, Stay = 3, Job = job };
            activity.Ambient.Add(entry);
            orbit.Ships.Add(entry);
            return true;
        }

        internal bool TryCoverRaid(int station, NpcActivity.Pilot raider, NpcActivity.Pilot victim)
        {
            foreach (var orbit in ambientActivityOrbits.Values)
                if (orbit.Station == station)
                    return CoverWithPatrol(orbit, raider, victim);
            return false;
        }

        static bool CoverWithPatrol(AmbientActivityOrbit orbit, NpcActivity.Pilot raider, NpcActivity.Pilot victim)
        {
            var patrol = orbit.Ships.Find(s => s.Job == NpcActivity.AmbientJob.Patrol &&
                s.Pilot.Hull > 0 && s.Pilot.Faction != raider.Faction && s.Pilot != victim);
            return patrol != null && NpcActivity.PatrolIntercepts(raider, patrol.Pilot, limit => Random.Range(0, limit));
        }

        static void ReportRaiderLoss(NpcActivity activity, int orbit, NpcActivity.Pilot raider)
        {
            activity.RecordRaidDefeat(raider.Tag);
            NetNews.NpcLoss(orbit, raider.Name, "Raider defeated");
        }

        bool ResolveAmbientSkirmish(NpcActivity activity, AmbientActivityOrbit orbit)
        {
            var raider = orbit.Ships.Find(s => s.Job == NpcActivity.AmbientJob.Raid && s.Pilot.Hull > 0);
            if (raider == null) return false;
            var target = orbit.Ships.Find(s => s.Job == NpcActivity.AmbientJob.Haul && s.Pilot.Hull > 0 &&
                s.Pilot.Faction != raider.Pilot.Faction) ??
                orbit.Ships.Find(s => s.Job == NpcActivity.AmbientJob.Patrol && s.Pilot.Hull > 0 &&
                s.Pilot.Faction != raider.Pilot.Faction);
            if (target == null || Random.value >= 0.2f) return false;
            if (target.Job == NpcActivity.AmbientJob.Haul && CoverWithPatrol(orbit, raider.Pilot, target.Pilot))
            {
                if (raider.Pilot.Hull == 0) ReportRaiderLoss(activity, orbit.Station, raider.Pilot);
                return true;
            }
            target.Pilot.Hull = Math.Max(0, target.Pilot.Hull - Random.Range(10, 36));
            if (target.Job == NpcActivity.AmbientJob.Haul && target.Pilot.Hull == 0)
                NetNews.NpcLoss(orbit.Station, target.Pilot.Name, "Hauler lost");
            if (target.Job == NpcActivity.AmbientJob.Patrol)
                raider.Pilot.Hull = Math.Max(0, raider.Pilot.Hull - Random.Range(10, 36));
            if (raider.Pilot.Hull == 0) ReportRaiderLoss(activity, orbit.Station, raider.Pilot);
            return true;
        }
    }
}
