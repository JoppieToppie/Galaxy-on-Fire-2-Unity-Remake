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
                world.Step(db, activity, Occupied);
                Refresh(db);
                return;
            }
            if (activity == null || Time.time < nextStep) return;
            nextStep = Time.time + 60f;
            world.Step(db, activity, Occupied);
            foreach (var route in routes)
                activity.Step(route, tag => ranLive.Contains(tag), max => Random.Range(0, max), world.TryCoverRaid, NetNews.NpcCargoLost);
            ranLive.Clear();
            Refresh(db);
            foreach (var group in activity.Groups)
            {
                var route = routes.Find(r => r.Home == group.Home && r.Mine == group.Mine &&
                    r.Faction == group.Faction && r.Raiders == group.Raiders && r.Patrol == group.Patrol);
                if (route == null || route.OreItem < 0) continue;
                string key = JsonConvert.SerializeObject(new[] { group.Home, group.Mine, group.Faction, group.Raiders });
                int received = AdvancedEconomyLedger.ReceiveNpcOre(route.HomeOrbit, route.OreItem, key, group.Delivered);
                if (received > 0) NetNews.NpcDelivery(route.HomeOrbit, route.OreItem, received);
            }
            AdvancedEconomyLedger.Flush();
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
                activity.RecordRaidDefeat(entry.Pilot.Tag);
            Save();
        }
    }
}
