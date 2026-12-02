using System;
using System.Collections.Generic;
using System.IO;
using GoF2Remake.Data;
using GoF2Remake.Modding;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Multiplayer
{
    public partial class NetState
    {
        const string NpcActivityOptions = "text/npc-activity.json";
        const int NpcActivityMaxRoutes = 64;
        NpcActivity npcActivity;
        List<NpcActivity.Route> npcActivityRoutes;
        float nextNpcActivityAt;
        bool npcActivityDirty;

        string NpcActivityPath => Path.Combine(NetProfiles.Folder, "npc-activity.json");

        void TickNpcActivity()
        {
            if (Time.unscaledTime < nextNpcActivityAt) return;
            nextNpcActivityAt = Time.unscaledTime + 60f;

            if (npcActivityRoutes == null)
            {
                if (Database.Shared == null) return;
                npcActivityRoutes = ReadNpcActivityRoutes(Database.Shared);
                if (npcActivityRoutes.Count == 0) return;
                try
                {
                    npcActivity = NetProfiles.Enabled && File.Exists(NpcActivityPath)
                        ? NpcActivity.Read(File.ReadAllText(NpcActivityPath))
                        : new NpcActivity();
                }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException || e is JsonException)
                {
                    Debug.LogError($"NPC activity could not load its snapshot: {e.Message}");
                    // Keep the damaged snapshot intact and stop the simulation for this session.
                    return;
                }
            }

            if (npcActivity == null) return;
            foreach (var route in npcActivityRoutes)
                npcActivityDirty |= npcActivity.Step(route, WarOrbitOccupied, limit => UnityEngine.Random.Range(0, limit));
            FlushNpcActivity();
        }

        void FlushNpcActivity()
        {
            if (npcActivityDirty && NetProfiles.Enabled && NetProfiles.Write(NpcActivityPath, npcActivity.Snapshot()))
                npcActivityDirty = false;
        }

        static List<NpcActivity.Route> ReadNpcActivityRoutes(Database db)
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
                        if (homeOrbit == mineOrbit || faction == raiders)
                            throw new ModJsonException("A route needs two orbits and any raider faction must differ from the miner faction.");
                        var route = new NpcActivity.Route
                        {
                            Home = home, Mine = mine, Faction = faction, Raiders = raiders,
                            HomeOrbit = homeOrbit, MineOrbit = mineOrbit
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

        static bool SameNpcActivityRoute(NpcActivity.Route a, NpcActivity.Route b) =>
            a.Home == b.Home && a.Mine == b.Mine && a.Faction == b.Faction && a.Raiders == b.Raiders;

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

        static string NpcActivityRace(JObject row, string field, ModInfo mod)
        {
            var reference = ModJson.Get(row, field)?.ToString();
            if (string.IsNullOrWhiteSpace(reference) || !ModRaces.TryResolve(reference, mod, out int race) || !ModNpcFactionWar.ValidRace(race))
                throw new ModJsonException($"Unknown route faction '{reference}'.");
            return ModRaces.Get(race)?.key ?? race.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
    }
}
