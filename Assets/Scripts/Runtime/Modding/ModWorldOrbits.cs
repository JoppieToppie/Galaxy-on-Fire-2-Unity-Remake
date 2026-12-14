// ModWorldOrbits.cs
// ModWorld: stations.json "orbit" (ParseOrbit, the OrbitSpec) and "mapPlace" (part of the partial ModWorld; its fields are in ModWorldNumbering.cs).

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
        // ---- Orbit layout ----
        static Vector3? Xyz(JObject o, string key, string where)
        {
            var t = ModJson.Get(o, key);
            if (t == null) return null;
            if (!(t is JArray a) || a.Count != 3 || a.Any(v => v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                throw new ModJsonException($"{where}: \"{key}\" must be [x, y, z] (game units)");
            var p = new Vector3((float)a[0], (float)a[1], (float)a[2]);
            if (Mathf.Abs(p.x) > 1e6f || Mathf.Abs(p.y) > 1e6f || Mathf.Abs(p.z) > 1e6f) throw new ModJsonException($"{where}: \"{key}\" lies too far out (at most 1000000 units)");
            return p;
        }
        /// <summary>stations.json "orbit" (see OrbitSpec). 'mod' reports the ores it can't resolve when 'resolve' is set
        /// (Apply; Parse only checks the shape).</summary>
        internal static OrbitSpec ParseOrbit(ModInfo mod, JToken t, string where, Func<string, int> resolve)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: \"orbit\" must be an object {{ \"station\": ..., \"asteroids\": ... }}");
            foreach (var p in o.Properties())
                if (!OrbitFields.Contains(p.Name)) Report(mod, $"{where}: unknown orbit field \"{p.Name}\" (ignored)");
            var s = new OrbitSpec { owner = mod };
            if (ModJson.Get(o, "station") is JToken st)
            {
                if (st.Type == JTokenType.Boolean) s.station = (bool)st ? 1 : 0;
                else if (st.Type == JTokenType.String && ((string)st).Equals("nodock", StringComparison.OrdinalIgnoreCase)) s.station = 2;
                else throw new ModJsonException($"{where}: orbit \"station\" is true, false (an empty orbit) or \"nodock\" (its model, no docking)");
            }
            if (ModJson.Get(o, "jumpgate") is JToken jg)
            {
                if (jg.Type != JTokenType.Boolean) throw new ModJsonException($"{where}: orbit \"jumpgate\" is true or false");
                s.jumpgate = (bool)jg;
            }
            s.jumpgatePosition = Xyz(o, "jumpgatePosition", where);
            s.arrival = Xyz(o, "arrival", where);
            if (ModJson.Get(o, "pirateHeld") is JToken held)
            {
                if (held.Type != JTokenType.Boolean) throw new ModJsonException($"{where}: orbit \"pirateHeld\" is true or false");
                s.pirateHeld = (bool)held;
            }
            if (ModJson.Get(o, "externalDocks") is JToken docksToken)
            {
                if (!(docksToken is JArray dockList)) throw new ModJsonException($"{where}: orbit \"externalDocks\" must be a list [ {{ \"position\": [x, y, z], \"rotation\": [x, y, z] }} ]");
                s.externalDocks = new List<ExternalDockPointSpec>();
                foreach (var pt in dockList)
                {
                    if (!(pt is JObject po) || !(Xyz(po, "position", where) is Vector3 at))
                        throw new ModJsonException($"{where}: each external docking point needs \"position\": [x, y, z]");
                    Vector3 rotation = Vector3.zero;
                    if (ModJson.Get(po, "rotation") is JToken rt)
                    {
                        if (!(rt is JArray ra) || ra.Count != 3 || ra.Any(v => v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                            throw new ModJsonException($"{where}: an external docking point's \"rotation\" must be Euler degrees [x, y, z]");
                        rotation = new Vector3((float)ra[0], (float)ra[1], (float)ra[2]);
                        if (Mathf.Abs(rotation.x) > 360f || Mathf.Abs(rotation.y) > 360f || Mathf.Abs(rotation.z) > 360f)
                            throw new ModJsonException($"{where}: external docking point rotations must be within -360..360 degrees");
                    }
                    s.externalDocks.Add(new ExternalDockPointSpec { position = at, rotation = rotation });
                }
                if (s.externalDocks.Count == 0) s.externalDocks = null;
            }
            if (ModJson.Get(o, "pads") is JToken padsToken)
            {
                // Like npcships.json's "docking.pads": the approach 2000 units above the pad unless given, facing game +z.
                if (!(padsToken is JArray padList)) throw new ModJsonException($"{where}: orbit \"pads\" must be a list [ {{ \"position\": [x, y, z] }} ]");
                s.pads = new List<SpacePoints.Point>();
                foreach (var pt in padList)
                {
                    if (!(pt is JObject po) || !(Xyz(po, "position", where) is Vector3 at)) throw new ModJsonException($"{where}: orbit \"pads\": a pad needs \"position\"");
                    var facing = Xyz(po, "facing", where) is Vector3 f && f.sqrMagnitude > 1e-6f ? f.normalized : Vector3.forward;
                    var approach = Xyz(po, "approach", where) ?? at + new Vector3(0f, 2000f, 0f);
                    s.pads.Add(new SpacePoints.Point { type = SpacePoints.Approach, engine = approach, dir = facing });
                    s.pads.Add(new SpacePoints.Point { type = SpacePoints.Dock, engine = at, dir = facing });
                }
                if (s.pads.Count == 0) s.pads = null;
            }
            // Remake (2026-11-03): hazard volumes, EVERSPACE 2's heat volumes and radiation fields (World.HazardZones)
            if (ModJson.Get(o, "hazards") is JToken hz)
            {
                if (!(hz is JArray hzList)) throw new ModJsonException($"{where}: orbit \"hazards\" must be a list [ {{ \"kind\": \"heat\" | \"radiation\" | \"frost\" | \"corrosion\" | \"damage\", \"centre\", \"radius\" }} ]");
                s.hazards = new List<HazardSpec>();
                foreach (var e in hzList)
                {
                    if (!(e is JObject h)) throw new ModJsonException($"{where}: a hazard is {{ \"kind\", \"centre\", \"radius\" }}");
                    foreach (var p in h.Properties())
                        if (p.Name != "kind" && p.Name != "centre" && p.Name != "center" && p.Name != "radius" && p.Name != "dps" && p.Name != "raiderDps") Report(mod, $"{where}: unknown hazard field \"{p.Name}\" (ignored)");
                    var kindName = ModJson.Str(h, "kind") ?? "";
                    if (!Enum.TryParse(kindName, true, out HazardKind kind) || !string.Equals(Enum.GetName(typeof(HazardKind), kind), kindName.Trim(), StringComparison.OrdinalIgnoreCase))
                        throw new ModJsonException($"{where}: a hazard's \"kind\" is \"heat\", \"radiation\", \"frost\", \"corrosion\" or \"damage\"");
                    var centre = Xyz(h, "centre", where) ?? Xyz(h, "center", where);
                    if (!centre.HasValue) throw new ModJsonException($"{where}: a hazard needs \"centre\": [x, y, z]");
                    s.hazards.Add(new HazardSpec
                    {
                        kind = kind, centre = centre.Value,
                        radius = Mathf.Clamp(ModJson.Float(h, "radius", 20000f, StationsFile), 1000f, 400000f),
                        dps = Mathf.Max(0f, ModJson.Float(h, "dps", 10f, StationsFile)),
                        raiderDps = Mathf.Clamp(ModJson.Float(h, "raiderDps", kind == HazardKind.Corrosion ? Flight.RiftRun.CorrosionTickSeconds : 0f, StationsFile), 0f, 50f),
                    });
                }
                if (s.hazards.Count == 0) s.hazards = null;
            }
            // Remake (2026-11-05): who flies here, EVERSPACE 2's location_spawns (TrafficPlan, through Locals / Raiders)
            if (ModJson.Has(o, "locals")) s.locals = ModJson.Strings(o, "locals");
            if (ModJson.Has(o, "raiders")) s.raiders = ModJson.Strings(o, "raiders");
            // Remake (2026-11-05): gas clouds at their places, EVERSPACE 2's plasma fields (World.GasCloudField)
            if (ModJson.Get(o, "gasClouds") is JToken gc)
            {
                if (!(gc is JObject g)) throw new ModJsonException($"{where}: orbit \"gasClouds\" is {{ \"plasma\", \"clouds\": [ [x, y, z], ... ] }}");
                foreach (var p in g.Properties())
                    if (p.Name != "plasma" && p.Name != "clouds") Report(mod, $"{where}: unknown gasClouds field \"{p.Name}\" (ignored)");
                var spec = new GasCloudSpec { plasma = ModJson.Get(g, "plasma") is JToken plasmaRef ? (plasmaRef.Type == JTokenType.Integer ? ((int)plasmaRef).ToString() : (string)plasmaRef) : null, clouds = new List<Vector3>() };
                if (ModJson.Get(g, "clouds") is JArray cl)
                    foreach (var c in cl)
                        if (c is JArray v && v.Count == 3 && v.All(FiniteComponent)) spec.clouds.Add(new Vector3((float)v[0], (float)v[1], (float)v[2]));
                        else Report(mod, $"{where}: a gas cloud is [x, y, z] (left out)");
                if (spec.clouds.Count > 0) s.gasClouds = spec;
            }
            // Remake (2026-11-06): static props, EVERSPACE 2's placed unique asteroids (World.OrbitProps)
            if (ModJson.Get(o, "props") is JToken props)
            {
                if (!(props is JArray propList)) throw new ModJsonException($"{where}: orbit \"props\" is a list [ {{ \"model\", \"at\", \"rotation\", \"size\" }} ]");
                s.props = new List<PropSpec>();
                foreach (var e in propList)
                {
                    if (!(e is JObject po)) throw new ModJsonException($"{where}: a prop is {{ \"model\", \"at\", \"rotation\", \"size\" }}");
                    foreach (var p in po.Properties())
                        if (p.Name != "model" && p.Name != "at" && p.Name != "rotation" && p.Name != "size") Report(mod, $"{where}: unknown prop field \"{p.Name}\" (ignored)");
                    var model = ModJson.Str(po, "model");
                    var at = Xyz(po, "at", where);
                    if (model == null || !at.HasValue) throw new ModJsonException($"{where}: a prop needs \"model\" and \"at\": [x, y, z]");
                    if (!mod.Source.Exists(model)) { Report(mod, $"{where}: prop model \"{model}\" isn't in the mod (left out)"); continue; }
                    if (s.props.Count >= 60) { Report(mod, $"{where}: at most 60 props an orbit (the rest left out)"); break; }
                    s.props.Add(new PropSpec { model = model, at = at.Value, rotation = Xyz(po, "rotation", where) ?? Vector3.zero,
                                               size = Mathf.Clamp(ModJson.Float(po, "size", 2000f, StationsFile), 10f, 400000f) });
                }
                if (s.props.Count == 0) s.props = null;
            }
            if (ModJson.Get(o, "propMaterials") is JArray pmats)
                foreach (var m in pmats) s.propMaterials.Add(JsonUtility.FromJson<CustomShipMaterial>(m.ToString()));
            // Remake (2026-11-06): acid pouch bases, EVERSPACE 2's BP_AcidSack_Base (World.AcidSackBase)
            if (ModJson.Get(o, "acidSacks") is JToken acid)
            {
                if (!(acid is JArray acidList)) throw new ModJsonException($"{where}: orbit \"acidSacks\" is a list of places [ [x, y, z], ... ]");
                s.acidSacks = new List<Vector3>();
                foreach (var e in acidList)
                    if (e is JArray xyz && xyz.Count == 3 && xyz.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float))
                    { if (s.acidSacks.Count < 30) s.acidSacks.Add(new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2])); }
                    else Report(mod, $"{where}: an acid pouch's place is [x, y, z] (left out)");
                if (s.acidSacks.Count == 0) s.acidSacks = null;
            }
            // Remake (2026-11-06): minefields, EVERSPACE 2's BP_Minefield (World.OrbitMinefields)
            if (ModJson.Get(o, "minefields") is JToken mf)
            {
                if (!(mf is JArray mfList)) throw new ModJsonException($"{where}: orbit \"minefields\" must be a list [ {{ \"kind\", \"centre\", \"radius\", \"count\" }} ]");
                s.minefields = new List<MinefieldSpec>();
                foreach (var e in mfList)
                {
                    if (!(e is JObject m)) throw new ModJsonException($"{where}: a minefield is {{ \"kind\", \"centre\", \"radius\", \"count\" }}");
                    foreach (var p in m.Properties())
                        if (!MinefieldFields.Contains(p.Name)) Report(mod, $"{where}: unknown minefield field \"{p.Name}\" (ignored)");
                    var kindName = ModJson.Str(m, "kind") ?? "kinetic";
                    if (!Enum.TryParse(kindName, true, out MinefieldSpec.Kind kind) || !string.Equals(Enum.GetName(typeof(MinefieldSpec.Kind), kind), kindName.Trim(), StringComparison.OrdinalIgnoreCase))
                        throw new ModJsonException($"{where}: a minefield's \"kind\" is \"kinetic\", \"web\", \"cryo\", \"thermal\" or \"corrosion\"");
                    var centre = Xyz(m, "centre", where) ?? Xyz(m, "center", where);
                    if (!centre.HasValue) throw new ModJsonException($"{where}: a minefield needs \"centre\": [x, y, z]");
                    s.minefields.Add(new MinefieldSpec
                    {
                        kind = kind, centre = centre.Value,
                        radius = Mathf.Clamp(ModJson.Float(m, "radius", 18000f, StationsFile), 500f, 100000f),
                        count = Mathf.Clamp(ModJson.Int(m, "count", 20, StationsFile), 1, 40),
                        raiderSeconds = ModJson.Float(m, "raiderSeconds", -1f, StationsFile) is float rs && rs >= 0f ? Mathf.Min(rs, 20f) : -1f,
                        minRank = Mathf.Clamp(ModJson.Int(m, "minRank", 4, StationsFile), 0, 20),
                        share = Mathf.Clamp01(ModJson.Float(m, "share", 0.5f, StationsFile)),
                        maxSecurity = Mathf.Clamp(ModJson.Int(m, "maxSecurity", 1, StationsFile), 0, 3),
                    });
                }
                if (s.minefields.Count == 0) s.minefields = null;
            }
            // Remake (2026-11-06): a lightning storm, EVERSPACE 2's BP_LightningField (World.OrbitStorm)
            if (ModJson.Get(o, "storm") is JToken stm)
            {
                if (stm.Type == JTokenType.Boolean) s.storm = (bool)stm ? new StormSpec() : null;
                else if (stm is JObject so)
                {
                    foreach (var p in so.Properties())
                        if (!StormFields.Contains(p.Name)) Report(mod, $"{where}: unknown storm field \"{p.Name}\" (ignored)");
                    s.storm = new StormSpec
                    {
                        frequency = Mathf.Clamp(ModJson.Float(so, "frequency", 1f, StationsFile), 0.05f, 10f),
                        radius = Mathf.Clamp(ModJson.Float(so, "radius", 80000f, StationsFile), 5000f, 400000f),
                        heightPercent = Mathf.Clamp(ModJson.Float(so, "heightPercent", 1f, StationsFile), 0f, 4f),
                        scale = Mathf.Clamp(ModJson.Float(so, "scale", 1f, StationsFile), 0.1f, 10f),
                        intensity = Mathf.Clamp(ModJson.Float(so, "intensity", 1f, StationsFile), 0f, 10f),
                        thunderChance = Mathf.Clamp01(ModJson.Float(so, "thunderChance", 0.2f, StationsFile)),
                        thunder = ModJson.Has(so, "thunder") ? ModJson.Strings(so, "thunder") : null,
                    };
                }
                else throw new ModJsonException($"{where}: orbit \"storm\" is true, false or {{ \"frequency\", \"radius\", \"scale\", \"intensity\", \"thunder\", \"thunderChance\" }}");
            }
            // Remake (2026-11-05): ambience zones, EVERSPACE 2's (World.OrbitAmbience)
            if (ModJson.Get(o, "ambience") is JToken amb)
            {
                if (!(amb is JArray ambList)) throw new ModJsonException($"{where}: orbit \"ambience\" must be a list [ {{ \"loops\", \"adds\", \"centre\", \"radius\" }} ]");
                s.ambience = new List<AmbienceSpec>();
                foreach (var e in ambList)
                {
                    if (!(e is JObject a)) throw new ModJsonException($"{where}: an ambience zone is {{ \"loops\", \"adds\", ... }}");
                    foreach (var p in a.Properties())
                        if (Array.IndexOf(AmbienceFields, p.Name) < 0) Report(mod, $"{where}: unknown ambience field \"{p.Name}\" (ignored)");
                    var loops = ModJson.Strings(a, "loops");
                    if (loops.Count == 0 && ModJson.Str(a, "loop") is string one) loops.Add(one);
                    if (loops.Count == 0) { Report(mod, $"{where}: an ambience zone without \"loops\" (left out)"); continue; }
                    var z = new AmbienceSpec { loops = loops, adds = ModJson.Strings(a, "adds") };
                    z.volume = Mathf.Clamp(ModJson.Float(a, "volume", 1f, StationsFile), 0f, 2f);
                    z.addVolume = Mathf.Clamp(ModJson.Float(a, "addVolume", 0.3f, StationsFile), 0f, 2f);
                    var every = ModJson.Get(a, "addEveryMs") as JArray;
                    if (every != null && every.Count == 2) { z.addMinMs = Mathf.Max(500f, (float)every[0]); z.addMaxMs = Mathf.Max(z.addMinMs, (float)every[1]); }
                    z.centre = Xyz(a, "centre", where) ?? Xyz(a, "center", where);
                    z.radius = Mathf.Clamp(ModJson.Float(a, "radius", z.radius, StationsFile), 1000f, 400000f);
                    s.ambience.Add(z);
                }
                if (s.ambience.Count == 0) s.ambience = null;
            }
            // Remake (2026-11-03): a wreck field, EVERSPACE 2's (World.WreckField)
            if (ModJson.Get(o, "wrecks") is JToken wr)
            {
                if (wr.Type == JTokenType.Boolean) s.wreckCount = (bool)wr ? 12 : 0;
                else if (wr is JObject w)
                {
                    foreach (var p in w.Properties())
                        if (!WreckFields.Contains(p.Name)) Report(mod, $"{where}: unknown wrecks field \"{p.Name}\" (ignored)");
                    s.wreckCount = Mathf.Clamp(ModJson.Int(w, "count", 12, StationsFile), 0, 60);
                    s.wreckCentre = Xyz(w, "centre", where) ?? Xyz(w, "center", where);
                    if (ModJson.Has(w, "spread")) s.wreckSpread = Mathf.Clamp(ModJson.Float(w, "spread", 60000f, StationsFile), 5000f, 400000f);
                    // Remake (2026-11-05): the field's own wreck hulls (World.WreckField)
                    foreach (var path in ModJson.Strings(w, "models"))
                    {
                        if (!mod.Source.Exists(path)) { Report(mod, $"{where}: wrecks model \"{path}\" isn't in the mod (left out)"); continue; }
                        (s.wreckModels ??= new List<string>()).Add(path);
                    }
                    if (ModJson.Get(w, "materials") is JArray wmats)
                        foreach (var m in wmats) s.wreckMaterials.Add(JsonUtility.FromJson<CustomShipMaterial>(m.ToString()));
                    if (ModJson.Has(w, "hulks")) s.wreckHulks = Mathf.Clamp(ModJson.Int(w, "hulks", 6, StationsFile), 0, 30);
                    if (ModJson.Has(w, "size")) s.wreckSize = Mathf.Clamp(ModJson.Float(w, "size", 8000f, StationsFile), 500f, 60000f);
                }
                else throw new ModJsonException($"{where}: orbit \"wrecks\" is true, false or {{ \"count\", \"centre\", \"spread\", \"models\"... }}");
            }
            if (ModJson.Has(o, "level")) s.level = Mathf.Clamp(ModJson.Int(o, "level", 0, StationsFile), 0, 30);   // remake: ES2's location level
            // Remake (2026-11-03): traffic lanes, EVERSPACE 2's spline traffic (World.TrafficLanes)
            if (ModJson.Get(o, "lanes") is JToken ln)
            {
                if (!(ln is JArray lnList)) throw new ModJsonException($"{where}: orbit \"lanes\" must be a list [ {{ \"points\": [[x, y, z], ...] }} ]");
                s.lanes = new List<LaneSpec>();
                foreach (var e in lnList)
                {
                    if (!(e is JObject l)) throw new ModJsonException($"{where}: a lane is {{ \"points\", \"ships\", \"count\", \"speed\", \"loop\", \"twoLanes\" }}");
                    foreach (var p in l.Properties())
                        if (p.Name != "points" && p.Name != "ships" && p.Name != "count" && p.Name != "speed" && p.Name != "loop" && p.Name != "twoLanes")
                            Report(mod, $"{where}: unknown lane field \"{p.Name}\" (ignored)");
                    if (!(ModJson.Get(l, "points") is JArray pts) || pts.Count < 2)
                        throw new ModJsonException($"{where}: a lane needs \"points\": at least two [x, y, z]");
                    var lane = new LaneSpec { points = new List<Vector3>() };
                    foreach (var pt in pts)
                    {
                        if (!(pt is JArray a) || a.Count != 3 || a.Any(v => v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                            throw new ModJsonException($"{where}: a lane's points are [x, y, z] (game units)");
                        var v3 = new Vector3((float)a[0], (float)a[1], (float)a[2]);
                        if (Mathf.Abs(v3.x) > 1e6f || Mathf.Abs(v3.y) > 1e6f || Mathf.Abs(v3.z) > 1e6f) throw new ModJsonException($"{where}: a lane's point lies too far out (at most 1000000 units)");
                        lane.points.Add(v3);
                    }
                    if (ModJson.Get(l, "ships") is JArray sh)
                    {
                        lane.ships = new List<string>();
                        foreach (var r in sh) if (r.Type == JTokenType.String || r.Type == JTokenType.Integer) lane.ships.Add(r.ToString());
                        if (lane.ships.Count == 0) lane.ships = null;
                    }
                    lane.count = Mathf.Clamp(ModJson.Int(l, "count", Flight.TrafficLane.DefaultCount, StationsFile), 1, 40);
                    lane.speed = Mathf.Clamp(ModJson.Float(l, "speed", Flight.TrafficLane.DefaultSpeedMps, StationsFile), 5f, 1000f);
                    lane.loop = ModJson.Bool(l, "loop", true, StationsFile);
                    lane.twoLanes = ModJson.Bool(l, "twoLanes", true, StationsFile);
                    s.lanes.Add(lane);
                }
                if (s.lanes.Count == 0) s.lanes = null;
                else if (s.lanes.Count > 12) throw new ModJsonException($"{where}: at most 12 lanes an orbit");
            }
            // Remake (2026-11-03): closed containers, EVERSPACE 2's (World.LootContainer)
            if (ModJson.Get(o, "containers") is JToken ct)
            {
                if (ct.Type == JTokenType.Boolean) s.containerCount = (bool)ct ? 6 : 0;
                else if (ct is JObject c)
                {
                    foreach (var p in c.Properties())
                        if (p.Name != "count" && p.Name != "centre" && p.Name != "center" && p.Name != "spread" && p.Name != "bulletproof" && p.Name != "loot"
                            && p.Name != "model" && p.Name != "bulletproofModel" && p.Name != "materials" && p.Name != "cloaked" && p.Name != "secure" && p.Name != "sounds")
                            Report(mod, $"{where}: unknown containers field \"{p.Name}\" (ignored)");
                    s.containerCount = Mathf.Clamp(ModJson.Int(c, "count", 6, StationsFile), 0, 40);
                    s.containerCentre = Xyz(c, "centre", where) ?? Xyz(c, "center", where);
                    if (ModJson.Has(c, "spread")) s.containerSpread = Mathf.Clamp(ModJson.Float(c, "spread", 40000f, StationsFile), 5000f, 400000f);
                    if (ModJson.Has(c, "bulletproof")) s.containerBulletproof = Mathf.Clamp01(ModJson.Float(c, "bulletproof", 0.3f, StationsFile));
                    foreach (var (field, set) in new (string, Action<string>)[] { ("model", v => s.containerModel = v), ("bulletproofModel", v => s.containerProofModel = v) })
                    {
                        if (!(ModJson.Str(c, field) is string path)) continue;
                        if (mod.Source.Exists(path)) set(path);
                        else Report(mod, $"{where}: containers \"{field}\" \"{path}\" isn't in the mod (the race's container)");
                    }
                    if (ModJson.Get(c, "cloaked") is JToken cl)
                    {
                        if (!(cl is JArray clList)) throw new ModJsonException($"{where}: containers \"cloaked\" is a list of places [ [x, y, z], ... ]");
                        s.containerCloaked = new List<Vector3>();
                        foreach (var e in clList)
                        {
                            if (e is JArray xyz && xyz.Count == 3 && xyz.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float))
                            {
                                if (s.containerCloaked.Count < 10) s.containerCloaked.Add(new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2]));
                                else { Report(mod, $"{where}: at most 10 cloaked containers (the rest left out)"); break; }
                            }
                            else Report(mod, $"{where}: a cloaked container's place is [x, y, z] (left out)");
                        }
                        if (s.containerCloaked.Count == 0) s.containerCloaked = null;
                    }
                    if (ModJson.Get(c, "sounds") is JObject snd)
                    {
                        s.containerSounds = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var p in snd.Properties())
                        {
                            if (Array.IndexOf(PuzzleSoundRoles, p.Name) < 0) { Report(mod, $"{where}: unknown containers sound \"{p.Name}\" (ignored; {string.Join(", ", PuzzleSoundRoles)})"); continue; }
                            if (p.Value.Type == JTokenType.String) s.containerSounds[p.Name] = (string)p.Value;
                        }
                        if (s.containerSounds.Count == 0) s.containerSounds = null;
                    }
                    if (ModJson.Get(c, "secure") is JToken sec)
                    {
                        if (!(sec is JArray secList)) throw new ModJsonException($"{where}: containers \"secure\" is a list [ {{ \"at\", \"triggers\" }} ]");
                        s.containerSecure = new List<SecureContainerSpec>();
                        foreach (var e in secList)
                        {
                            if (!(e is JObject so)) throw new ModJsonException($"{where}: a secure container is {{ \"at\": [x, y, z], \"triggers\": [ [x, y, z], ... ] }}");
                            foreach (var p in so.Properties())
                                if (p.Name != "at" && p.Name != "triggers" && p.Name != "ordered" && p.Name != "retrigger" && p.Name != "sockets" && p.Name != "conductors")
                                    Report(mod, $"{where}: unknown secure container field \"{p.Name}\" (ignored)");
                            var at = Xyz(so, "at", where);
                            if (!at.HasValue) throw new ModJsonException($"{where}: a secure container needs \"at\": [x, y, z]");
                            var spec = new SecureContainerSpec { at = at.Value, ordered = ModJson.Bool(so, "ordered", false, StationsFile),
                                retriggerS = Mathf.Clamp(ModJson.Float(so, "retrigger", 0f, StationsFile), 0f, 60f) };
                            if (ModJson.Get(so, "triggers") is JArray tl)
                                foreach (var tp in tl)
                                    if (tp is JArray xyz && xyz.Count == 3 && xyz.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float))
                                    { if (spec.triggers.Count < 8) spec.triggers.Add(new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2])); }
                                    else Report(mod, $"{where}: a shot trigger's place is [x, y, z] (left out)");
                            if (ModJson.Get(so, "sockets") is JArray sl)
                                foreach (var sk in sl)
                                {
                                    var sko = sk as JObject;
                                    var sat = sko != null ? Xyz(sko, "at", where) : null;
                                    var orb = sko != null ? Xyz(sko, "orb", where) : null;
                                    var coil = sko != null ? Xyz(sko, "coil", where) : null;
                                    if (!sat.HasValue || orb.HasValue == coil.HasValue)
                                    { Report(mod, $"{where}: a socket is {{ \"at\": [x, y, z], \"orb\" or \"coil\": [x, y, z] }} (left out)"); continue; }
                                    if (spec.sockets.Count < 4) spec.sockets.Add(new SocketSpec { at = sat.Value, source = (orb ?? coil).Value, coil = coil.HasValue });
                                }
                            if (ModJson.Get(so, "conductors") is JObject co)
                            {
                                var cs = new ConductorSpec();
                                foreach (var p in co.Properties())
                                    if (p.Name != "sources" && p.Name != "statics" && p.Name != "portables" && p.Name != "receivers" && p.Name != "radius" && p.Name != "receiverRadius")
                                        Report(mod, $"{where}: unknown conductors field \"{p.Name}\" (ignored)");
                                foreach (var (field, list) in new[] { ("sources", cs.sources), ("statics", cs.statics), ("portables", cs.portables), ("receivers", cs.receivers) })
                                    if (ModJson.Get(co, field) is JArray arr)
                                        foreach (var ce in arr)
                                            if (ce is JArray xyz && (xyz.Count == 3 || xyz.Count == 4) && xyz.All(v => v.Type == JTokenType.Integer || v.Type == JTokenType.Float))
                                            { if (list.Count < 12) list.Add(new Vector4((float)xyz[0], (float)xyz[1], (float)xyz[2], xyz.Count == 4 && (float)xyz[3] > 0f ? Mathf.Clamp((float)xyz[3], 1f, 40000f) : 0f)); }
                                            else Report(mod, $"{where}: a conductor's place is [x, y, z] or [x, y, z, radius] (left out)");
                                cs.radius = Mathf.Clamp(ModJson.Float(co, "radius", 4000f, StationsFile), 100f, 40000f);
                                cs.receiverRadius = Mathf.Clamp(ModJson.Float(co, "receiverRadius", 40f, StationsFile), 1f, 40000f);
                                if (cs.sources.Count > 0 && cs.receivers.Count > 0) spec.conductors = cs;
                                else Report(mod, $"{where}: conductors need \"sources\" and \"receivers\" (left out)");
                            }
                            if (spec.triggers.Count == 0 && spec.sockets.Count == 0 && spec.conductors == null) { Report(mod, $"{where}: a secure container without shot triggers, sockets or conductors (left out)"); continue; }
                            if (s.containerSecure.Count < 6) s.containerSecure.Add(spec);
                            else { Report(mod, $"{where}: at most 6 secure containers (the rest left out)"); break; }
                        }
                        if (s.containerSecure.Count == 0) s.containerSecure = null;
                    }
                    if (ModJson.Get(c, "materials") is JArray cmats)
                        foreach (var m in cmats) s.containerMaterials.Add(JsonUtility.FromJson<CustomShipMaterial>(m.ToString()));
                    if (ModJson.Get(c, "loot") is JArray fixedLoot)
                    {
                        s.containerLoot = new List<(string, int)>();
                        foreach (var e in fixedLoot)
                        {
                            string item = e is JObject eo ? (ModJson.Get(eo, "item") is JToken it ? (it.Type == JTokenType.Integer ? ((int)it).ToString() : (string)it) : null)
                                        : e.Type == JTokenType.Integer ? ((int)e).ToString() : e.Type == JTokenType.String ? (string)e : null;
                            if (item == null) { Report(mod, $"{where}: a container loot entry is {{ \"item\", \"amount\" }} (left out)"); continue; }
                            s.containerLoot.Add((item, e is JObject ao ? Mathf.Max(1, ModJson.Int(ao, "amount", 1, StationsFile)) : 1));
                        }
                        if (s.containerLoot.Count == 0) s.containerLoot = null;
                    }
                }
                else throw new ModJsonException($"{where}: orbit \"containers\" is true, false or {{ \"count\", \"centre\", \"spread\", \"bulletproof\", \"loot\" }}");
            }
            var ast = ModJson.Get(o, "asteroids");
            if (ast != null && ast.Type == JTokenType.Boolean) s.asteroids = (bool)ast;
            else if (ast is JObject a)
            {
                foreach (var p in a.Properties())
                    if (!AsteroidFields.Contains(p.Name)) Report(mod, $"{where}: unknown asteroids field \"{p.Name}\" (ignored)");
                s.asteroids = true;
                if (ModJson.Has(a, "count")) s.asteroidCount = Mathf.Clamp(ModJson.Int(a, "count", 60, StationsFile), 0, 300);
                s.asteroidCentre = Xyz(a, "centre", where) ?? Xyz(a, "center", where);
                if (ModJson.Has(a, "spread")) s.asteroidSpread = Mathf.Clamp(ModJson.Float(a, "spread", 100000f, StationsFile), 5000f, 500000f);
                foreach (var path in ModJson.Strings(a, "models"))
                {
                    if (!mod.Source.Exists(path)) { Report(mod, $"{where}: asteroids model \"{path}\" isn't in the mod (left out)"); continue; }
                    (s.asteroidModels ??= new List<string>()).Add(path);
                }
                if (ModJson.Get(a, "materials") is JArray amats)
                    foreach (var m in amats) s.asteroidMaterials.Add(JsonUtility.FromJson<CustomShipMaterial>(m.ToString()));
                if (ModJson.Str(a, "type") is string type)
                {
                    s.asteroidType = Array.FindIndex(AsteroidTypes, x => x.Equals(type, StringComparison.OrdinalIgnoreCase));
                    if (s.asteroidType < 0) throw new ModJsonException($"{where}: asteroids \"type\" is rock, void, ice or magma");
                }
                if (ModJson.Get(a, "ores") is JToken ores)
                {
                    if (!(ores is JArray list) || list.Count == 0) throw new ModJsonException($"{where}: asteroids \"ores\" is a list of items (numbers or \"mod_id:id\"), or {{ \"item\", \"chance\" }}");
                    s.ores = new List<(int, int)>();
                    foreach (var e in list)
                    {
                        string item = e is JObject eo ? ModJson.Get(eo, "item")?.ToString() : e.ToString();
                        int chance = e is JObject eo2 ? Mathf.Max(1, ModJson.Int(eo2, "chance", 1, StationsFile)) : 1;
                        if (string.IsNullOrEmpty(item)) throw new ModJsonException($"{where}: an ore without \"item\"");
                        if (resolve == null) continue;
                        int n = resolve(item);
                        if (n < 0) { Report(mod, $"{where}: ore \"{item}\" is no item (left out)"); continue; }
                        s.ores.Add((n, chance));
                    }
                    if (resolve != null && s.ores.Count == 0) s.ores = null;
                }
            }
            else if (ast != null) throw new ModJsonException($"{where}: orbit \"asteroids\" is false or {{ \"count\", \"centre\", \"spread\", \"type\", \"ores\" }}");
            var fog = ModJson.Get(o, "fog");
            if (fog != null && fog.Type == JTokenType.Boolean) s.fog = (bool)fog;
            else if (fog is JObject f)
            {
                s.fog = true;
                if (ModJson.Get(f, "color") is JToken c)
                {
                    if (!(c is JArray ca) || ca.Count != 3 || !ca.All(FiniteComponent)) throw new ModJsonException($"{where}: fog \"color\" must be [r, g, b] (0..1)");
                    s.fogColor = new Color(Mathf.Clamp01((float)ca[0]), Mathf.Clamp01((float)ca[1]), Mathf.Clamp01((float)ca[2]));
                }
                if (ModJson.Has(f, "end")) s.fogEnd = Mathf.Clamp(ModJson.Float(f, "end", 100000f, StationsFile), 5000f, 1000000f);
            }
            else if (fog != null) throw new ModJsonException($"{where}: orbit \"fog\" is false or {{ \"color\": [r, g, b], \"end\": units }}");
            if (ModJson.Get(o, "sun") is JToken sun)
            {
                if (!(sun is JArray sa) || sa.Count != 2 || !sa.All(FiniteComponent)) throw new ModJsonException($"{where}: orbit \"sun\" must be [yaw, pitch] (degrees)");
                s.sun = new Vector2((float)sa[0], Mathf.Clamp((float)sa[1], -89f, 89f));
            }
            if (ModJson.Get(o, "light2") is JToken l2)
            {
                if (l2.Type == JTokenType.Boolean && !(bool)l2) s.light2Color = Color.black;
                else if (l2 is JObject lo)
                {
                    if (ModJson.Get(lo, "color") is JToken lc)
                    {
                        if (!(lc is JArray la) || la.Count != 3 || !la.All(FiniteComponent)) throw new ModJsonException($"{where}: orbit light2 \"color\" must be [r, g, b] (0..2)");
                        s.light2Color = new Color(Mathf.Clamp((float)la[0], 0f, 2f), Mathf.Clamp((float)la[1], 0f, 2f), Mathf.Clamp((float)la[2], 0f, 2f));
                    }
                    if (ModJson.Has(lo, "yaw") || ModJson.Has(lo, "pitch"))
                        s.light2Direction = new Vector2(ModJson.Float(lo, "yaw", 0f, StationsFile), Mathf.Clamp(ModJson.Float(lo, "pitch", 0f, StationsFile), -89f, 89f));
                }
                else throw new ModJsonException($"{where}: orbit \"light2\" is false or {{ \"color\": [r, g, b], \"yaw\", \"pitch\" }}");
            }
            if (ModJson.Get(o, "ambient") is JToken am)
            {
                if (!(am is JArray aa) || aa.Count != 3 || !aa.All(FiniteComponent)) throw new ModJsonException($"{where}: orbit \"ambient\" must be [r, g, b] (0..1)");
                s.ambient = new Color(Mathf.Clamp01((float)aa[0]), Mathf.Clamp01((float)aa[1]), Mathf.Clamp01((float)aa[2]), 1f);
            }
            if (ModJson.Get(o, "skybox") is JToken sb) s.skybox = ParseSkybox(mod, sb, $"{where}: orbit");
            if (ModJson.Has(o, "dockRange"))
            {
                float range = ModJson.Float(o, "dockRange", 0f, where);
                if (range < 500f) throw new ModJsonException($"{where}: orbit \"dockRange\" must be 500 or more (game units, 20 = 1 m)");
                s.dockRange = range;
            }
            if (ModJson.Get(o, "skyRotation") is JToken sr)
            {
                if (!(sr is JArray ra) || ra.Count != 3 || ra.Any(v => v.Type != JTokenType.Integer && v.Type != JTokenType.Float))
                    throw new ModJsonException($"{where}: orbit \"skyRotation\" must be [x, y, z] (degrees)");
                s.skyRotation = new Vector3((float)ra[0], (float)ra[1], (float)ra[2]);
            }
            if (ModJson.Get(o, "planet") is JToken pl)
            {
                if (!(pl is JObject po)) throw new ModJsonException($"{where}: orbit \"planet\" must be {{ \"size\", \"yaw\", \"pitch\" }}");
                if (ModJson.Has(po, "size")) s.planetSize = Mathf.Clamp(ModJson.Float(po, "size", 1f, StationsFile), 0.05f, 5f);
                if (ModJson.Has(po, "yaw")) s.planetYaw = ModJson.Float(po, "yaw", 0f, StationsFile);
                if (ModJson.Has(po, "pitch")) s.planetPitch = Mathf.Clamp(ModJson.Float(po, "pitch", 0f, StationsFile), -89f, 89f);
            }
            return s;
        }
        /// <summary>A system's star map view as a 3D scene (systems.json "mapScene"), null: the game's planets round its sun.</summary>
        public static MapScene MapSceneOf(int system) => mapScenes.TryGetValue(system, out var s) ? s : null;
        /// <summary>The node of its system's map scene a station's ring stands on (stations.json "mapArea"), null: none.</summary>
        public static string MapAreaOf(int station) => mapAreas.TryGetValue(station, out var a) ? a : null;
        /// <summary>Every map scene model, one per mod and file (ModStations loads them).</summary>
        public static List<MapScene> MapSceneModels()
        {
            Database.Load();
            var seen = new HashSet<string>(); var list = new List<MapScene>();
            foreach (var s in mapScenes.Values) if (seen.Add(s.Key)) list.Add(s);
            return list;
        }
        /// <summary>A system's own star map marker images (systems.json "mapMarkers"), null: the game's.</summary>
        public static MapMarkers MapMarkersOf(int system) => mapMarkers.TryGetValue(system, out var m) ? m : null;
        /// <summary>systems.json "mapMarkers": { "ring": "textures/ring.png", "selected": "...", "pulse": "..." }, each optional.</summary>
        static MapMarkers ParseMapMarkers(ModInfo mod, JToken t, string where, bool check)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: \"mapMarkers\" must be {{ \"ring\": \"textures/ring.png\", \"selected\": ..., \"pulse\": ... }}");
            var m = new MapMarkers { mod = mod, ring = ModJson.Str(o, "ring"), selected = ModJson.Str(o, "selected"), pulse = ModJson.Str(o, "pulse") };
            if (check)
                foreach (var f in new[] { m.ring, m.selected, m.pulse })
                    if (f != null && !mod.Source.Exists(f)) throw new ModJsonException($"{where}: the mapMarkers image {f} isn't in the mod");
            return m;
        }
        /// <summary>systems.json "mapScene": { "model": "models/map.glb", "camera": "&lt;name&gt;", "fov": degrees (default 22) }.</summary>
        static MapScene ParseMapScene(ModInfo mod, JToken t, string where, bool check)
        {
            if (!(t is JObject o) || !(ModJson.Str(o, "model") is string model) || !(ModJson.Str(o, "camera") is string camera))
                throw new ModJsonException($"{where}: \"mapScene\" must be {{ \"model\": \"models/map.glb\", \"camera\": \"<name>\", \"fov\": 22 }}");
            if (check && !mod.Source.Exists(model)) throw new ModJsonException($"{where}: the mapScene model {model} isn't in the mod");
            return new MapScene { mod = mod, model = model, camera = camera, fov = Mathf.Clamp(ModJson.Float(o, "fov", 22f, SystemsFile), 5f, 120f) };
        }
        /// <summary>stations.json "mapPlace": { "angle": degrees, "distance": map units }.</summary>
        static MapPlace ParseMapPlace(JToken t, string where)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: \"mapPlace\" must be {{ \"angle\": degrees, \"distance\": map units }}");
            var p = new MapPlace();
            if (ModJson.Has(o, "angle")) p.angle = Mathf.Repeat(ModJson.Float(o, "angle", 0f, StationsFile), 360f);
            if (ModJson.Has(o, "distance")) p.distance = Mathf.Clamp(ModJson.Float(o, "distance", 20000f, StationsFile), 3000f, 120000f);
            return p;
        }
    }
}
