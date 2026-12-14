// ModWorldNumbering.cs
// ModWorld: numbering (part of the partial ModWorld; its fields are in ModWorld.cs).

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
        public static void NoteOriginalCounts(Database db)
        {
            // An empty table is a load that found nothing (an asset import before Resources load), never the size (as
            // ModContent.NoteOriginalCounts): kept, it numbered every mod system and station from 0 (2026-11-02, a reimport in a
            // batch test run: 112 failures).
            if (originalSystems < 0 && db.Systems.Count > 0) originalSystems = db.Systems.Count;
            if (originalStations < 0 && db.Stations.Count > 0) originalStations = db.Stations.Count;
        }
        static void EnsureMapping()
        {
            if (mappedRevision == ModManager.Revision && originalSystems >= 0) return;
            if (originalSystems < 0)
            {
                if (loadingOriginals) return;   // Load's own Apply comes back here while the tables are missing
                loadingOriginals = true;
                try { Database.Load(); }
                finally { loadingOriginals = false; }
                if (originalSystems < 0) return;
            }
            mappedRevision = ModManager.Revision;
            systemIndex.Clear(); stationIndex.Clear(); systemAt.Clear(); stationAt.Clear(); missingSystems.Clear(); missingStations.Clear(); stationLook.Clear();
            bool session = ModManager.InSession;
            int nextSystem = originalSystems, nextStation = originalStations;
            foreach (var mod in ModManager.Active)
            {
                var p = ModContent.Parse(mod);
                foreach (var d in p.systems)
                {
                    if (d.key == null) continue;
                    int i = session ? nextSystem++ : ModRegistry.Assign(ModRegistry.Kind.System, d.key, originalSystems);
                    systemIndex[d.key] = i; systemAt[i] = d;
                }
                foreach (var d in p.stations)
                {
                    if (d.key == null) continue;
                    int i = session ? nextStation++ : ModRegistry.Assign(ModRegistry.Kind.Station, d.key, originalStations);
                    stationIndex[d.key] = i; stationAt[i] = d;
                }
            }
            if (!session)
            {
                foreach (var kv in ModRegistry.All(ModRegistry.Kind.System))
                    if (!systemIndex.ContainsKey(kv.Key) && kv.Value >= originalSystems) missingSystems[kv.Value] = kv.Key;
                foreach (var kv in ModRegistry.All(ModRegistry.Kind.Station))
                    if (!stationIndex.ContainsKey(kv.Key) && kv.Value >= originalStations) missingStations[kv.Value] = kv.Key;
            }
        }
        static bool Resolve(string reference, Dictionary<string, int> keys, int original, Dictionary<int, Def> mods, out int index)
        {
            index = -1;
            if (string.IsNullOrEmpty(reference)) return false;
            if (int.TryParse(reference, out index)) return index >= 0 && (index < original || mods.ContainsKey(index));
            return keys.TryGetValue(reference, out index);
        }
        public static bool TryResolveSystem(string reference, out int index) { EnsureMapping(); return Resolve(reference, systemIndex, originalSystems, systemAt, out index); }
        public static bool TryResolveStation(string reference, out int index) { EnsureMapping(); return Resolve(reference, stationIndex, originalStations, stationAt, out index); }
        public static bool IsModSystem(int i) { EnsureMapping(); return systemAt.ContainsKey(i); }
        /// <summary>The mod that adds the system (null: an original one, or a placeholder).</summary>
        public static ModInfo SystemOwner(int i) { EnsureMapping(); return systemAt.TryGetValue(i, out var d) ? d.mod : null; }
        public static bool IsModStation(int i) { EnsureMapping(); return stationAt.ContainsKey(i); }
        /// <summary>Remake: the tag of the mod that adds the system / station (ModContent.TagOf), null = none.</summary>
        public static string SystemTag(int i) { EnsureMapping(); return systemAt.TryGetValue(i, out var d) ? ModContent.TagOf(d.mod) : null; }
        public static string StationTag(int i) { EnsureMapping(); return stationAt.TryGetValue(i, out var d) ? ModContent.TagOf(d.mod) : null; }
        /// <summary>A placeholder system (Apply): past the original table and no mod that is on adds it, whether the registry
        /// names a mod that is off or gone, or it only fills a gap in the numbering.</summary>
        public static bool IsMissingSystem(int i) { EnsureMapping(); return originalSystems >= 0 && i >= originalSystems && !systemAt.ContainsKey(i); }
        public static bool IsMissingStation(int i) { EnsureMapping(); return missingStations.ContainsKey(i); }
        public static int SystemIndexOf(string key) { EnsureMapping(); return systemIndex.TryGetValue(key, out int i) ? i : -1; }
        /// <summary>A mod's system's key ("mod_id:id"), null for an original one.</summary>
        public static string SystemKey(int i) { EnsureMapping(); return systemAt.TryGetValue(i, out var d) ? d.key : null; }
        /// <summary>A mod's stable station key, or null for an original station.</summary>
        public static string StationKey(int index) { EnsureMapping(); return stationAt.TryGetValue(index, out var d) ? d.key : null; }
        public static int StationIndexOf(string key) { EnsureMapping(); return stationIndex.TryGetValue(key, out int i) ? i : -1; }
        public static IEnumerable<KeyValuePair<int, string>> ActiveSystemKeys() { EnsureMapping(); return systemAt.Select(kv => new KeyValuePair<int, string>(kv.Key, kv.Value.key)).ToList(); }
        public static IEnumerable<KeyValuePair<int, string>> ActiveStationKeys() { EnsureMapping(); return stationAt.Select(kv => new KeyValuePair<int, string>(kv.Key, kv.Value.key)).ToList(); }
        /// <summary>The original station whose model and collision a station uses (a mod's: its "looksLike"; others itself).</summary>
        public static int StationLook(int station) { EnsureMapping(); return stationLook.TryGetValue(station, out int l) ? l : station; }
        /// <summary>A system's own jumpgate model (systems.json "jumpgate"), null: its race's gate.</summary>
        public static StationModel GateModelOf(int system) => gateModels.TryGetValue(system, out var m) ? m : null;
        /// <summary>The key a gate's model is kept under beside the stations' (ModStations: below every station number).</summary>
        public static int GateKey(int system) => -1000 - system;
        /// <summary>A station's custom hangar / bar (stations.json "hangar" / "bar": an interiors.json key; ModInteriors), null: none.</summary>
        public static string HangarKey(int station) => stationHangar.TryGetValue(station, out var k) ? k : null;
        public static string BarKey(int station) => stationBar.TryGetValue(station, out var k) && k != NoBarKey ? k : null;
        /// <summary>stations.json "bar": "none": the station has no Space Lounge (its button hidden, Story.LoungeUnlocked false).</summary>
        public static bool NoBar(int station) => stationBar.TryGetValue(station, out var k) && k == NoBarKey;
        /// <summary>stations.json "facility" (Data.Facilities): "none" (never one), "credits", an item reference ("mod:id" or
        /// a number), or null: the game's own pick.</summary>
        public static string FacilityOf(int station) => stationFacility.TryGetValue(station, out var k) ? k : null;
        /// <summary>The station's own model (null: an original's, "looksLike").</summary>
        public static StationModel ModelOf(int station) => stationModels.TryGetValue(station, out var m) ? m : null;
        /// <summary>Every station with its own model (ModStations loads them).</summary>
        public static IEnumerable<StationModel> Models() { Database.Load(); return stationModels.Values.Concat(gateModels.Values).ToList(); }
        /// <summary>The race whose hangar and bar a station uses (stations.json "interior"; -1: the system's).</summary>
        public static int InteriorRace(int station) => stationInterior.TryGetValue(station, out int r) ? r : -1;
        /// <summary>The race of a station's lounge (stations.json "race"); -1: its system's.</summary>
        public static int StationRace(int station) => stationRaces.TryGetValue(station, out int r) ? r : -1;
        /// <summary>A station's own planet texture (Backdrop's "mod:" name, ModBackdrop), null: the game's.</summary>
        public static string PlanetTexture(int station) => planetTextures.TryGetValue(station, out var t) ? t : null;
        /// <summary>The station's planet as a lit sphere (stations.json "planetSphere"), null: its planetTexture's disc.</summary>
        public static PlanetSphereSpec PlanetSphereOf(int station) => planetSpheres.TryGetValue(station, out var p) ? p : null;
        /// <summary>A station's star map planet image (stations.json "mapTexture", wrapped round the map's sphere; Backdrop's
        /// "mod:" name), null: none (StarMap then shows its planetTexture as a disc, else the game's planet).</summary>
        public static string MapTexture(int station) => mapTextures.TryGetValue(station, out var t) ? t : null;
        /// <summary>The station's planet has a ring on the star map (stations.json "mapRing").</summary>
        public static bool MapRing(int station) => mapRings.Contains(station);
        /// <summary>The station's orbit layout from its mod, null: the game's.</summary>
        public static OrbitSpec OrbitOf(int station) => orbits.TryGetValue(station, out var o) ? o : null;
        /// <summary>A system's own asteroid field (systems.json "asteroids", as an orbit spec), null: none.</summary>
        public static OrbitSpec SystemAsteroidsOf(int system) => systemAsteroids.TryGetValue(system, out var o) ? o : null;
        /// <summary>A station's docking pads outside (stations.json "orbit.pads"), empty = none.</summary>
        public static List<SpacePoints.Point> StationPads(int station) => OrbitOf(station)?.pads ?? new List<SpacePoints.Point>();
        /// <summary>A station's manually placed large-ship external docking points from stations.json orbit.externalDocks.</summary>
        public static List<ExternalDockPointSpec> ExternalDockPoints(int station) => OrbitOf(station)?.externalDocks ?? new List<ExternalDockPointSpec>();
        /// <summary>Pirates hold 'station' of 'system' (stations.json "orbit.pirateHeld", else systems.json "pirateHeld").</summary>
        public static bool PirateHeld(int station, int system) => OrbitOf(station)?.pirateHeld ?? systemPirateHeld.Contains(system);
        /// <summary>Remake (a modder's wish, 2026-10-18): systems.json "pirateHideout", the traffic of the game's pirate loot
        /// orbits (Skor Terpa, Alda: TrafficPlan) on every visit, and none of the pirate events, encounters or fleet battles.</summary>
        public static bool PirateHideout(int system) => systemPirateHideout.Contains(system);
        /// <summary>Remake mods (#325, systems.json "noKhador"): the Khador Drive (slipstream false; a mod jump drive too) or
        /// the Khador Slipstream can't jump from 'from' or to 'to' (either -1 = not checked).</summary>
        public static bool KhadorBlocked(int from, int to, bool slipstream)
        {
            int bit = slipstream ? 2 : 1;
            return (systemNoKhador.TryGetValue(from, out int a) && (a & bit) != 0) || (systemNoKhador.TryGetValue(to, out int b) && (b & bit) != 0);
        }

        /// <summary>The refusal: "{drive} can't be used here." with the drive's name.</summary>
        public static string KhadorBlockedText(string drive) =>
            string.Format(Localization.Extra("khadorBlockedHere", "The {0} can't be used here."), drive);
        /// <summary>The station's planet place on the star map, null: the game's.</summary>
        public static MapPlace MapPlaceOf(int station) => mapPlaces.TryGetValue(station, out var p) ? p : null;
        // ---- Suns and skies ----

        static readonly HashSet<string> ChorusSkyFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "gradient", "stars", "layers", "emissive", "base" };
        static readonly HashSet<string> ChorusGradientFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "up", "bias", "gamma", "colorA", "colorB", "opacity" };
        static readonly HashSet<string> ChorusStarsFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "image", "tiling", "offset", "brightness", "exponent", "curve", "channels", "noise" };
        static readonly HashSet<string> ChorusLayerFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "type", "image", "heading", "elevation", "scale", "rotation", "emissive", "exponent", "opacity",
              "color", "intensity", "channel", "tiling", "offset", "falloff", "sunScatter",
              "up", "min", "max", "bias", "power", "absolute", "invert", "additive" };

        // ---- Parse helpers ----
        static void Unknown(ModInfo mod, JObject o, HashSet<string> known, string where)
        {
            foreach (var p in o.Properties())
                if (!known.Contains(p.Name)) Report(mod, $"{where}: unknown field \"{p.Name}\" (ignored)");
        }

        /// <summary>A Backdrop "mod:" name of an image in the mod (null: none given).</summary>
        static string Image(ModInfo mod, string path, string where)
        {
            if (path == null) return null;
            if (path.StartsWith("gof2:", StringComparison.OrdinalIgnoreCase)) return path;   // the game's own (Resources/GoF2SkyLayers)
            if (!mod.Source.Exists(path)) throw new ModJsonException($"{where}: the image {path} isn't in the mod");
            return BackdropName(mod, path);
        }

        /// <summary>A list of n numbers (null: none given).</summary>
        static float[] Floats(JToken t, int n, string where)
        {
            if (t == null) return null;
            if (!(t is JArray a) || a.Count != n || a.Any(x => x.Type != JTokenType.Float && x.Type != JTokenType.Integer))
                throw new ModJsonException($"{where} must be {n} numbers");
            return a.Select(x => (float)x).ToArray();
        }
        static int InteriorOf(JObject o) => RaceToken(ModJson.Get(o, "interior"));
        /// <summary>A system's "race": 0-3, or a mod race ("mod_id:id", the mod's own id) by its race number.</summary>
        static int RaceOf(JObject o, Def d, ModInfo mod)
        {
            var t = ModJson.Get(o, "race");
            if (t == null) return 0;
            if (t.Type != JTokenType.String) return Mathf.Clamp(ModJson.Int(o, "race", 0, d.file), 0, 3);
            if (ModRaces.TryResolve((string)t, mod, out int race)) return race;
            Report(mod, $"{d.where}: \"race\": {(string)t} is no race (Terran instead)");
            return 0;
        }
        /// <summary>terran / vossk / nivelian / midorian or 0-3; -1 otherwise.</summary>
        static int RaceToken(JToken t)
        {
            if (t == null) return -1;
            if (t.Type == JTokenType.Integer) { int v = (int)t; return v >= 0 && v <= 3 ? v : -1; }
            switch (((string)t ?? "").Trim().ToLowerInvariant())
            {
                case "terran": return 0;
                case "vossk": return 1;
                case "nivelian": return 2;
                case "midorian": return 3;
            }
            return -1;
        }
        static List<(bool, Vector3, Vector3, float)> ReadVolumes(JObject o, Def d)
        {
            if (!ModJson.Has(o, "volumes")) return null;
            if (!(ModJson.Get(o, "volumes") is JArray list)) throw new ModJsonException($"{d.where}: \"volumes\" must be a list");
            var r = new List<(bool, Vector3, Vector3, float)>();
            foreach (var t in list)
            {
                string where = ModJson.Where(t, d.file);
                float[] F(JToken a, int n)
                {
                    if (!(a is JArray arr) || arr.Count != n || !arr.All(FiniteComponent)) return null;
                    var v = new float[n];
                    for (int i = 0; i < n; i++) v[i] = (float)arr[i];
                    return v;
                }
                if (t is JObject vo && vo["box"] != null && F(vo["box"], 6) is float[] b)
                    r.Add((false, new Vector3(b[0], b[1], b[2]), new Vector3(Mathf.Abs(b[3]), Mathf.Abs(b[4]), Mathf.Abs(b[5])), 0f));
                else if (t is JObject so && so["sphere"] != null && F(so["sphere"], 4) is float[] s)
                    r.Add((true, new Vector3(s[0], s[1], s[2]), Vector3.zero, Mathf.Abs(s[3])));
                else throw new ModJsonException($"{where}: a volume is {{ \"box\": [x, y, z, hx, hy, hz] }} or {{ \"sphere\": [x, y, z, r] }} (game units)");
            }
            return r;
        }
        // ---- Station life ----
        /// <summary>stations.json "life" (LifeSpec): { "scene", "loops": [ { "points", "count", "speed", "loop", "twoLanes",
        /// "laneOffset", "spots": [[x, y, z, nx, ny, nz], ...] } ] }, at most MaxLifeLoops loops.</summary>
        public const int MaxLifeLoops = 24, MaxLifeDrones = 40, MaxLifeSpots = 64;
        // ---- Planet spheres ----

        static readonly HashSet<string> ChorusPlanetFields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { "kind", "water", "clouds", "macroNormal", "macroThreshold", "roughnessConstant", "shadedSpecular", "simple", "values", "srgb" };

        // ---- Traffic, lore and music ----

        static readonly string[] AmbienceFields = { "loops", "loop", "adds", "volume", "addVolume", "addEveryMs", "centre", "center", "radius" };

    }
}
