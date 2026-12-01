// ModWorldOrbitLife.cs
// ModWorld: station life (drones), traffic races, orbit models, lore and music (part of the partial ModWorld; its fields are in ModWorldNumbering.cs).

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    public static partial class ModWorld
    {
        static LifeSpec ParseLife(ModInfo mod, JToken t, string where)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: \"life\" must be {{ \"scene\", \"loops\": [ ... ] }}");
            foreach (var p in o.Properties())
                if (p.Name != "scene" && p.Name != "loops") Report(mod, $"{where}: unknown life field \"{p.Name}\" (ignored)");
            var life = new LifeSpec { scene = ModJson.Str(o, "scene", "life") };
            if (!(ModJson.Get(o, "loops") is JArray list)) throw new ModJsonException($"{where}: \"life\" needs \"loops\": [ {{ \"points\": [[x, y, z], ...] }} ]");
            if (list.Count > MaxLifeLoops) throw new ModJsonException($"{where}: at most {MaxLifeLoops} life loops a station");
            Vector3 V(JToken a, int at, string what)
            {
                var arr = (JArray)a;
                var v = new Vector3((float)arr[at], (float)arr[at + 1], (float)arr[at + 2]);
                if (Mathf.Abs(v.x) > 1e5f || Mathf.Abs(v.y) > 1e5f || Mathf.Abs(v.z) > 1e5f) throw new ModJsonException($"{where}: a life loop's {what} lies too far out (at most 100000 m)");
                return v;
            }
            bool Numbers(JToken a, int n) => a is JArray arr && arr.Count == n && arr.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float);
            foreach (var e in list)
            {
                if (!(e is JObject l)) throw new ModJsonException($"{where}: a life loop is {{ \"points\", \"count\", \"speed\", \"loop\", \"twoLanes\", \"laneOffset\", \"spots\" }}");
                foreach (var p in l.Properties())
                    if (p.Name != "points" && p.Name != "count" && p.Name != "speed" && p.Name != "loop" && p.Name != "twoLanes" && p.Name != "laneOffset" && p.Name != "spots")
                        Report(mod, $"{where}: unknown life loop field \"{p.Name}\" (ignored)");
                if (!(ModJson.Get(l, "points") is JArray pts) || pts.Count < 2) throw new ModJsonException($"{where}: a life loop needs \"points\": at least two [x, y, z]");
                var loop = new LifeLoop();
                foreach (var pt in pts)
                {
                    if (!Numbers(pt, 3)) throw new ModJsonException($"{where}: a life loop's points are [x, y, z] (the model's metres)");
                    loop.points.Add(V(pt, 0, "point"));
                }
                loop.count = Mathf.Clamp(ModJson.Int(l, "count", 4, StationsFile), 1, MaxLifeDrones);
                loop.speed = Mathf.Clamp(ModJson.Float(l, "speed", 20f, StationsFile), 0.5f, 500f);
                loop.laneOffset = Mathf.Clamp(ModJson.Float(l, "laneOffset", 5f, StationsFile), 0f, 100f);
                loop.loop = ModJson.Bool(l, "loop", true, StationsFile);
                loop.twoLanes = ModJson.Bool(l, "twoLanes", true, StationsFile);
                if (ModJson.Get(l, "spots") is JToken sp)
                {
                    if (!(sp is JArray spots)) throw new ModJsonException($"{where}: a life loop's \"spots\" are [[x, y, z, nx, ny, nz], ...]");
                    foreach (var s in spots.Take(MaxLifeSpots))
                    {
                        if (!Numbers(s, 6)) throw new ModJsonException($"{where}: a weld spot is [x, y, z, nx, ny, nz] (the model's metres, its outward normal)");
                        var n = V(s, 3, "spot normal");
                        if (n.sqrMagnitude < 1e-6f) throw new ModJsonException($"{where}: a weld spot's normal is zero");
                        loop.spots.Add((V(s, 0, "spot"), n.normalized));
                    }
                }
                life.loops.Add(loop);
            }
            return life.loops.Count > 0 ? life : null;
        }
        /// <summary>systems.json "traffic": "mod": only mods' ships fly in the system (no game fighters, freighters, capital
        /// ships or GoF2 pirate events).</summary>
        public static bool ModTrafficOnly(int system) => modTrafficSystems.Contains(system);
        /// <summary>systems.json "traffic": "none": an uninhabited system, no traffic, launches, raids or encounters (it counts
        /// as ModTrafficOnly too, which keeps the pirate events and cruise encounters out).</summary>
        public static bool NoTraffic(int system) => noTrafficSystems.Contains(system);
        /// <summary>systems.json "locals": the races / mod races of the system's local fighters (null: its owner).</summary>
        public static List<int> Locals(int system) => systemLocals.TryGetValue(system, out var l) ? l : null;
        /// <summary>systems.json "raiders": the races / mod races that raid the system (null: the game's rule).</summary>
        public static List<int> Raiders(int system) => systemRaiders.TryGetValue(system, out var l) ? l : null;
        /// <summary>Every orbit's container, asteroid and wreck models (stations.json "orbit.containers" "model" /
        /// "bulletproofModel", "orbit.asteroids" / "orbit.wrecks" "models") with their mods and materials: ModCrates loads them.</summary>
        public static List<(ModInfo mod, string path, List<CustomShipMaterial> materials)> ContainerModels()
        {
            Database.Load();   // (the orbits are read with the database, as the station models are: Models)
            var l = new List<(ModInfo, string, List<CustomShipMaterial>)>();
            foreach (var o in orbits.Values.Concat(systemAsteroids.Values))
            {
                if (o?.owner == null) continue;
                if (o.containerModel != null) l.Add((o.owner, o.containerModel, o.containerMaterials));
                if (o.containerProofModel != null) l.Add((o.owner, o.containerProofModel, o.containerMaterials));
                if (o.asteroidModels != null) foreach (var p in o.asteroidModels) l.Add((o.owner, p, o.asteroidMaterials));   // (and its asteroids')
                if (o.wreckModels != null) foreach (var p in o.wreckModels) l.Add((o.owner, p, o.wreckMaterials));   // (and its wrecks')
                if (o.props != null) foreach (var p in o.props) l.Add((o.owner, p.model, o.propMaterials));   // (and its props)
            }
            foreach (var look in ModEncounters.RiftLooks())   // (the rifts' looks: their rift and portal models)
            {
                if (look.rift != null) l.Add((look.mod, look.rift, look.materials));
                if (look.portal != null) l.Add((look.mod, look.portal, look.materials));
            }
            return l;
        }
        /// <summary>The station's orbit's "locals" (stations.json "orbit.locals"), else its system's.</summary>
        public static List<int> Locals(int system, int station) => OrbitRaces(station, true) ?? Locals(system);
        /// <summary>The station's orbit's "raiders" (stations.json "orbit.raiders"), else its system's.</summary>
        public static List<int> Raiders(int system, int station) => OrbitRaces(station, false) ?? Raiders(system);
        static List<int> OrbitRaces(int station, bool locals)
        {
            var o = OrbitOf(station);
            var refs = o == null ? null : locals ? o.locals : o.raiders;
            if (refs == null) return null;
            var l = new List<int>();
            foreach (var r in refs) if (ModRaces.TryResolve(r, o.owner, out int race)) l.Add(race);
            return l.Count > 0 ? l : null;
        }
        /// <summary>stations.json "subtitle": what the place is ("Satellite Ruins"), under its name on the star map; null without.</summary>
        public static string Subtitle(int station) => stationSubtitle.TryGetValue(station, out var s) ? s : null;
        /// <summary>stations.json "description": the place's lore, on the star map and in its system's news ticker; null without.</summary>
        public static string Description(int station) => stationLore.TryGetValue(station, out var s) ? s : null;
        /// <summary>The stations of 'system' with a description (the ticker's lore items).</summary>
        public static List<int> StationsWithLore(Database db, int system)
        {
            var r = new List<int>();
            if (stationLore.Count == 0) return r;
            foreach (var kv in stationLore)
                if (db.Stations.Find(x => x.index == kv.Key) is StationData st && st.system == system) r.Add(kv.Key);
            r.Sort();
            return r;
        }
        /// <summary>The calm space music a mod gave the station's orbit, else its system (null: the game's).</summary>
        public static AudioClip SpaceMusic(int station) => SpaceMusicName(station) is string n ? ModMusic.Track(n) : null;
        /// <summary>SpaceMusic's track name: the station's own "spaceMusic", else its system's.</summary>
        public static string SpaceMusicName(int station)
        {
            if (stationSpaceMusic.TryGetValue(station, out string name)) return name;
            if (systemSpaceMusic.Count == 0) return null;   // every music change asks: no table lookup without mod music
            var st = Database.Shared.Stations.Find(s => s.index == station);
            return st != null && systemSpaceMusic.TryGetValue(st.system, out name) ? name : null;
        }
        /// <summary>The calm music a mod gave this station's orbit itself (stations.json "spaceMusic"; null: none). It beats
        /// the game's special orbits' tracks (the Kaamo Club, the deep science orbits), a system's doesn't.</summary>
        public static AudioClip OrbitSpaceMusic(int station) => stationSpaceMusic.TryGetValue(station, out string name) ? ModMusic.Track(name) : null;
        /// <summary>A systems.json / stations.json "battleMusic": one track or three (low, medium, full); other counts are
        /// reported and ignored.</summary>
        static void ReadBattleMusic(ModInfo mod, JObject o, string where, Dictionary<int, List<string>> into, int index)
        {
            if (!ModJson.Has(o, "battleMusic")) return;
            var bm = ModJson.Strings(o, "battleMusic");
            if (bm.Count == 1 || bm.Count == 3) into[index] = bm;
            else Report(mod, $"{where}: \"battleMusic\": one track or three (low, medium, full), not {bm.Count}");
        }
        /// <summary>The fight music a mod gave the station's orbit or system for a battle category (1 low, 2 medium, 3 full: the
        /// hostiles around; null: the game's).</summary>
        public static AudioClip BattleMusic(int station, int category) => BattleMusicName(station, category) is string n ? ModMusic.Track(n) : null;
        /// <summary>BattleMusic's track name: the station's own "battleMusic", else its system's.</summary>
        public static string BattleMusicName(int station, int category)
        {
            if (category < 1 || category > 3) return null;
            if (!stationBattleMusic.TryGetValue(station, out var l))   // the orbit's own, else its system's
            {
                if (systemBattleMusic.Count == 0) return null;
                var st = Database.Shared.Stations.Find(s => s.index == station);
                if (st == null || !systemBattleMusic.TryGetValue(st.system, out l)) return null;
            }
            return l[l.Count == 3 ? category - 1 : 0];
        }
        /// <summary>The docked music a mod gave the station or its system (null: the game's).</summary>
        public static AudioClip StationMusic(int station)
        {
            if (stationMusic.TryGetValue(station, out string name)) return ModMusic.Track(name);
            if (systemStationMusic.Count == 0) return null;
            var st = Database.Shared.Stations.Find(s => s.index == station);
            return st != null && systemStationMusic.TryGetValue(st.system, out name) ? ModMusic.Track(name) : null;
        }
    }
}
