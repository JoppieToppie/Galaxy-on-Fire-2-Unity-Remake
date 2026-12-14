using System.Collections.Generic;
using GoF2Remake.Data;
using GoF2Remake.Flight;
using GoF2Remake.World;
using Newtonsoft.Json;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    internal static class LocalNpcActivity
    {
        const string SaveKey = "__native_npc_activity";
        static Dictionary<string, string> save;
        static NpcActivity activity;
        static NpcAmbientWorld world;
        static NpcResponseBoard responseBoard;
        static float nextResponse;
        static float nextFreightResponse;
        static List<NpcActivity.Route> routes;
        static readonly Dictionary<int, (NpcActivity.Pilot Pilot, int Orbit, NpcActivityView View)> bindings =
            new Dictionary<int, (NpcActivity.Pilot, int, NpcActivityView)>();
        static readonly HashSet<int> ranLive = new HashSet<int>();
        static float nextStep;

        internal static (int count, int target) RaidThreat(int station) =>
            ReferenceEquals(save, Session.ScriptData) ? world?.RaidThreat(station) ?? default : default;

        internal static bool PirateDefeated(int tag) =>
            ReferenceEquals(save, Session.ScriptData) && activity?.DefeatedRaiders.Contains(tag) == true;

        internal static void Tick()
        {
            if (!Settings.NpcActivityEnabled || NetGame.Active || NetGame.SessionGame || Database.Shared == null) return;
            var db = Database.Shared;
            if (!ReferenceEquals(save, Session.ScriptData))
            {
                save = Session.ScriptData;
                world = new NpcAmbientWorld();
                bindings.Clear();
                ranLive.Clear();
                routes = NetState.ReadNpcActivityRoutes(db);
                nextStep = Time.time + 60f;
                nextFreightResponse = 0f;
                try
                {
                    activity = save.TryGetValue(SaveKey, out var text) ? NpcActivity.Read(text) : new NpcActivity();
                }
                catch (JsonException ex)
                {
                    activity = null;
                    Debug.LogError($"Local A-Life data could not be loaded: {ex.Message}");
                    return;
                }
                responseBoard = new NpcResponseBoard(activity);
                world.Step(db, activity, Occupied, responseBoard.PatrolReassigned);
                Refresh(db);
                return;
            }
            if (activity == null) return;
            ObserveResponses();
            if (Time.time >= nextFreightResponse)
            {
                nextFreightResponse = Time.time + 5f;
                bool changed = responseBoard.RefreshFreight(db, world);
                changed |= NetStock.RefreshEmergencySupply(responseBoard, db,
                    station => station == Session.StationIndex && NetOrbit.LocalFreightOrbit == null);
                if (changed) Save();
            }
            if (Time.time < nextStep) return;
            nextStep = Time.time + 60f;
            world.Step(db, activity, Occupied, responseBoard.PatrolReassigned);
            foreach (var route in routes)
            {
                var group = activity.Groups.Find(g => g.Home == route.Home && g.Mine == route.Mine &&
                    g.Faction == route.Faction && g.Raiders == route.Raiders && g.Patrol == route.Patrol && g.OreItem == route.OreItem);
                if (group != null && (responseBoard.EscortHolding(route, group) || responseBoard.ReplacementHolding(route, group))) continue;
                activity.Step(route, tag => ranLive.Contains(tag), max => Random.Range(0, max),
                    world.TryCoverRaid, (r, orbit, amount) =>
                    {
                        NetNews.NpcCargoLost(r, orbit, amount);
                        responseBoard.CargoLost(r, orbit, amount);
                    });
                if (group != null)
                {
                    responseBoard.EscortHolding(route, group);
                    responseBoard.UpdateEscort(group);
                }
            }
            ranLive.Clear();
            Refresh(db);
            foreach (var group in activity.Groups)
            {
                var route = routes.Find(r => r.Home == group.Home && r.Mine == group.Mine &&
                    r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol && r.OreItem == group.OreItem);
                if (route == null || route.OreItem < 0) continue;
                string key = JsonConvert.SerializeObject(new object[] { group.Home, group.Mine, group.Faction, group.Raiders, group.Patrol, group.OreItem });
                int received = AdvancedEconomyLedger.ReceiveNpcOre(route.HomeOrbit, route.OreItem, key, group.Delivered);
                if (received > 0) NetNews.NpcDelivery(route.HomeOrbit, route.OreItem, received);
            }
            AdvancedEconomyLedger.Flush();
        }

        internal static IReadOnlyList<ActivityResponseOffer> Offers(int station) =>
            activity != null && ReferenceEquals(save, Session.ScriptData)
                ? new List<ActivityResponseOffer>(responseBoard.Offers(station)) : null;
        internal static int Progress(int id) => !Settings.NpcActivityEnabled || activity == null ||
            !ReferenceEquals(save, Session.ScriptData) ? -1 : responseBoard.Progress(id, -1);

        internal static void Claim(FreelanceMission mission)
        {
            if (mission.activityResponse != null && activity != null && ReferenceEquals(save, Session.ScriptData))
                responseBoard.Claim(mission.activityResponse, Session.StationIndex, -1, null);
        }

        internal static void RecordSupplyTrade(int station, int item, int sold)
        {
            if (responseBoard == null || !ReferenceEquals(save, Session.ScriptData) ||
                Session.FreelanceMission?.activityResponse is not ActivityResponseOffer offer) return;
            if (responseBoard.RecordSupplyTrade(offer.id, -1, station, item, sold)) Save();
        }

        internal static void Finish(FreelanceMission mission, bool success)
        {
            if (mission.activityResponse == null || activity == null || !ReferenceEquals(save, Session.ScriptData)) return;
            var offer = mission.activityResponse;
            if (!success) { responseBoard.Release(offer.id, -1); return; }
            if (!responseBoard.Finish(offer.id, -1, Session.StationIndex)) return;
            if (offer.kind == ActivityResponseKind.Patrol && world.SendRelief(Database.Shared, activity, offer.destination))
            { Refresh(Database.Shared); return; }
            if (offer.kind == ActivityResponseKind.Recovery)
                Freelance.StockMissionDelivery(offer.destination, offer.item, offer.amount);
            Save();
        }

        static void ObserveResponses()
        {
            var m = Session.FreelanceMission;
            var job = m?.activityResponse;
            var orbit = NetOrbit.LocalFreightOrbit;
            if (job == null || orbit == null || Time.time < nextResponse || !orbit.TryActivityPlayerPosition(out var position)) return;
            nextResponse = Time.time + 1f;
            Vector3? target = job.TracksShip ? orbit.NpcActivityTargetPosition(job.pilotTag) : null;
            if (responseBoard.Observe(job.id, -1, orbit.Station, position, target, 1) && responseBoard.Progress(job.id, -1) > 0)
                Save();
        }

        static bool Occupied(int station) => NetOrbit.LocalFreightOrbit?.Station == station;

        static void Refresh(Database db)
        {
            bindings.Clear();
            NetState.BuildNpcActivityViews(db, activity, routes, world, (pilot, orbit, view) => bindings.Add(view.Tag, (pilot, orbit, view)));
            Save();
        }

        internal static void Save()
        {
            if (activity != null && ReferenceEquals(save, Session.ScriptData))
                save[SaveKey] = activity.Snapshot();
        }

        internal static List<NpcActivityView> Roster(int station)
        {
            var roster = new List<NpcActivityView>();
            if (!Settings.NpcActivityEnabled || !ReferenceEquals(save, Session.ScriptData)) return roster;
            foreach (var entry in bindings.Values)
            {
                if (entry.Orbit != station || entry.Pilot.Hull == 0) continue;
                entry.View.Hull = entry.Pilot.Hull;
                roster.Add(entry.View);
            }
            return roster;
        }

        internal static void Observe(NpcShip ship, int orbit, bool destroyed = false)
        {
            if (!Settings.NpcActivityEnabled || activity == null || !ReferenceEquals(save, Session.ScriptData) ||
                ship?.Target == null || !bindings.TryGetValue(ship.Spec.eventTag, out var entry) ||
                entry.Orbit != orbit || entry.Pilot.Hull == 0)
                return;
            ranLive.Add(ship.Spec.eventTag);
            if (!destroyed && !ship.Target.Alive) return;
            int hull = destroyed ? 0 : Mathf.Clamp(Mathf.RoundToInt(ship.Target.HullFraction * 100f), 1, 100);
            if (hull >= entry.Pilot.Hull) return;
            entry.Pilot.Hull = hull;
            if (destroyed) NetState.PublishNpcLoss(orbit, entry.Pilot, entry.View);
            if (destroyed && entry.View.Ambient == NpcActivity.AmbientJob.Raid)
            {
                activity.RecordRaidDefeat(entry.Pilot.Tag);
                if (!ship.Target.killedByNpc && !ship.Target.killedByRemote &&
                    Session.FreelanceMission?.activityResponse is ActivityResponseOffer offer)
                    responseBoard.RaiderDefeated(offer.id, orbit, entry.Pilot.Tag, -1);
            }
            Save();
        }
    }
}
