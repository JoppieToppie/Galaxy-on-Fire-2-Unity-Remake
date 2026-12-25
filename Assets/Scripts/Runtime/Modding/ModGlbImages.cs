// ModGlbImages.cs
// Takes the embedded PNG / JPG images out of a GLB before glTFast reads it (ModGltf), so the mods' own texture loader
// (ModMaterials.PreloadImage) makes them instead: each different image once per mod (by its content hash), compressed and
// cached on disk. glTFast decodes every image of every model into an uncompressed RGBA32 texture of its own; the GoF3 Ships
// mod's 79 GLBs hold 1452 images (251 different ones, the guns' and the paint variants' shared), which came to over 3 GB
// and ran the phones out of memory (players' reports, 2026-10).
// Each image taken out points at one shared 1 x 1 PNG instead (its bufferView is kept, so every index in the file stays
// as it was), the other bufferViews are packed into a new binary chunk. Which role each image has comes from the
// materials: base colour and emission (sRGB), normal map, metallic-roughness map (with the material's metallic / roughness
// factors, which the conversion bakes in: GoF3's maps are fully metallic in B with metallicFactor 0). GLBs this doesn't handle (several or
// external buffers, meshopt compression, no embedded images) are loaded as they are (null).
// Any thread.

using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GoF2Remake.Modding
{
    public static class ModGlbImages
    {
        /// <summary>What a material uses an image for (flags: one image may have several).</summary>
        [Flags]
        public enum Role { None = 0, Color = 1, Normal = 2, MetallicRoughness = 4 }

        public sealed class Image
        {
            public string hash, ext;
            public byte[] bytes;   // the file's bytes, until the texture is made
            public Role roles;
            /// <summary>The (metallicFactor, roughnessFactor) pairs of the materials using it as a metallic-roughness map.</summary>
            public readonly HashSet<(float metal, float rough)> mrFactors = new HashSet<(float, float)>();
        }

        public sealed class Result
        {
            public readonly List<string> materialKeys = new List<string>();
            /// <summary>The GLB without its images.</summary>
            public byte[] glb;
            /// <summary>glTF texture index -> image index.</summary>
            public readonly Dictionary<int, int> textureImage = new Dictionary<int, int>();
            /// <summary>The images taken out, by image index.</summary>
            public readonly Dictionary<int, Image> images = new Dictionary<int, Image>();
            /// <summary>Remake mods: a material's GoF3 terms from its "extras" ("environment", "rim", "highlightMultiplier",
            /// "multiplierInMap"), by material name, as GoF2/Hull's _GoF3Params (GoF3Params).</summary>
            public readonly Dictionary<string, UnityEngine.Vector4> gof3 = new Dictionary<string, UnityEngine.Vector4>();
            /// <summary>Remake mods: a material's own GoF3 environment cube from its "extras" ("environmentCube": a 6:1 strip in the
            /// mod), by material name (ModMaterials.GoF3Environment).</summary>
            public readonly Dictionary<string, string> gof3Cube = new Dictionary<string, string>();
            /// <summary>Remake mods: a material's glow layer from its "extras" ("additive": true and its terms, Glow), by
            /// material name: drawn by GoF2/ModGlow instead of a lit material (ModMaterials.GlowFromGltf).</summary>
            public readonly Dictionary<string, Glow> glow = new Dictionary<string, Glow>();
            /// <summary>Remake mods: a material's unlit look from its "extras" ("unlit": {...}, Unlit), by material name: drawn
            /// by GoF2/ModUnlit instead of a lit material (ModMaterials.UnlitFromGltf).</summary>
            public readonly Dictionary<string, Unlit> unlit = new Dictionary<string, Unlit>();
        }

        const uint Magic = 0x46546C67, ChunkJson = 0x4E4F534A, ChunkBin = 0x004E4942;

        // A 1 x 1 PNG (opaque white) every image taken out points at.
        static readonly byte[] StandIn = Convert.FromBase64String(
            "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR4nGP4////fwAJ+wP9KobjigAAAABJRU5ErkJggg==");

        /// <summary>The GLB without its embedded images, or null (not a GLB, nothing to take out, or a layout this doesn't
        /// handle: then load it as it is).</summary>
        public static Result Strip(byte[] glb)
        {
            if (glb == null || glb.Length < 28 || BitConverter.ToUInt32(glb, 0) != Magic || BitConverter.ToUInt32(glb, 4) != 2) return null;
            int end = (int)Math.Min(BitConverter.ToUInt32(glb, 8), (uint)glb.Length);
            int pos = 12, jsonStart = -1, jsonLength = 0, binStart = -1, binLength = 0;
            while (pos + 8 <= end)
            {
                int length = (int)BitConverter.ToUInt32(glb, pos);
                uint type = BitConverter.ToUInt32(glb, pos + 4);
                if (length < 0 || pos + 8 + length > end) return null;
                if (type == ChunkJson && jsonStart < 0) { jsonStart = pos + 8; jsonLength = length; }
                else if (type == ChunkBin && binStart < 0) { binStart = pos + 8; binLength = length; }
                pos += 8 + length;
            }
            if (jsonStart < 0) return null;
            var root = JObject.Parse(Encoding.UTF8.GetString(glb, jsonStart, jsonLength));
            var result = new Result { glb = glb };
            if (root["materials"] is JArray source)
            {
                var usedKeys = new HashSet<string>();
                foreach (var m in source)
                {
                    string key = (string)m?["name"] ?? "";
                    while (!usedKeys.Add(key)) key += "#" + result.materialKeys.Count;
                    result.materialKeys.Add(key);
                    if (m?["extras"] is JObject ex
                        && (ex["environment"] != null || ex["rim"] != null || ex["highlightMultiplier"] != null || ex["multiplierInMap"] != null))
                        result.gof3[key] = GoF3Params(Number(ex["environment"], 1f), Number(ex["rim"], 1f),
                            Number(ex["highlightMultiplier"], 1f), ex["multiplierInMap"]?.Type == JTokenType.Boolean && (bool)ex["multiplierInMap"]);
                    if (m?["extras"] is JObject ex2 && ex2["environmentCube"]?.Type == JTokenType.String)
                        result.gof3Cube[key] = (string)ex2["environmentCube"];
                    if (m?["extras"] is JObject ex3 && ex3["additive"]?.Type == JTokenType.Boolean && (bool)ex3["additive"])
                        result.glow[key] = Glow.From(ex3);
                    if (m?["extras"]?["unlit"] is JObject ux)
                        result.unlit[key] = Unlit.From(ux);
                }
            }
            Result Original() => result.gof3.Count + result.gof3Cube.Count + result.glow.Count + result.unlit.Count > 0 ? result : null;
            var images = root["images"] as JArray;
            var views = root["bufferViews"] as JArray;
            var buffers = root["buffers"] as JArray;
            if (binStart < 0 || images == null || images.Count == 0 || views == null || buffers == null || buffers.Count != 1 || buffers[0]["uri"] != null) return Original();
            if (Mentions(root, "meshopt")) return Original();   // its bufferViews point into a buffer of their own

            // The bufferViews anything but an image reads (accessors, Draco...): never taken out.
            var used = new HashSet<int>();
            foreach (var p in root.Properties()) if (p.Name != "images") CollectViews(p.Value, used);

            var strip = new HashSet<int>();
            using (var md5 = MD5.Create())
                for (int i = 0; i < images.Count; i++)
                {
                    if (!(images[i] is JObject img) || img["uri"] != null || !(img["bufferView"] is JValue bv) || bv.Type != JTokenType.Integer) continue;
                    int v = (int)bv;
                    if (v < 0 || v >= views.Count || used.Contains(v) || !(views[v] is JObject view)) continue;
                    if ((int?)view["buffer"] != 0) continue;
                    int off = (int?)view["byteOffset"] ?? 0, len = (int?)view["byteLength"] ?? 0;
                    if (off < 0 || len <= 8 || off + len > binLength) continue;
                    int at = binStart + off;
                    string ext = glb[at] == 0x89 && glb[at + 1] == (byte)'P' && glb[at + 2] == (byte)'N' && glb[at + 3] == (byte)'G' ? "png"
                               : glb[at] == 0xFF && glb[at + 1] == 0xD8 ? "jpg" : null;
                    if (ext == null) continue;   // KTX, WebP...: glTFast's
                    var bytes = new byte[len];
                    Buffer.BlockCopy(glb, at, bytes, 0, len);
                    var h = md5.ComputeHash(bytes);
                    var sb = new StringBuilder(32);
                    foreach (var b in h) sb.Append(b.ToString("x2"));
                    result.images[i] = new Image { hash = sb.ToString(), ext = ext, bytes = bytes };
                    strip.Add(v);
                    img["mimeType"] = "image/png";
                }
            if (result.images.Count == 0) return Original();

            if (root["textures"] is JArray textures)
                for (int t = 0; t < textures.Count; t++)
                    if (textures[t]?["source"] is JValue s && s.Type == JTokenType.Integer) result.textureImage[t] = (int)s;
            if (root["materials"] is JArray materials)
                foreach (var m in materials)
                {
                    var pbr = m?["pbrMetallicRoughness"];
                    Mark(result, pbr?["baseColorTexture"], Role.Color);
                    Mark(result, m?["emissiveTexture"], Role.Color);
                    Mark(result, m?["normalTexture"], Role.Normal);
                    // KHR_materials_pbrSpecularGlossiness: its diffuse and its specular-glossiness map (RGB sRGB, A as it is)
                    // go in as they are, like a base colour (ModMaterials.FromGltf); its material takes no metallic map
                    var sgx = m?["extensions"]?["KHR_materials_pbrSpecularGlossiness"];
                    Mark(result, sgx?["diffuseTexture"], Role.Color);
                    Mark(result, sgx?["specularGlossinessTexture"], Role.Color);
                    var mr = sgx == null ? Mark(result, pbr?["metallicRoughnessTexture"], Role.MetallicRoughness) : null;
                    mr?.mrFactors.Add((Factor(pbr?["metallicFactor"]), Factor(pbr?["roughnessFactor"])));
                    if (m?["extras"]?["unlit"] is JObject ux)
                        Mark(result, ux["flow"]?["texture"], Role.Color);
                }

            // The new binary chunk: every other bufferView packed (16-byte aligned), then the stand-in PNG.
            var bin = new MemoryStream(binLength / 4 + StandIn.Length + 64);
            for (int v = 0; v < views.Count; v++)
            {
                if (strip.Contains(v) || !(views[v] is JObject view) || (int?)view["buffer"] != 0) continue;
                int off = (int?)view["byteOffset"] ?? 0, len = (int?)view["byteLength"] ?? 0;
                if (off < 0 || len < 0 || off + len > binLength) return null;
                Pad(bin, 16, 0);
                view["byteOffset"] = (int)bin.Length;
                bin.Write(glb, binStart + off, len);
            }
            Pad(bin, 16, 0);
            int standIn = (int)bin.Length;
            bin.Write(StandIn, 0, StandIn.Length);
            foreach (int v in strip)
            {
                var view = (JObject)views[v];
                view["byteOffset"] = standIn;
                view["byteLength"] = StandIn.Length;
                view.Remove("byteStride");
            }
            Pad(bin, 4, 0);
            buffers[0]["byteLength"] = (int)bin.Length;

            var json = new MemoryStream();
            var text = Encoding.UTF8.GetBytes(root.ToString(Formatting.None));
            json.Write(text, 0, text.Length);
            Pad(json, 4, 0x20);

            var o = new MemoryStream(28 + (int)json.Length + (int)bin.Length);
            void U32(long x) { var b = BitConverter.GetBytes((uint)x); o.Write(b, 0, 4); }
            U32(Magic); U32(2); U32(12 + 8 + json.Length + 8 + bin.Length);
            U32(json.Length); U32(ChunkJson); json.WriteTo(o);
            U32(bin.Length); U32(ChunkBin); bin.WriteTo(o);
            result.glb = o.ToArray();
            return result;
        }

        static Image Mark(Result r, JToken info, Role role)
        {
            if (info?["index"] is JValue i && i.Type == JTokenType.Integer && r.textureImage.TryGetValue((int)i, out int image)
                && r.images.TryGetValue(image, out var img))
            {
                img.roles |= role;
                return img;
            }
            return null;
        }

        /// <summary>A glow layer's terms (a glTF material's "extras" with "additive": true, or a JSON material's), after Galaxy on
        /// Fire 3's effect shaders (its BlendMode 2 materials; the GoF3 importer bakes their colour into the texture): "intensity"
        /// (x the texture), "vertexColors", "scroll" [u, v] a second, "angleFade" [min, max] (|N.E| faded in between them,
        /// GoF3's AngleBlend; "angleAbsolute": false = N.E as it is), "pulse" {frequency, min, max, threshold, step, smooth,
        /// vertexOffset} (GoF3's Pulsate: |sin((t [+ vertex red]) x frequency)|, [step(threshold)], then smoothstep into min..max
        /// or clamped to them), "billboard": true (each vertex at its sprite's centre, TEXCOORD_1 its corner's offset in view
        /// space x the model's scale: GoF3's sprites).</summary>
        public sealed class Glow
        {
            public float intensity = 1f;
            public bool vertexColors = true, billboard, angleAbsolute = true;
            public UnityEngine.Vector2 scroll;
            public UnityEngine.Vector2? angleFade;
            public float pulseFrequency, pulseMin, pulseMax = 1f, pulseThreshold;
            public bool pulseStep, pulseSmooth, pulseVertexOffset;

            public static Glow From(JObject ex)
            {
                var g = new Glow { intensity = Number(ex["intensity"], 1f), billboard = ex["billboard"]?.Type == JTokenType.Boolean && (bool)ex["billboard"] };
                if (ex["vertexColors"]?.Type == JTokenType.Boolean) g.vertexColors = (bool)ex["vertexColors"];
                if (ex["angleAbsolute"]?.Type == JTokenType.Boolean) g.angleAbsolute = (bool)ex["angleAbsolute"];
                if (ex["scroll"] is JArray sc && sc.Count >= 2) g.scroll = new UnityEngine.Vector2(Number(sc[0], 0f), Number(sc[1], 0f));
                if (ex["angleFade"] is JArray af && af.Count >= 2) g.angleFade = new UnityEngine.Vector2(Number(af[0], 0f), Number(af[1], 1f));
                if (ex["pulse"] is JObject pu)
                {
                    g.pulseFrequency = Number(pu["frequency"], 0f);
                    g.pulseMin = Number(pu["min"], 0f); g.pulseMax = Number(pu["max"], 1f); g.pulseThreshold = Number(pu["threshold"], 0f);
                    g.pulseStep = pu["step"]?.Type == JTokenType.Boolean && (bool)pu["step"];
                    g.pulseSmooth = pu["smooth"]?.Type == JTokenType.Boolean && (bool)pu["smooth"];
                    g.pulseVertexOffset = pu["vertexOffset"]?.Type == JTokenType.Boolean && (bool)pu["vertexOffset"];
                }
                return g;
            }
        }

        /// <summary>An unlit look (a glTF material's "extras": { "unlit": {...} }, GoF2/ModUnlit; remake 2026-11-22, for Galaxy on
        /// Fire 3's map materials): "blend" opaque | alpha | add | addAlpha | screen | premultiplied | multiply |
        /// multiplyAlpha | subtract (GoF3's BlendStateDescriptor table: One Zero, SrcAlpha 1-SrcAlpha, One One, SrcAlpha One,
        /// One 1-SrcColor, One 1-SrcAlpha, Zero SrcColor, Zero SrcAlpha, reverse SrcAlpha One), "color" [r, g, b, a] (gamma,
        /// may pass 1), "vertexColors", "colorize" { "color1" (null: the vertex colours), "color2", "multiplier", "mode": "tint" |
        /// "multiply" }, "alpha",
        /// "rim" { "color", "min", "max" }, "scroll" [u, v] a second, "cull" back | front | none, "depthWrite", "layer" (its
        /// draw order among the blended ones, GoF3's RenderLayer), "flow" { "texture": { "index" }, "tiling", "strength",
        /// "speed" [u, v] } (GoF3's flow map), "angleBlend" { "min", "max", "absolute" }.</summary>
        public sealed class Unlit
        {
            public string blend = "opaque", cull = "back";
            public float[] color = { 1f, 1f, 1f, 1f };
            public bool vertexColors, colorize, colorizeVertex = true, colorizeMultiply, depthWrite = true;
            public float[] color1 = { 1f, 1f, 1f, 1f }, color2 = { 1f, 1f, 1f, 1f };
            public float multiplier = 1f, alpha = 1f;
            public float[] rimColor;
            public float rimMin, rimMax = 1f;
            public UnityEngine.Vector2 scroll;
            public int layer;
            /// <summary>The flow map's glTF texture index (-1: none), its tiling, strength and scroll.</summary>
            public int flowTexture = -1;
            public float flowTiling = 1f, flowStrength;
            public UnityEngine.Vector2 flowSpeed;
            /// <summary>AngleBlend: on, its min / max, |N.E| (absolute) or clamp(-N.E).</summary>
            public bool angleBlend, angleAbsolute = true;
            public float angleMin, angleMax = 1f;

            public static Unlit From(JObject u)
            {
                var r = new Unlit();
                if (u["blend"]?.Type == JTokenType.String) r.blend = (string)u["blend"];
                if (u["cull"]?.Type == JTokenType.String) r.cull = (string)u["cull"];
                r.color = Floats(u["color"], 4, r.color);
                if (u["vertexColors"]?.Type == JTokenType.Boolean) r.vertexColors = (bool)u["vertexColors"];
                if (u["depthWrite"]?.Type == JTokenType.Boolean) r.depthWrite = (bool)u["depthWrite"];
                if (u["colorize"] is JObject c)
                {
                    r.colorize = true;
                    r.colorizeVertex = c["color1"] == null || c["color1"].Type == JTokenType.Null;
                    r.color1 = Floats(c["color1"], 4, r.color1); r.color2 = Floats(c["color2"], 4, r.color2);
                    r.multiplier = Number(c["multiplier"], 1f);
                    r.colorizeMultiply = c["mode"]?.Type == JTokenType.String && (string)c["mode"] == "multiply";
                }
                r.alpha = Number(u["alpha"], 1f);
                if (u["rim"] is JObject rim) { r.rimColor = Floats(rim["color"], 3, new[] { 0f, 0f, 0f }); r.rimMin = Number(rim["min"], 0f); r.rimMax = Number(rim["max"], 1f); }
                if (u["scroll"] is JArray sc && sc.Count >= 2) r.scroll = new UnityEngine.Vector2(Number(sc[0], 0f), Number(sc[1], 0f));
                if (u["layer"] != null && (u["layer"].Type == JTokenType.Integer || u["layer"].Type == JTokenType.Float)) r.layer = (int)(float)u["layer"];
                if (u["flow"] is JObject fl)
                {
                    if (fl["texture"]?["index"] is JToken fi && fi.Type == JTokenType.Integer) r.flowTexture = (int)fi;
                    r.flowTiling = Number(fl["tiling"], 1f); r.flowStrength = Number(fl["strength"], 0f);
                    if (fl["speed"] is JArray fs && fs.Count >= 2) r.flowSpeed = new UnityEngine.Vector2(Number(fs[0], 0f), Number(fs[1], 0f));
                }
                if (u["angleBlend"] is JObject ab)
                {
                    r.angleBlend = true;
                    r.angleMin = Number(ab["min"], 0f); r.angleMax = Number(ab["max"], 1f);
                    if (ab["absolute"]?.Type == JTokenType.Boolean) r.angleAbsolute = (bool)ab["absolute"];
                }
                return r;
            }

            static float[] Floats(JToken t, int n, float[] fallback)
            {
                if (!(t is JArray a) || a.Count < Math.Min(n, 3)) return fallback;
                var v = new float[n];
                for (int i = 0; i < n; i++) v[i] = i < a.Count ? Number(a[i], 1f) : 1f;
                return v;
            }
        }

        /// <summary>A glTF metallic / roughness factor: 0..1, default 1.</summary>
        /// <summary>A specular material's GoF3 terms as GoF2/Hull's _GoF3Params (HullForwardPass.hlsl GoF3ShipShader; here, not in
        /// ModMaterials, as Strip runs off the main thread): x how much the surroundings reflect (GoF3's Environment_Amount),
        /// y its rim light, z GoF3's Specular_Multiplier, w 1 when the map already carries that multiplier (then on the whole
        /// specular, as GoF3's ship bodies; else on the highlight).</summary>
        public static UnityEngine.Vector4 GoF3Params(float environment, float rim, float highlightMultiplier, bool multiplierInMap) =>
            new UnityEngine.Vector4(Math.Clamp(environment, 0f, 1f), Math.Clamp(rim, 0f, 1f),
                highlightMultiplier > 0f ? Math.Min(highlightMultiplier, 16f) : 1f, multiplierInMap ? 1f : 0f);

        static float Number(JToken t, float fallback) =>
            t != null && (t.Type == JTokenType.Float || t.Type == JTokenType.Integer) ? (float)t : fallback;

        static float Factor(JToken t) =>
            t is JValue v && (v.Type == JTokenType.Float || v.Type == JTokenType.Integer) ? Math.Max(0f, Math.Min(1f, (float)v)) : 1f;

        static void CollectViews(JToken t, HashSet<int> into)
        {
            if (t is JObject o)
                foreach (var p in o.Properties())
                {
                    if (p.Name == "bufferView" && p.Value is JValue v && v.Type == JTokenType.Integer) into.Add((int)v);
                    else CollectViews(p.Value, into);
                }
            else if (t is JArray a)
                foreach (var e in a) CollectViews(e, into);
        }

        static bool Mentions(JObject root, string text)
        {
            foreach (var key in new[] { "extensionsUsed", "extensionsRequired" })
                if (root[key] is JArray a)
                    foreach (var e in a)
                        if (((string)e)?.IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        static void Pad(MemoryStream s, int to, byte with)
        {
            while (s.Length % to != 0) s.WriteByte(with);
        }
    }
}
