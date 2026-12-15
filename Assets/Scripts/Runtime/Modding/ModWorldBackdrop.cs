// ModWorldBackdrop.cs
// ModWorld: suns, skyboxes (the Chorus layered sky) and planet spheres (part of the partial ModWorld; its fields are in ModWorldNumbering.cs).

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
        /// <summary>A system's own sun texture (Backdrop's "mod:" name), null: the game's.</summary>
        public static string SunTexture(int system) => sunTextures.TryGetValue(system, out var t) ? t : null;
        /// <summary>A system's own sun light colour.</summary>
        public static bool SunColor(int system, out Color c) => sunColors.TryGetValue(system, out c);
        /// <summary>Every mod planet / sun / sky texture (ModStations decodes them in the background with the models).</summary>
        public static IEnumerable<string> BackdropTextures()
        {
            Database.Load();
            var sky = skyboxes.Values.Concat(orbits.Values.Select(o => o.skybox).Where(b => b != null))
                .SelectMany(s => new[] { s.nebula, s.stars, s.chorus?.stars }.Concat(s.chorus?.layers.Select(l => l.image) ?? Enumerable.Empty<string>()))
                .Where(n => n != null && !n.StartsWith("gof2:", StringComparison.OrdinalIgnoreCase));   // (the game's own: Resources)
            return planetTextures.Values.Concat(sunTextures.Values).Concat(mapTextures.Values).Concat(sky).Distinct().ToList();
        }
        public static Skybox SkyOf(int system) => skyboxes.TryGetValue(system, out var s) ? s : null;
        /// <summary>"skybox": { "nebula": "sky/x.png", "stars": "sky/s.png" | 0-2 | "none", "nebulaBrightness", "starsBrightness",
        /// "rotation": [x, y, z], "sunAligned": true }.</summary>
        /// <summary>A "skybox" block outside systems.json (a rift look's, ModEncounters): the same fields, its images in 'mod'.</summary>
        public static Skybox ParseSkyboxOf(ModInfo mod, JToken t, string where) => ParseSkybox(mod, t, where);
        static Skybox ParseSkybox(ModInfo mod, JToken t, string where)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: \"skybox\" must be an object {{ \"nebula\": \"sky/....png\", ... }}");
            foreach (var p in o.Properties())
                if (!SkyFields.Contains(p.Name)) Report(mod, $"{where}: unknown skybox field \"{p.Name}\" (ignored)");
            var s = new Skybox
            {
                nebulaBrightness = Mathf.Max(0f, ModJson.Float(o, "nebulaBrightness", 1f, SystemsFile)),
                starsBrightness = Mathf.Max(0f, ModJson.Float(o, "starsBrightness", 1f, SystemsFile)),
                sunAligned = ModJson.Bool(o, "sunAligned", false, SystemsFile),
            };
            string nebula = ModJson.Str(o, "nebula");
            if (nebula != null)
            {
                if (!mod.Source.Exists(nebula)) throw new ModJsonException($"{where}: the skybox image {nebula} isn't in the mod");
                s.nebula = BackdropName(mod, nebula);
            }
            var stars = ModJson.Get(o, "stars");
            if (stars != null)
            {
                if (stars.Type == JTokenType.Integer) s.starsLayer = Mathf.Clamp((int)stars, 0, 2);
                else if (stars.Type == JTokenType.String && ((string)stars).Equals("none", StringComparison.OrdinalIgnoreCase)) s.starsLayer = -2;
                else if (stars.Type == JTokenType.String)
                {
                    if (!mod.Source.Exists((string)stars)) throw new ModJsonException($"{where}: the skybox image {(string)stars} isn't in the mod");
                    s.stars = BackdropName(mod, (string)stars);
                }
                else throw new ModJsonException($"{where}: skybox \"stars\" is an image, a star layer 0-2 or \"none\"");
            }
            if (ModJson.Get(o, "rotation") is JToken r)
            {
                if (!(r is JArray a) || a.Count != 3) throw new ModJsonException($"{where}: skybox \"rotation\" must be [x, y, z] degrees");
                s.rotation = new Vector3(Component(a[0], where), Component(a[1], where), Component(a[2], where));
            }
            if (ModJson.Get(o, "chorus") is JToken c) s.chorus = ParseChorusSky(mod, c, where + " skybox chorus");
            return s;
        }
        /// <summary>skybox "chorus", the layered sky: { "gradient": { "up", "bias", "gamma", "colorA", "colorB", "opacity" }, "stars": {
        /// "image", "tiling": t | [u, v], "offset": [u, v], "brightness", "exponent", "curve": [[time, r, g, b], [time, r, g, b]],
        /// "channels": [r, g, b], "noise": { "scale", "exponent" } }, "layers": [ ... ] (up to 6), "emissive", "base": true }. A
        /// layer: "type": "image" (Chorus's patch: "image", "heading", "elevation", "scale", "rotation", "emissive", "exponent",
        /// "opacity"), "mask" (ES2's tinted mask, placed as a patch: "image" (none: a glow), "channel" 0-3, "color", "intensity",
        /// "exponent", "tiling", "offset", "falloff" (degrees), "sunScatter") or "gradient" (ES2's: "up", "offset", "absolute",
        /// "invert", "min", "max", "bias", "power", "color", "opacity").</summary>
        static ModWorld.ChorusSky ParseChorusSky(ModInfo mod, JToken t, string where)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where} must be an object");
            Unknown(mod, o, ChorusSkyFields, where);
            var c = new ModWorld.ChorusSky
            {
                emissive = Mathf.Max(0f, ModJson.Float(o, "emissive", 1f, SystemsFile)),
                keepBase = ModJson.Bool(o, "base", false, SystemsFile),
            };
            if (ModJson.Get(o, "gradient") is JObject g)
            {
                Unknown(mod, g, ChorusGradientFields, where + " gradient");
                var up = Floats(ModJson.Get(g, "up"), 3, where + " gradient \"up\"") ?? new[] { 0f, 0f, 1f };
                var v = new Vector3(up[0], up[1], up[2]);
                c.gradientUp = v.sqrMagnitude > 1e-12f ? v.normalized : Vector3.forward;
                c.gradientBias = ModJson.Float(g, "bias", 0f, SystemsFile);
                c.gradientGamma = ModJson.Float(g, "gamma", 1f, SystemsFile);
                c.gradientOpacity = Mathf.Max(0f, ModJson.Float(g, "opacity", 1f, SystemsFile));
                c.gradientA = Rgb(Floats(ModJson.Get(g, "colorA"), 3, where + " gradient \"colorA\""));
                c.gradientB = Rgb(Floats(ModJson.Get(g, "colorB"), 3, where + " gradient \"colorB\""));
            }
            if (ModJson.Get(o, "stars") is JObject st)
            {
                Unknown(mod, st, ChorusStarsFields, where + " stars");
                c.stars = Image(mod, ModJson.Str(st, "image"), where + " stars");
                if (ModJson.Get(st, "tiling") is JArray ta)
                {
                    var tv = Floats(ta, 2, where + " stars \"tiling\"");
                    c.starsTiling = tv[0]; c.starsTilingV = tv[1];
                }
                else c.starsTiling = ModJson.Float(st, "tiling", 1f, SystemsFile);
                c.starsBrightness = Mathf.Max(0f, ModJson.Float(st, "brightness", 1f, SystemsFile));
                c.starsExponent = Mathf.Max(0f, ModJson.Float(st, "exponent", 1f, SystemsFile));
                var off = Floats(ModJson.Get(st, "offset"), 2, where + " stars \"offset\"");
                if (off != null) c.starsOffset = new Vector2(off[0], off[1]);
                var ch = Floats(ModJson.Get(st, "channels"), 3, where + " stars \"channels\"");
                if (ch != null) c.starsChannels = new Vector3(ch[0], ch[1], ch[2]);
                if (ModJson.Get(st, "noise") is JObject nz)
                {
                    c.starsNoiseScale = Mathf.Max(0f, ModJson.Float(nz, "scale", 2f, SystemsFile));
                    c.starsNoiseExponent = Mathf.Max(0f, ModJson.Float(nz, "exponent", 2.5f, SystemsFile));
                }
                if (ModJson.Get(st, "curve") is JToken k)
                {
                    if (!(k is JArray keys) || keys.Count != 2) throw new ModJsonException($"{where} stars \"curve\" is two keys [[time, r, g, b], [time, r, g, b]]");
                    var a = Floats(keys[0], 4, where + " stars \"curve\""); var b = Floats(keys[1], 4, where + " stars \"curve\"");
                    c.curve0 = new Vector4(a[1], a[2], a[3], a[0]);
                    c.curve1 = new Vector4(b[1], b[2], b[3], b[0]);
                }
            }
            if (ModJson.Get(o, "layers") is JToken ls)
            {
                if (!(ls is JArray arr)) throw new ModJsonException($"{where} \"layers\" must be a list");
                int max = ModWorld.ChorusSky.MaxLayers;
                if (arr.Count > max) Report(mod, $"{where}: {arr.Count} layers, the first {max} are drawn");
                foreach (var l in arr.Take(max))
                {
                    if (!(l is JObject lo)) throw new ModJsonException($"{where}: a layer must be an object");
                    Unknown(mod, lo, ChorusLayerFields, where + " layer");
                    string type = ModJson.Str(lo, "type") ?? "image";
                    int kind = type.Equals("image", StringComparison.OrdinalIgnoreCase) ? ModWorld.ChorusLayer.Image
                             : type.Equals("mask", StringComparison.OrdinalIgnoreCase) ? ModWorld.ChorusLayer.Mask
                             : type.Equals("gradient", StringComparison.OrdinalIgnoreCase) ? ModWorld.ChorusLayer.Gradient
                             : throw new ModJsonException($"{where}: a layer's \"type\" is \"image\", \"mask\" or \"gradient\", not \"{type}\"");
                    var layer = new ModWorld.ChorusLayer
                    {
                        kind = kind,
                        heading = ModJson.Float(lo, "heading", 0f, SystemsFile),
                        elevation = ModJson.Float(lo, "elevation", 0f, SystemsFile),
                        scale = ModJson.Float(lo, "scale", kind == ModWorld.ChorusLayer.Mask ? 2f : 1f, SystemsFile),
                        rotation = ModJson.Float(lo, "rotation", 0f, SystemsFile),
                        emissive = ModJson.Float(lo, "emissive", 1f, SystemsFile),
                        exponent = ModJson.Float(lo, "exponent", kind == ModWorld.ChorusLayer.Mask ? 1f : 2f, SystemsFile),
                        opacity = ModJson.Float(lo, "opacity", 1f, SystemsFile),
                        intensity = Mathf.Max(0f, ModJson.Float(lo, "intensity", 1f, SystemsFile)),
                        channel = Mathf.Clamp((int)ModJson.Float(lo, "channel", 0f, SystemsFile), 0, 3),
                        falloff = Mathf.Max(0f, ModJson.Float(lo, "falloff", 0f, SystemsFile)),
                        sunScatter = Mathf.Max(0f, ModJson.Float(lo, "sunScatter", 0f, SystemsFile)),
                        gradientOffset = kind == ModWorld.ChorusLayer.Gradient ? ModJson.Float(lo, "offset", 0f, SystemsFile) : 0f,   // (a mask's: [u, v])
                        min = ModJson.Float(lo, "min", 0f, SystemsFile),
                        max = ModJson.Float(lo, "max", 1f, SystemsFile),
                        bias = Mathf.Clamp(ModJson.Float(lo, "bias", 0.5f, SystemsFile), 1e-4f, 1f),
                        power = Mathf.Max(0f, ModJson.Float(lo, "power", 1f, SystemsFile)),
                        absolute = ModJson.Bool(lo, "absolute", false, SystemsFile),
                        invert = ModJson.Bool(lo, "invert", false, SystemsFile),
                        additive = ModJson.Bool(lo, "additive", false, SystemsFile),
                    };
                    if (kind != ModWorld.ChorusLayer.Gradient)
                    {
                        string image = ModJson.Str(lo, "image");
                        if (image != null || kind == ModWorld.ChorusLayer.Image) layer.image = Image(mod, image, where + " layer");
                        var tl = Floats(ModJson.Get(lo, "tiling"), 2, where + " layer \"tiling\"");
                        if (tl != null) layer.tiling = new Vector2(tl[0], tl[1]);
                        if (kind == ModWorld.ChorusLayer.Mask)
                        {
                            var of = Floats(ModJson.Get(lo, "offset"), 2, where + " layer \"offset\"");
                            if (of != null) layer.offset = new Vector2(of[0], of[1]);
                        }
                    }
                    else
                    {
                        var up = Floats(ModJson.Get(lo, "up"), 3, where + " layer \"up\"");
                        if (up != null && new Vector3(up[0], up[1], up[2]).sqrMagnitude > 1e-12f) layer.up = new Vector3(up[0], up[1], up[2]).normalized;
                    }
                    var col = Floats(ModJson.Get(lo, "color"), 3, where + " layer \"color\"");
                    if (col != null) layer.color = new Color(col[0], col[1], col[2], 1f);
                    c.layers.Add(layer);
                }
            }
            return c;

            static Color Rgb(float[] v) => v == null ? Color.black : new Color(v[0], v[1], v[2], 1f);
        }
        /// <summary>stations.json "planetSphere": { "look": "es2Desert", "maps": { role: PNG, ... }, "atmosphere": [r, g, b] }; the
        /// maps must be in the mod ('check').</summary>
        static PlanetSphereSpec ParsePlanetSphere(ModInfo mod, JToken t, string where, bool check)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where}: \"planetSphere\" must be {{ \"look\", \"maps\", \"atmosphere\" }}");
            foreach (var p in o.Properties())
                if (p.Name != "look" && p.Name != "maps" && p.Name != "atmosphere" && p.Name != "colors" && p.Name != "variation" && p.Name != "chorus" && p.Name != "chorusAtmosphere")
                    Report(mod, $"{where}: unknown planetSphere field \"{p.Name}\" (ignored)");
            var spec = new PlanetSphereSpec { mod = mod, look = ModJson.Str(o, "look") };
            if (Array.IndexOf(PlanetSphereLooks, spec.look) < 0)
                throw new ModJsonException($"{where}: planetSphere \"look\" is one of {string.Join(", ", PlanetSphereLooks)}");
            if (ModJson.Get(o, "maps") is JObject maps)
                foreach (var p in maps.Properties())
                {
                    if (p.Value.Type != JTokenType.String) throw new ModJsonException($"{where}: planetSphere map \"{p.Name}\" is a PNG in the mod");
                    string file = (string)p.Value;
                    if (check && !mod.Source.Exists(file)) throw new ModJsonException($"{where}: the planetSphere map {file} isn't in the mod");
                    spec.maps[p.Name] = file;
                }
            if (ModJson.Get(o, "atmosphere") is JArray a && a.Count >= 3) spec.atmosphere = new Color(Component(a[0], where), Component(a[1], where), Component(a[2], where));
            if (ModJson.Get(o, "colors") is JArray cs && cs.Count >= 2 && cs[0] is JArray c1 && c1.Count >= 3 && cs[1] is JArray c2 && c2.Count >= 3)
            {
                spec.color1 = new Vector3(Component(c1[0], where), Component(c1[1], where), Component(c1[2], where));
                spec.color2 = new Vector3(Component(c2[0], where), Component(c2[1], where), Component(c2[2], where));
            }
            if (ModJson.Has(o, "variation")) spec.variation = Mathf.Repeat(ModJson.Float(o, "variation", 0f, StationsFile), 1f);
            if (ModJson.Get(o, "chorus") is JToken c) spec.chorus = ParseChorusPlanet(mod, c, where + " planetSphere chorus");
            else if (spec.look == "chorus") throw new ModJsonException($"{where}: planetSphere \"look\": \"chorus\" needs its \"chorus\" block");
            if (ModJson.Get(o, "chorusAtmosphere") is JToken ca) spec.chorusAtmosphere = ParseChorusPlanet(mod, ca, where + " planetSphere chorusAtmosphere");
            return spec;
        }
        /// <summary>planetSphere "chorus": { "kind": "surface" | "cheap", the switches, "values": { Chorus's parameter: number |
        /// [r, g, b] } }; "chorusAtmosphere" the same with its values only.</summary>
        static ChorusPlanetSpec ParseChorusPlanet(ModInfo mod, JToken t, string where)
        {
            if (!(t is JObject o)) throw new ModJsonException($"{where} must be an object");
            Unknown(mod, o, ChorusPlanetFields, where);
            var c = new ChorusPlanetSpec
            {
                kind = ModJson.Str(o, "kind", "surface"),
                water = ModJson.Bool(o, "water", false, StationsFile),
                clouds = ModJson.Bool(o, "clouds", true, StationsFile),
                macroNormal = ModJson.Bool(o, "macroNormal", false, StationsFile),
                macroThreshold = ModJson.Bool(o, "macroThreshold", false, StationsFile),
                roughnessConstant = ModJson.Bool(o, "roughnessConstant", true, StationsFile),
                shadedSpecular = ModJson.Bool(o, "shadedSpecular", false, StationsFile),
                simple = ModJson.Bool(o, "simple", false, StationsFile),
            };
            if (c.kind != "surface" && c.kind != "cheap") throw new ModJsonException($"{where}: \"kind\" is surface or cheap");
            foreach (var r in ModJson.Strings(o, "srgb") ?? new List<string>()) c.srgb.Add(r);
            if (ModJson.Get(o, "values") is JObject vs)
                foreach (var p in vs.Properties())
                {
                    if (p.Value.Type == JTokenType.Float || p.Value.Type == JTokenType.Integer) c.values[p.Name] = new[] { (float)p.Value };
                    else if (p.Value is JArray a && a.Count >= 3 && a.All(x => x.Type == JTokenType.Float || x.Type == JTokenType.Integer))
                        c.values[p.Name] = a.Select(x => Component(x, where)).ToArray();
                    else Report(mod, $"{where}: value \"{p.Name}\" is a number or [r, g, b] (ignored)");
                }
            return c;
        }
        /// <summary>A mod's PNG as Backdrop's texture name.</summary>
        static string BackdropName(ModInfo mod, string path) => "mod:" + mod.Id + "|" + path;
    }
}
