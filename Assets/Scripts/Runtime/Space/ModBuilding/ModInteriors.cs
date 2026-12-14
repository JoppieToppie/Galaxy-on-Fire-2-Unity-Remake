// ModInteriors.cs
// Remake mods: custom hangars and Space Lounge bars (interiors.json), each a glTF / GLB room with named marker nodes (empty
// nodes, matched by name without case; numbered ones by their prefix) that say where things are, so a modder places them in
// Blender instead of typing coordinates:
//   hangar: "pad" (the player's ship stands on it, required), "camera" (required) + "camera_target" (where it looks; default
//           the pad), "parked_1", "parked_2"... (parked ships' pads), "gate" + "gate_out" (the forcefield's centre and a point
//           outside it: the hangar flights fly through there; none = no flights), "light" (the key light shines from there
//           toward the pad); with "dock": "es2" also "ship" + "ship_ahead" (where the docked ship's centre sits and a point
//           ahead of its nose), "takeoff" + "takeoff_ahead" (where EVERSPACE 2's take-off ends and a point ahead of it) and
//           "dock_zone" (the centre of the box the ship docks from, "dockZone" [half x, y, z] metres, the dock's own axes)
//   bar:    "camera" + "camera_target" (the resting view, required), "camera_start" + "camera_start_target" (the first visit's
//           glide from there; default the resting view), "visitor_1", "visitor_2"... (where visitors stand, at least one),
//           "light" (default: the system's sun, like the originals)
// interiors.json: [ { "id", "type": "hangar" | "bar", "model", "scale" (default 1: the glTF's metres), "materials" (like
// ships.json's), "fov" (vertical degrees; default the originals': hangar 46, bar 69), "near" / "far" (metres), hangar:
// "startYaw" (degrees the player's ship is turned to), "parkedMax" (default the parked pads' count), "flights" (default true),
// "cruise" (metres above the floor the flights cross at), "gateSpan" [low, high] (heights the forcefield can be passed at),
// "dock": "es2" (EVERSPACE 2's docking, World.Es2Dock: the room is the station's own model, docked from the station's orbit
// and taken off from it; no hangar flights), "rise" (metres the take-off first climbs; default 14), "dockZone",
// "dockSound" / "undockSound" (the mod's sounds by name, played as the docking / take-off starts), "dust" (a 6 x 6 flipbook
// image, its red / grey the opacity: the docking's landing dust, World.Es2Dock; none without it), "dockAnimation" /
// "takeOffAnimation" (false: no docking / take-off flight), "cameraFollowsShip" (false: the camera stays on camera_target),
// both: "ambient" [r, g, b], "lightIntensity", "fog" [r, g, b, end metres], "markers": { "pad": [x, y, z], ... } (the
// markers placed in the Mod Builder, room metres; they win over the model's nodes of the same name), "particles": [ { "at":
// [x, y, z] (room metres), "emitters": [ Data.CustomForkEmitter, ... ] } ] (Fork Particle Studio emitters run there:
// ForkParticles; the GoF3 Manticore hangar's welding sparks) } ]
// "model" may be one of the game's rooms ("gof2:hangar_terran", "gof2:bar_vossk"): then the markers come from "markers".
// A station picks them (stations.json "hangar" / "bar": "mod_id:interior_id", or a race name like "interior"). Built by
// ModStations with the station models (all in the background at the main menu's start); the room's own glTF cameras and
// lights are removed (the station camera and key light do that work). While a room isn't built, or when it failed, the
// station falls back to its race's room.

using System;
using System.Collections.Generic;
using System.Linq;
using GoF2Remake.Data;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static class ModInteriors
    {
        public const string File = "interiors.json";

        static readonly HashSet<string> Fields = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "id", "type", "model", "scale", "materials", "fov", "near", "far", "startYaw", "parkedMax", "flights", "cruise", "gateSpan",
            "ambient", "lightIntensity", "fog", "markers", "dock", "rise", "dockZone", "dockSound", "undockSound", "dust", "particles",
            "dockAnimation", "takeOffAnimation", "cameraFollowsShip", "visitorGlow", "visitorGlowColor", "lights",
        };

        /// <summary>One interiors.json entry.</summary>
        public class Def
        {
            public ModInfo mod;
            public string key, id, model, label;
            public bool hangar;
            public float scale = 1f, fov = -1f, near = -1f, far = -1f, startYaw = float.NaN, lightIntensity = -1f, cruise = float.NaN;
            public int parkedMax = -1;
            public bool flights = true;
            /// <summary>"dock": "es2": EVERSPACE 2's docking and take-off (World.Es2Dock).</summary>
            public bool es2Dock;
            /// <summary>"rise": metres the ES2 take-off climbs before it turns out (BP_DockableStation TakeOffHeight x the scale).</summary>
            public float rise = 14f;
            /// <summary>"dockZone": the half extents (metres, the dock's axes) of the box the ship docks from.</summary>
            public Vector3 dockZone = new Vector3(196f, 84f, 196f);
            /// <summary>"dockSound" / "undockSound": the mod's sounds (ModSounds.Named) the docking and the take-off play.</summary>
            public string dockSound, undockSound;
            /// <summary>"dust": the landing dust's flipbook (6 x 6 frames, its red / grey channel the opacity; P_Vehicle_LandingDust's
            /// T_Smoke_001_M), or null for none.</summary>
            public string dust;
            /// <summary>"dockAnimation" / "takeOffAnimation" (default true): false cuts straight to docked / to the take-off's
            /// end. "cameraFollowsShip" (default true): false keeps the dock's camera on "camera_target".</summary>
            public bool dockAnimation = true, takeOffAnimation = true, cameraFollowsShip = true;
            public Vector2? gateSpan;
            /// <summary>A bar's "visitorGlow" (a PNG of the mod: the visitors' glow in place of its race's) and "visitorGlowColor"
            /// [r, g, b] (a tint over it; a Discord request, 2026-12-01); null = the race's.</summary>
            public string visitorGlow;
            public Color? visitorGlowColor;
            /// <summary>"lights": true or an intensity factor (a Discord request, 2026-12-01): the glTF's own lamps
            /// (KHR_lights_punctual, which glTFast imports) stay, without shadows, their range scaled with the room; 0 = removed,
            /// as before.</summary>
            public float lights;
            public Color? ambient, fogColor;
            public float fogEnd;
            public List<CustomShipMaterial> materials = new List<CustomShipMaterial>();
            /// <summary>"markers": placed in the Mod Builder (room metres), over the model's nodes.</summary>
            public readonly Dictionary<string, Vector3> markers = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
            /// <summary>"particles": Fork emitters at points of the room (room metres; ForkParticles), each point's list.</summary>
            public readonly List<(Vector3 at, List<CustomForkEmitter> emitters)> particles = new List<(Vector3, List<CustomForkEmitter>)>();
        }

        /// <summary>A built room: its template and its markers (room-root space, Unity metres).</summary>
        public class Room
        {
            public Def def;
            public GameObject template;
            public Vector3 pad, camera, cameraTarget, cameraStart, cameraStartTarget, light, gate, gateOut;
            /// <summary>"dock": "es2": the docked ship's centre and a point ahead of it, the take-off's end and a point ahead,
            /// the dock zone's centre.</summary>
            public Vector3 ship, shipAhead, takeoff, takeoffAhead, dockZone;
            public bool hasLight, hasGate, hasStart, es2Dock;
            public readonly List<Vector3> parked = new List<Vector3>(), visitors = new List<Vector3>();
            /// <summary>A hangar's "route_1", "route_2"... (a Discord request, 2026-12-01: ships flew through walls): the points
            /// the flights pass in order from inside the gate toward the pads (take-offs the same backwards).</summary>
            public readonly List<Vector3> route = new List<Vector3>();
            /// <summary>Every marker found (the model's nodes and "markers"), for the Mod Builder.</summary>
            public readonly Dictionary<string, Vector3> markers = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>The markers' names: hangar pad, camera, camera_target, gate, gate_out, light, parked_N; bar camera,
        /// camera_target, camera_start, camera_start_target, light, visitor_N.</summary>
        public static readonly string[] HangarMarkers = { "pad", "camera", "camera_target", "gate", "gate_out", "light",
                                                          "ship", "ship_ahead", "takeoff", "takeoff_ahead", "dock_zone" };
        public static readonly string[] BarMarkers = { "camera", "camera_target", "camera_start", "camera_start_target", "light" };

        static bool MarkerName(string n) =>
            HangarMarkers.Contains(n, StringComparer.OrdinalIgnoreCase) || BarMarkers.Contains(n, StringComparer.OrdinalIgnoreCase);

        /// <summary>The built room of an interior key (null: not built, or none).</summary>
        public static Room Built(string key) => key != null && rooms.TryGetValue(key, out var r) && r.template != null ? r : null;

        static readonly Dictionary<string, Def> defs = new Dictionary<string, Def>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Room> rooms = new Dictionary<string, Room>(StringComparer.OrdinalIgnoreCase);
        static int parsedRevision = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { defs.Clear(); rooms.Clear(); parsedRevision = -1; }

        /// <summary>Every interior of the mods that are on (read again when the mods change).</summary>
        public static IEnumerable<Def> All()
        {
            if (parsedRevision != ModManager.Revision)
            {
                parsedRevision = ModManager.Revision;
                defs.Clear();
                foreach (var mod in ModManager.Active)
                {
                    try { Read(mod); }
                    catch (ModJsonException e) { Warn(mod, e.Message); }
                }
            }
            return defs.Values.ToList();
        }

        static float Coordinate(JToken value)
        {
            if ((value.Type == JTokenType.Integer || value.Type == JTokenType.Float) && float.IsFinite((float)(double)value)) return (float)(double)value;
            throw new ModJsonException($"{ModJson.Where(value, File)}: expected a finite number");
        }

        internal static bool TryMarkerNumber(string name, string prefix, out int number)
        {
            number = 0;
            if (!name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return false;
            string rest = name.Substring(prefix.Length).TrimStart('_', ' ', '.', '-');
            return int.TryParse(rest, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out number);
        }

        static void Read(ModInfo mod)
        {
            var token = ModJson.Read(mod.Source, File);
            if (token == null) return;
            if (!(token is JArray list)) throw new ModJsonException($"{File}: must be a list [ {{ ... }}, ... ]");
            foreach (var t in list)
            {
                string where = ModJson.Where(t, File);
                if (!(t is JObject o)) throw new ModJsonException($"{where}: each entry must be an object {{ ... }}");
                foreach (var prop in o.Properties())
                    if (!Fields.Contains(prop.Name)) Warn(mod, $"{ModJson.Where(prop, File)}: unknown field \"{prop.Name}\" (ignored)");
                string id = ModJson.Str(o, "id"), type = ModJson.Str(o, "type", "").ToLowerInvariant(), model = ModJson.Str(o, "model");
                if (!ModManifest.ValidId(id ?? "")) throw new ModJsonException($"{where}: \"id\" is missing or uses more than a-z, 0-9, _ and -");
                if (type != "hangar" && type != "bar") throw new ModJsonException($"{where}: \"type\" must be hangar or bar");
                if (string.IsNullOrEmpty(model)) throw new ModJsonException($"{where}: \"model\" (a glTF / GLB file) is missing");
                var d = new Def
                {
                    mod = mod, id = id, key = mod.Id + ":" + id, model = model, label = id, hangar = type == "hangar",
                    scale = Mathf.Max(0.001f, ModJson.Float(o, "scale", 1f, File)),
                    fov = ModJson.Float(o, "fov", -1f, File), near = ModJson.Float(o, "near", -1f, File), far = ModJson.Float(o, "far", -1f, File),
                    startYaw = ModJson.Has(o, "startYaw") ? ModJson.Float(o, "startYaw", 0f, File) : float.NaN,
                    parkedMax = ModJson.Int(o, "parkedMax", -1, File),
                    flights = ModJson.Bool(o, "flights", true, File),
                    cruise = ModJson.Has(o, "cruise") ? ModJson.Float(o, "cruise", 0f, File) : float.NaN,
                    lightIntensity = ModJson.Float(o, "lightIntensity", -1f, File),
                    rise = ModJson.Float(o, "rise", 14f, File),
                    dockSound = ModJson.Str(o, "dockSound"), undockSound = ModJson.Str(o, "undockSound"),
                    dust = ModJson.Str(o, "dust"),
                    dockAnimation = ModJson.Bool(o, "dockAnimation", true, File),
                    takeOffAnimation = ModJson.Bool(o, "takeOffAnimation", true, File),
                    cameraFollowsShip = ModJson.Bool(o, "cameraFollowsShip", true, File),
                };
                string dock = ModJson.Str(o, "dock", "");
                if (!string.IsNullOrEmpty(dock))
                {
                    if (!string.Equals(dock, "es2", StringComparison.OrdinalIgnoreCase)) throw new ModJsonException($"{where}: \"dock\" must be \"es2\"");
                    if (type != "hangar") throw new ModJsonException($"{where}: \"dock\" is a hangar's");
                    d.es2Dock = true;
                }
                d.visitorGlow = ModJson.Str(o, "visitorGlow");
                if (ModJson.Get(o, "visitorGlowColor") is JToken vg)
                {
                    if (!(vg is JArray va) || va.Count != 3) throw new ModJsonException($"{where}: \"visitorGlowColor\" must be [r, g, b] (0..1)");
                    d.visitorGlowColor = new Color(Coordinate(va[0]), Coordinate(va[1]), Coordinate(va[2]));
                }
                if (ModJson.Get(o, "lights") is JToken lt)
                {
                    if (lt.Type == JTokenType.Boolean) d.lights = (bool)lt ? 1f : 0f;
                    else if (lt.Type == JTokenType.Integer || lt.Type == JTokenType.Float) d.lights = Mathf.Max(0f, (float)lt);
                    else throw new ModJsonException($"{where}: \"lights\" must be true / false or an intensity factor");
                }
                if (ModJson.Get(o, "dockZone") is JArray dz && dz.Count == 3) d.dockZone = new Vector3(Coordinate(dz[0]), Coordinate(dz[1]), Coordinate(dz[2]));
                if (ModJson.Get(o, "gateSpan") is JArray gs && gs.Count == 2) d.gateSpan = new Vector2(Coordinate(gs[0]), Coordinate(gs[1]));
                if (ModJson.Get(o, "ambient") is JArray am && am.Count == 3) d.ambient = new Color(Coordinate(am[0]), Coordinate(am[1]), Coordinate(am[2]));
                if (ModJson.Get(o, "fog") is JArray fg && fg.Count == 4) { d.fogColor = new Color(Coordinate(fg[0]), Coordinate(fg[1]), Coordinate(fg[2])); d.fogEnd = Coordinate(fg[3]); }
                if (ModJson.Get(o, "markers") is JObject mk)
                    foreach (var prop in mk.Properties())
                    {
                        if (!(prop.Value is JArray a) || a.Count != 3) throw new ModJsonException($"{ModJson.Where(prop, File)}: a marker is [x, y, z] (metres)");
                        d.markers[prop.Name.Trim()] = new Vector3(Coordinate(a[0]), Coordinate(a[1]), Coordinate(a[2]));
                    }
                if (ModJson.Get(o, "materials") is JArray mats)
                    foreach (var m in mats) d.materials.Add(JsonUtility.FromJson<CustomShipMaterial>(m.ToString()));
                if (ModJson.Get(o, "particles") is JArray spots)
                    foreach (var spot in spots)
                    {
                        string sw = ModJson.Where(spot, File);
                        if (!(spot is JObject so) || !(so["at"] is JArray at) || at.Count != 3 || !(so["emitters"] is JArray ems))
                            throw new ModJsonException($"{sw}: a \"particles\" entry is {{ \"at\": [x, y, z] (metres), \"emitters\": [ ... ] }}");
                        var kept = new List<CustomForkEmitter>();
                        foreach (var e in ems)
                        {
                            var em = JsonUtility.FromJson<CustomForkEmitter>(e.ToString());
                            if (em?.Any == true) kept.Add(em);
                            else Warn(mod, $"{ModJson.Where(e, File)}: an emitter needs a \"texture\" and a \"life\" (left out)");
                        }
                        d.particles.Add((new Vector3(Coordinate(at[0]), Coordinate(at[1]), Coordinate(at[2])), kept));
                    }
                if (defs.ContainsKey(d.key)) throw new ModJsonException($"{where}: the id \"{id}\" is used twice");
                defs[d.key] = d;
            }
        }

        /// <summary>An interior key ("mod_id:interior_id") of the given type, or null.</summary>
        public static Def Find(string key, bool hangar)
        {
            if (string.IsNullOrEmpty(key)) return null;
            All();
            return defs.TryGetValue(key, out var d) && d.hangar == hangar ? d : null;
        }

        /// <summary>The built room of a station's custom hangar / bar (null: none, or not built: the race's room).</summary>
        public static Room HangarOf(int station) => RoomFor(ModWorld.HangarKey(station), true);
        public static Room BarOf(int station) => RoomFor(ModWorld.BarKey(station), false);
        /// <summary>The station's built hangar when it docks EVERSPACE 2's way ("dock": "es2"), else null.</summary>
        public static Room Es2DockOf(int station) => HangarOf(station) is Room r && r.es2Dock ? r : null;

        static Room RoomFor(string key, bool hangar)
        {
            var d = Find(key, hangar);
            return d != null && rooms.TryGetValue(d.key, out var r) && r.template != null ? r : null;
        }

        internal static void Clear()
        {
            foreach (var r in rooms.Values) if (r.template != null) UnityEngine.Object.Destroy(r.template);
            rooms.Clear();
        }

        /// <summary>ModStations: the template around the instantiated glTF scene, its markers read, its cameras / lights gone.
        /// Null (warned) when a required marker is missing.</summary>
        internal static GameObject Build(Def d, GameObject model)
        {
            var root = new GameObject("interior " + d.key);
            model.name = "room";
            model.transform.SetParent(root.transform, false);
            model.transform.localPosition = Vector3.zero;
            model.transform.localRotation = Quaternion.identity;
            model.transform.localScale = Vector3.one * d.scale;
            foreach (var c in model.GetComponentsInChildren<Camera>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach (var l in model.GetComponentsInChildren<Light>(true))
            {
                if (d.lights <= 0f) { UnityEngine.Object.DestroyImmediate(l); continue; }
                // shortcut: the range follows "scale" only, not a scaled parent of the room; fine while rooms sit unscaled.
                l.shadows = LightShadows.None;
                l.intensity *= d.lights;
                l.range *= d.scale;
            }
            var renderers = model.GetComponentsInChildren<Renderer>(true);
            if (d.materials.Count > 0)
            {
                var mats = new Material[d.materials.Count];
                for (int i = 0; i < mats.Length; i++) mats[i] = ModMaterials.FromSpec(d.mod, d.materials[i], $"{d.key} {d.materials[i].mesh}{d.materials[i].submesh}");
                foreach (var r in renderers)
                {
                    var mesh = ModShipBuilder.MeshOf(r);
                    var assigned = r.sharedMaterials;
                    int count = Mathf.Max(1, mesh != null ? mesh.subMeshCount : assigned.Length);
                    if (assigned.Length != count) Array.Resize(ref assigned, count);
                    for (int s = 0; s < count; s++) { var m = ModShipBuilder.MaterialFor(d.materials, mats, r.name, s, assigned[s] != null ? assigned[s].name : null); if (m != null) assigned[s] = m; }
                    r.sharedMaterials = assigned;
                }
            }
            foreach (var r in renderers) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On; r.receiveShadows = true; }

            // The markers, by name (room-root space).
            var marks = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);
            var numbered = new List<(string name, int n, Vector3 pos)>();
            foreach (var t in model.GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.Trim();
                var p = root.transform.InverseTransformPoint(t.position);
                if (!marks.ContainsKey(n)) marks[n] = p;
                foreach (string prefix in new[] { "parked", "visitor", "route" })
                    if (TryMarkerNumber(n, prefix, out int k))
                    {
                        numbered.Add((prefix, k, p));
                    }
            }
            // The Mod Builder's markers ("markers") over the model's nodes of the same name / number.
            foreach (var kv in d.markers)
            {
                marks[kv.Key] = kv.Value;
                foreach (string prefix in new[] { "parked", "visitor", "route" })
                    if (TryMarkerNumber(kv.Key, prefix, out int k))
                    {
                        numbered.RemoveAll(x => x.name == prefix && x.n == k);
                        numbered.Add((prefix, k, kv.Value));
                    }
            }
            bool Has(string name, out Vector3 v) => marks.TryGetValue(name, out v);
            var room = new Room { def = d, template = root };
            if (d.hangar)
            {
                if (!Has("pad", out room.pad)) return Fail(d, root, "a hangar needs a \"pad\" marker (where the player's ship stands)");
                if (!Has("camera", out room.camera)) return Fail(d, root, "a hangar needs a \"camera\" marker");
                room.cameraTarget = Has("camera_target", out var ct) ? ct : room.pad;
                room.hasGate = Has("gate", out room.gate) && Has("gate_out", out room.gateOut);
                foreach (var p in numbered.Where(x => x.name == "parked").OrderBy(x => x.n)) room.parked.Add(p.pos);
                foreach (var p in numbered.Where(x => x.name == "route").OrderBy(x => x.n)) room.route.Add(p.pos);
                if (d.es2Dock)
                {
                    room.es2Dock = Has("ship", out room.ship) && Has("ship_ahead", out room.shipAhead)
                                   && Has("takeoff", out room.takeoff) && Has("takeoff_ahead", out room.takeoffAhead);
                    if (!room.es2Dock) Warn(d.mod, $"{File}: \"{d.id}\": \"dock\": \"es2\" needs \"ship\", \"ship_ahead\", \"takeoff\" and \"takeoff_ahead\" markers (docked the GoF2 way meanwhile)");
                    room.dockZone = Has("dock_zone", out var dzc) ? dzc : room.pad;
                }
            }
            else
            {
                if (!Has("camera", out room.camera)) return Fail(d, root, "a bar needs a \"camera\" marker");
                if (!Has("camera_target", out room.cameraTarget)) return Fail(d, root, "a bar needs a \"camera_target\" marker (where the camera looks)");
                room.hasStart = Has("camera_start", out room.cameraStart);
                room.cameraStartTarget = Has("camera_start_target", out var cst) ? cst : room.cameraTarget;
                foreach (var p in numbered.Where(x => x.name == "visitor").OrderBy(x => x.n)) room.visitors.Add(p.pos);
                if (room.visitors.Count == 0) return Fail(d, root, "a bar needs \"visitor_1\", \"visitor_2\"... markers (where visitors stand)");
            }
            room.hasLight = Has("light", out room.light);
            foreach (var kv in marks)
                if (MarkerName(kv.Key)) room.markers[kv.Key] = kv.Value;
            foreach (var x in numbered) room.markers[x.name + "_" + x.n] = x.pos;
            AddParticles(d, root);
            rooms[d.key] = room;
            return root;
        }

        /// <summary>The room's "particles" (ForkParticles) into its template, one material per texture.</summary>
        static void AddParticles(Def d, GameObject root)
        {
            var mats = new Dictionary<string, Material>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < d.particles.Count; i++)
                for (int j = 0; j < d.particles[i].emitters.Count; j++)
                {
                    var em = d.particles[i].emitters[j];
                    if (!mats.TryGetValue(em.texture, out var mat))
                    {
                        mat = mats[em.texture] = ModMaterials.ForkParticles(d.mod, em.texture, $"{d.key} particles {em.texture}");
                        if (mat == null) Warn(d.mod, $"{File}: \"{d.id}\": \"particles\": no image \"{em.texture}\" (its emitters left out)");
                    }
                    if (mat != null) ForkParticles.Add(root.transform, $"particles {i + 1}.{j + 1}", d.particles[i].at, em, mat);
                }
        }

        static GameObject Fail(Def d, GameObject root, string why)
        {
            Warn(d.mod, $"{File}: \"{d.id}\": {why}");
            UnityEngine.Object.Destroy(root);
            return null;
        }

        static void Warn(ModInfo mod, string message)
        {
            if (!mod.Warnings.Contains(message)) mod.Warnings.Add(message);
            Debug.LogWarning($"Mods: {mod.Id}: {message}");
        }
    }
}
