// ModMaterials.cs
// Materials for mods' ships, always copies of the URP Lit templates in ModAssets:
//   - FromGltf: the glTF model's own PBR materials (base colour, metallic-roughness converted to URP's metallic /
//     smoothness map, normal map, emission, alpha mode), through ModGltfMaterials (glTFast's material generator);
//   - FromSpec: a ships.json "materials" entry (CustomShipMaterial, the PR #34 format): the mod's PNG textures as diffuse,
//     normal, metallic (R) / smoothness (A) mask, emission, detail maps, alpha clip or glass; it replaces the model's
//     material on the renderers / submeshes it names.
// Textures load once per mod and file (Texture), compressed, with mipmaps. ModShips decodes them first in the background
// (PreloadTexture: UnityWebRequestTexture decodes the PNG / JPG off the main thread, ImageImport a TGA / BMP / DDS / .aei
// on a worker thread, ModTextureEncoder compresses it to
// DXT with its mipmaps on a worker thread where the GPU reads DXT; elsewhere Texture2D.Compress, one texture per frame), so
// the builder's Texture calls find them made. The result is kept on disk (ModTextureCache): a later start reads it back on
// a worker thread instead of decoding and compressing again. A GLB's embedded images come the same way (PreloadImage, by
// their content, see ModGltf), their role's conversion done on the CPU before compression. A texture is made once however
// many ask for it at the same time (Once), and at most DecodeSlots are decoded at once (each is uncompressed until then).
// Normal maps (normal = true): Android builds read a normal map's X from its alpha channel and Y from green (Player settings,
// Android normal map encoding "DXT5nm-style": URP's UnpackNormal with UNITY_ASTC_NORMALMAP_ENCODING). The game's normal maps
// are imported as Normal Map textures, which Unity re-encodes that way; a mod's PNG arrives as plain RGB with alpha 1, so on
// Android every normal came out bent sideways (X = 1) and the mods' hulls nearly black. On Android the loader copies X (red)
// into alpha before compressing (NormalsInAlpha); desktop reads either layout (UnpackNormalmapRGorAG) and is left as it was.

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoF2Remake.Modding
{
    [Unity.Scripting.LifecycleManagement.NoAutoStaticsCleanup]
    public static partial class ModMaterials
    {
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
        static readonly Dictionary<(Color32, bool), Texture2D> solids = new Dictionary<(Color32, bool), Texture2D>();
        static readonly List<Object> made = new List<Object>();

        /// <summary>The override tag on a material whose emission map is its "damageEmission" mask (DamageEmbers drives only
        /// those; a material with an emission of its own keeps it, its charring still follows the damage).</summary>
        public const string DamageEmbersTag = "GoF2DamageEmbers";

        static int revision = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() { textures.Clear(); solids.Clear(); made.Clear(); revision = -1; gameHull = null; gameHullLooked = false; }

        /// <summary>The mods changed: what was made for the old ones goes (ships, stations and backdrops share this cache, so it
        /// isn't one loader's to clear).</summary>
        static void Check()
        {
            if (revision == ModManager.Revision) return;
            Release();
            revision = ModManager.Revision;
        }

        /// <summary>Everything made for the mods' ships goes (the mods changed).</summary>
        public static void Release()
        {
            foreach (var o in made) if (o != null) Gone(o);
            made.Clear();
            ModAnimatedTextures.Release();
            textures.Clear();
            solids.Clear();
            pending.Clear();   // what is still loading is dropped when it ends (Store: the revision changed)
        }

        // (edit mode too: the Editor's tests and tools make mod materials, where Destroy isn't allowed)
        static void Gone(Object o) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        /// <summary>The build reads normal maps' X from alpha (Android's normal map encoding, see the header).</summary>
        public static bool NormalsInAlpha =>
#if UNITY_ANDROID
            true;
#else
            false;
#endif

        static string Key(ModInfo mod, string path, bool linear, bool readable, bool normal) =>
            mod.Id + "|" + ModSource.Normalise(path).ToLowerInvariant() + (linear ? "|l" : "") + (readable ? "|r" : "")
            + (normal && NormalsInAlpha ? "|n" : "");

        /// <summary>How a decoded texture is converted before it is compressed.</summary>
        enum Remap { None, NormalToAlpha, MetallicRoughness }

        /// <summary>A normal map in the Android layout: X (red) copied into alpha, the mipmaps made again (RGBA32 if it had no
        /// alpha). Returns the texture to use (a new one when the format changed; the old one is destroyed).</summary>
        static Texture2D NormalToAlpha(Texture2D t) => Convert(t, Remap.NormalToAlpha);

        /// <summary>A decoded (readable) texture converted for its use: NormalToAlpha above, or a glTF metallic-roughness map
        /// (B metallic, G roughness) as URP Lit's metallic / smoothness map (R metallic, A smoothness = 1 - roughness), like
        /// Hidden/GoF2/MetallicRoughnessToGloss but before compression (the shader's render texture stayed uncompressed).
        /// The material's factors are baked in (glTF: metallic = metallicFactor x B, roughness = roughnessFactor x G): URP Lit
        /// has no metallic multiplier for its map, and the GoF3 ships' maps are all metal in B with metallicFactor 0, which
        /// taken as 1 made every hull a mirror, black against space.</summary>
        static Texture2D Convert(Texture2D t, Remap remap, float metal = 1f, float rough = 1f)
        {
            var px = t.GetPixels32();
            if (remap == Remap.NormalToAlpha) for (int i = 0; i < px.Length; i++) px[i].a = px[i].r;
            else
                for (int i = 0; i < px.Length; i++)
                    px[i] = new Color32((byte)(px[i].b * metal + 0.5f), 0, 0, (byte)(255 - (int)(px[i].g * rough + 0.5f)));
            bool mips = t.mipmapCount > 1;
            var o = t;
            if (t.format != TextureFormat.RGBA32 && t.format != TextureFormat.ARGB32)
            {
                o = new Texture2D(t.width, t.height, TextureFormat.RGBA32, mips, true)
                    { name = t.name, wrapMode = t.wrapMode, anisoLevel = t.anisoLevel, filterMode = t.filterMode };
                Object.Destroy(t);
            }
            o.SetPixels32(px);
            o.Apply(mips, false);
            return o;
        }

        static Material normalToAlpha;

        /// <summary>A glTF normal map (glTFast's texture, not readable) in the Android layout, on the GPU.</summary>
        static Texture NormalToAlpha(Texture src, string name)
        {
            if (normalToAlpha == null)
            {
                var shader = Resources.Load<Shader>("GoF2Mods/NormalToAlpha");
                if (shader == null) return src;
                normalToAlpha = new Material(shader);
            }
            var rt = new RenderTexture(src.width, src.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                { name = name + " normal", useMipMap = true, autoGenerateMips = true, wrapMode = src.wrapMode, anisoLevel = 8 };
            Graphics.Blit(src, rt, normalToAlpha);
            made.Add(rt);
            return rt;
        }

        // ---- Texture loading ----

        static int compressFrame = -1;
        static readonly HashSet<string> loggedFormats = new HashSet<string>();
        static readonly Dictionary<string, Task> pending = new Dictionary<string, Task>();
        static SemaphoreSlim decodeSlots;

        static SemaphoreSlim cacheSlots;

        static int uploadFrame = -1;
        static long uploadTicks;
        const double UploadBudgetMs = 4.0;

        // ---- Shared helpers ----
        static void Warn(ModInfo mod, string message)
        {
            if (mod.Warnings.Contains(message)) return;
            mod.Warnings.Add(message);
            Debug.LogWarning($"Mods: {mod.Id}: {message}");
        }

        /// <summary>A 1 x 1 texture of one colour (a metallic / smoothness value without a map).</summary>
        static Texture2D Solid(Color c, bool linear = true)
        {
            Color32 k = c;
            if (solids.TryGetValue((k, linear), out var t) && t != null) return t;
            t = new Texture2D(1, 1, TextureFormat.RGBA32, false, linear) { name = "mod solid " + k };
            t.SetPixel(0, 0, c);
            t.Apply(false, true);
            made.Add(t);
            return solids[(k, linear)] = t;
        }

        /// <summary>A copy of a template material, released with the rest when the mods change (EngineFx's).</summary>
        internal static Material CopyOf(Material template, string name) => template != null ? Copy(template, name) : null;

        static Material Copy(Material template, string name)
        {
            Check();
            var m = new Material(template) { name = name };
            made.Add(m);
            return m;
        }

        static Color Rgb(float[] v, Color fallback) => v != null && v.Length >= 3 ? new Color(v[0], v[1], v[2], 1f) : fallback;

        // ---- Effect layers ----
        /// <summary>A ships.json material entry (CustomShipMaterial, see CustomShipBuilder in PR #34 for the original).</summary>
        static readonly int GoF3ParamsId = Shader.PropertyToID("_GoF3Params");
        static readonly int GoF3EnvId = Shader.PropertyToID("_GoF3Env"), GoF3EnvMapId = Shader.PropertyToID("_GoF3EnvMap");

        static readonly int Es2WearId = Shader.PropertyToID("_Es2Wear"), Es2Wear2Id = Shader.PropertyToID("_Es2Wear2"), Es2GrungeId = Shader.PropertyToID("_Es2Grunge");

        // ---- Chorus layers ----
        static readonly int ChorusParamsId = Shader.PropertyToID("_ChorusParams"), ChorusAccentId = Shader.PropertyToID("_ChorusAccent"),
            ChorusAccent2Id = Shader.PropertyToID("_ChorusAccent2"), ChorusEmitRId = Shader.PropertyToID("_ChorusEmitR"),
            ChorusEmitGId = Shader.PropertyToID("_ChorusEmitG"), ChorusEmitBId = Shader.PropertyToID("_ChorusEmitB"),
            ChorusKickerId = Shader.PropertyToID("_ChorusKicker"), ChorusKicker2Id = Shader.PropertyToID("_ChorusKicker2"),
            ChorusDirtId = Shader.PropertyToID("_ChorusDirt"), ChorusDirt2Id = Shader.PropertyToID("_ChorusDirt2"),
            ChorusDirt3Id = Shader.PropertyToID("_ChorusDirt3");

        // ---- Chorus portal, shield and rift ----
        static Shader portalShader;

        static Shader shieldShader;

        static Shader riftShader;

        // ---- ships.json materials ----

        static Material gameHull;
        static bool gameHullLooked;

        /// <summary>"gameShading": a copy of a game ship's hull material (every one is the same but for its maps: GoF2/Hull with
        /// _NORMALMAP and _METALLICSPECGLOSSMAP, so the variant is in every build) with the entry's maps. Opaque only.
        /// shortcut: null in a build without the originals (no game hull to copy; the PBR look then), a template in ModAssets
        /// would cover it.</summary>
        static Material GameShaded(ModInfo mod, CustomShipMaterial e, string name)
        {
            if (!gameHullLooked)
            {
                gameHullLooked = true;
                var r = Resources.Load<GameObject>("Assembled/main/ships/ship_001_terran")?.GetComponentInChildren<Renderer>(true);
                var hull = r != null ? r.sharedMaterial : null;
                gameHull = hull != null && hull.shader.name == "GoF2/Hull" && !hull.IsKeywordEnabled("_GOF2_PBR") ? hull : null;
            }
            if (gameHull == null) return null;
            var m = Copy(gameHull, name);
            var diffuse = Texture(mod, e.diffuse, false);
            m.SetTexture("_BaseMap", diffuse);
            m.SetTexture("_MainTex", diffuse);
            m.SetColor("_BaseColor", Rgb(e.color, Color.white));
            var nrm = Texture(mod, e.normal, true, normal: true);
            m.SetTexture("_BumpMap", nrm != null ? nrm : Texture2D.normalTexture);
            var ms = Texture(mod, e.metallicSmoothness, true);
            m.SetTexture("_MetallicGlossMap", ms != null ? ms : Solid(new Color(e.metallic >= 0f ? e.metallic : 0f, 0f, 0f, 1f)));
            return m;
        }
        public static Material FromSpec(ModInfo mod, CustomShipMaterial e, string name)
        {
            var a = ModAssets.Get();
            if (a == null) return null;
            if (e.portal != null && e.portal.On) return Portal(mod, e.portal, name);
            if (e.rift != null && e.rift.On) return Rift(mod, e.rift, name);
            if (e.shield != null && e.shield.On) return Shield(mod, e.shield, name);
            if (e.flame) return Flame(mod, e, name, a);
            if (e.hologram) return Hologram(mod, e, name, a);
            if (e.shimmer) return Shimmer(mod, e, name, a);
            if (e.additive) return Glow(mod, e, name, a);
            bool clip = e.alphaClip > 0f, glass = e.opacity > 0f && e.opacity < 1f;
            if (e.gameShading && !clip && !glass && GameShaded(mod, e, name) is Material game) return game;
            var dAlb = Texture(mod, e.detailAlbedo, true);
            var dNrm = Texture(mod, e.detailNormal, true, normal: true);
            // Battle damage charring takes the detail layer when the entry has no detail maps of its own.
            var cAlb = dAlb == null && dNrm == null ? Texture(mod, e.damageDetail, false) : null;
            var cNrm = cAlb != null ? Texture(mod, e.damageNormal, true, normal: true) : null;
            bool specular = !string.IsNullOrEmpty(e.specularGlossiness) || (e.specularColor != null && e.specularColor.Length >= 3);
            var m = Copy(a.Lit(clip && !glass, glass, dAlb != null || dNrm != null || cAlb != null, specular), name);
            m.SetTexture("_DetailAlbedoMap", null);
            m.SetTexture("_DetailNormalMap", null);
            var diffuse = Texture(mod, e.diffuse, false);
            m.SetTexture("_BaseMap", diffuse);
            m.SetTexture("_MainTex", diffuse);
            if (e.tiling > 0f && !Mathf.Approximately(e.tiling, 1f))
            {
                // (URP Lit's base, normal, metallic and emission maps share _BaseMap's scale)
                m.SetTextureScale("_BaseMap", Vector2.one * e.tiling);
                m.SetTextureScale("_MainTex", Vector2.one * e.tiling);
            }
            var baseColor = Rgb(e.color, Color.white);
            if (glass) baseColor.a = e.opacity;
            m.SetColor("_BaseColor", baseColor);
            var nrm = Texture(mod, e.normal, true, normal: true);
            m.SetTexture("_BumpMap", nrm);
            m.SetFloat("_BumpScale", e.normalScale > 0f ? e.normalScale : 1f);
            if (specular)
            {
                // URP's specular setup: the map's RGB the specular colour (sRGB), its A the smoothness (x _Smoothness)
                var sg = Texture(mod, e.specularGlossiness, false);
                m.SetTexture("_SpecGlossMap", sg != null ? sg : Solid(Rgb(e.specularColor, new Color(0.2f, 0.2f, 0.2f)), false));
                m.SetColor("_SpecColor", Color.white);
                m.SetVector(GoF3ParamsId, ModGlbImages.GoF3Params(e.environment, e.rim, e.highlightMultiplier, e.multiplierInMap));
                GoF3Environment(m, Texture(mod, e.environmentCube, true));
            }
            else
            {
                var ms = Texture(mod, e.metallicSmoothness, true);
                m.SetTexture("_MetallicGlossMap", ms != null ? ms : Solid(new Color(e.metallic >= 0f ? e.metallic : 0f, 0f, 0f, 1f)));
            }
            m.SetFloat("_Smoothness", e.smoothness);
            Es2Layers(mod, e, m);
            bool chorusActive = ChorusLayers(mod, e, m);
            HitFlash(e, m, GlowWave(mod, e, m));
            LavaFlow(mod, e, m);
            if (!chorusActive)
            {
                var em = Texture(mod, e.emission, false);
                bool emColor = e.emissionColor != null && e.emissionColor.Length >= 3;
                if (em != null || emColor)
                {
                    m.SetTexture("_EmissionMap", em);
                    var ec = Rgb(e.emissionColor, Color.white) * e.emissionIntensity;
                    ec.a = 1f;
                    m.SetColor("_EmissionColor", ec);
                    Glowing(m);
                }
                else m.SetColor("_EmissionColor", Color.black);
                if (em == null && !emColor && !string.IsNullOrEmpty(e.damageEmission))
                {
                    // Battle damage embers: dark until DamageEmbers lights them with the hull damage.
                    var dmg = Texture(mod, e.damageEmission, false);
                    if (dmg != null) { m.SetTexture("_EmissionMap", dmg); Glowing(m); m.SetOverrideTag(DamageEmbersTag, "1"); }
                }
            }
            if (clip && !glass) m.SetFloat("_Cutoff", e.alphaClip);
            m.SetFloat("_Cull", e.doubleSided ? (float)CullMode.Off : (float)CullMode.Back);
            if (dAlb != null || dNrm != null)
            {
                m.SetTexture("_DetailAlbedoMap", dAlb);
                m.SetTexture("_DetailNormalMap", dNrm);
                m.SetFloat("_DetailAlbedoMapScale", 1f);
                m.SetFloat("_DetailNormalMapScale", e.detailNormalScale > 0f ? e.detailNormalScale : 1f);
                var tiling = Vector2.one * (e.detailTiling > 0f ? e.detailTiling : 1f);
                m.SetTextureScale("_DetailAlbedoMap", tiling);
                m.SetTextureScale("_DetailNormalMap", tiling);
            }
            else if (cAlb != null)
            {
                // Charring: off until DamageEmbers raises the strength with the hull damage.
                m.SetTexture("_DetailAlbedoMap", cAlb);
                m.SetTexture("_DetailMask", cAlb);
                m.SetTexture("_DetailNormalMap", cNrm);
                m.SetFloat("_DetailAlbedoMapScale", 0f);
                m.SetFloat("_DetailNormalMapScale", 0f);
                m.DisableKeyword("_DETAIL_MULX2");
                m.EnableKeyword("_DETAIL_SCALED");   // (MULX2 ignores the scale)
            }
            return m;
        }

        // ---- Special materials ----
        /// <summary>EVERSPACE 2's flame emits 1000 x its colour, alpha-blended by its opacity, which its exposure brings down:
        /// the remake adds colour x opacity x this (matched by eye against EVERSPACE 2 screenshots of the Wraith: a short
        /// white-hot core ringed in orange, a little longer than its nozzle is wide).</summary>
        public static float Es2FlameGain = 300f;

        static readonly int FxAngleId = Shader.PropertyToID("_FxAngle"), FxPulseId = Shader.PropertyToID("_FxPulse"),
            FxPulseModeId = Shader.PropertyToID("_FxPulseMode"), BillboardId = Shader.PropertyToID("_Billboard");

        // ---- glTF materials ----
        /// <summary>A glTF material as a URP Lit copy (ModGltfMaterials). 'images' gives a texture index's texture for a role
        /// when the mods' loader made it (ModGltf: compressed, metallic-roughness and normal maps already converted); else
        /// glTFast's own texture, converted here on the GPU.</summary>
        public static Material FromGltf(GLTFast.Schema.MaterialBase g, GLTFast.IGltfReadable gltf,
            System.Func<int, ModGlbImages.Role, float, float, Texture2D> images = null, Vector4? gof3 = null, Texture2D gof3Env = null)
        {
            var a = ModAssets.Get();
            if (a == null) return null;
            var mode = g.GetAlphaMode();
            bool clip = mode == GLTFast.Schema.MaterialBase.AlphaMode.Mask, glass = mode == GLTFast.Schema.MaterialBase.AlphaMode.Blend;
            var sgx = g.Extensions?.KHR_materials_pbrSpecularGlossiness;
            var m = Copy(a.Lit(clip, glass, false, sgx != null), string.IsNullOrEmpty(g.name) ? "glTF material" : g.name);
            bool ours = false;   // the last Tex came from 'images'
            var pbr = g.PbrMetallicRoughness;
            float metal = pbr != null ? Mathf.Clamp01(pbr.metallicFactor) : 0f, rough = pbr != null ? Mathf.Clamp01(pbr.roughnessFactor) : 1f;
            Texture2D Tex(GLTFast.Schema.TextureInfoBase info, string property, ModGlbImages.Role role = ModGlbImages.Role.Color)
            {
                ours = false;
                if (info == null || info.index < 0) return null;
                var t = images?.Invoke(info.index, role, metal, rough);
                ours = t != null;
                if (t == null) t = gltf.GetTexture(info.index);
                if (t != null && gltf.IsTextureYFlipped(info.index))
                {
                    m.SetTextureScale(property, new Vector2(1f, -1f));
                    m.SetTextureOffset(property, new Vector2(0f, 1f));
                }
                return t;
            }
            var baseColor = pbr != null ? pbr.BaseColor : Color.white;
            m.SetColor("_BaseColor", baseColor);
            var baseMap = pbr != null ? Tex(pbr.BaseColorTexture, "_BaseMap") : null;
            m.SetTexture("_BaseMap", baseMap);
            m.SetTexture("_MainTex", baseMap);
            var mr = pbr != null && sgx == null ? Tex(pbr.MetallicRoughnessTexture, "_MetallicGlossMap", ModGlbImages.Role.MetallicRoughness) : null;
            if (sgx != null)
            {
                // KHR_materials_pbrSpecularGlossiness (Galaxy on Fire 3's hulls): URP's specular setup. Its diffuse
                // is the base colour; the specular-glossiness map (RGB specular, sRGB; A glossiness) goes in as it is,
                // its factors as _SpecColor (x the map) and _Smoothness.
                var diffuse = Tex(sgx.diffuseTexture, "_BaseMap");
                if (diffuse != null) { m.SetTexture("_BaseMap", diffuse); m.SetTexture("_MainTex", diffuse); }
                if (sgx.diffuseFactor != null && sgx.diffuseFactor.Length >= 4)
                    m.SetColor("_BaseColor", new Color(sgx.diffuseFactor[0], sgx.diffuseFactor[1], sgx.diffuseFactor[2], sgx.diffuseFactor[3]));
                var sg = Tex(sgx.specularGlossinessTexture, "_SpecGlossMap");
                var f = sgx.specularFactor != null && sgx.specularFactor.Length >= 3
                    ? new Color(sgx.specularFactor[0], sgx.specularFactor[1], sgx.specularFactor[2], 1f) : Color.white;
                // (glTF's factor is linear; SetColor takes sRGB and linearises it)
                if (sg != null) { m.SetTexture("_SpecGlossMap", sg); m.SetColor("_SpecColor", f.gamma); }
                else { m.SetTexture("_SpecGlossMap", Solid(f.gamma, false)); m.SetColor("_SpecColor", Color.white); }
                m.SetFloat("_Smoothness", sgx.glossinessFactor);
                m.SetVector(GoF3ParamsId, gof3 ?? ModGlbImages.GoF3Params(1f, 1f, 1f, false));   // its "extras" (ModGlbImages)
                GoF3Environment(m, gof3Env);
            }
            else if (mr != null && ours)
            {
                m.SetTexture("_MetallicGlossMap", mr);
                m.SetFloat("_Smoothness", 1f);
            }
            else if (mr != null && a.metallicRoughness != null)
            {
                // B metal, G roughness -> R metal, A smoothness, the glTF factors applied (metallic = factor x B, roughness =
                // factor x G; URP Lit has no metallic multiplier for its map). A copy of the template, so the asset isn't changed.
                var rt = new RenderTexture(mr.width, mr.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear)
                    { name = m.name + " metallic", useMipMap = true, autoGenerateMips = true, wrapMode = mr.wrapMode };
                if (mrBlit == null) mrBlit = new Material(a.metallicRoughness);
                mrBlit.SetFloat("_MetallicFactor", metal);
                mrBlit.SetFloat("_RoughnessFactor", rough);
                Graphics.Blit(mr, rt, mrBlit);
                made.Add(rt);
                m.SetTexture("_MetallicGlossMap", rt);
                m.SetFloat("_Smoothness", 1f);
            }
            else
            {
                m.SetTexture("_MetallicGlossMap", Solid(new Color(metal, 0f, 0f, 1f)));
                m.SetFloat("_Smoothness", 1f - rough);
            }
            Texture nrm = Tex(g.NormalTexture, "_BumpMap", ModGlbImages.Role.Normal);
            if (nrm != null && NormalsInAlpha && !ours) nrm = NormalToAlpha(nrm, m.name);
            m.SetTexture("_BumpMap", nrm);
            if (g.NormalTexture != null) m.SetFloat("_BumpScale", g.NormalTexture.scale);
            var emissive = g.Emissive;
            var emMap = Tex(g.EmissiveTexture, "_EmissionMap");
            if (emissive.maxColorComponent > 0f)
            {
                m.SetTexture("_EmissionMap", emMap);
                m.SetColor("_EmissionColor", emissive);
                Glowing(m);
            }
            else m.SetColor("_EmissionColor", Color.black);
            if (clip) m.SetFloat("_Cutoff", g.alphaCutoff);
            if (g.doubleSided) m.SetFloat("_Cull", (float)CullMode.Off);
            return m;
        }

        // ---- Plain and default ----
        static Material mrBlit;

        /// <summary>The Resources folder of the URP Lit materials that keep the mod rooms' variants in a player build (PlainLit):
        /// each ModLit_ / ModSpec_ template on URP Lit without _GOF2_PBR, its textures and emission flag kept.</summary>
        public const string RoomVariants = "GoF2Mods/RoomVariants";

        /// <summary>A mod's hangar or bar: its materials (copies of the GoF2/Hull templates) back on URP Lit, like the game's
        /// rooms, which don't have the original's hull reflection. The keywords are enabled again on the new shader: a shader
        /// switch keeps only those both declare alike, and URP Lit's _EMISSION was dropped, so every mod room lost its glow.
        /// A player build keeps only the variants some material in it uses, and none of the game's own uses URP Lit with
        /// emission outside a transparent one: Resources/GoF2Mods/RoomVariants (RoomVariants) holds each template as it comes
        /// out of here, so the rooms keep their glow outside the Editor too (the GoF3 Manticore's hangar, its lighting baked
        /// into its emission, was a flat grey in every release until 2026-11-21; the Editor compiles a missing variant on
        /// demand and never showed it).</summary>
        public static void PlainLit(GameObject room)
        {
            var lit = Shader.Find("Universal Render Pipeline/Lit");
            if (lit == null || room == null) return;
            foreach (var r in room.GetComponentsInChildren<Renderer>(true))
                foreach (var m in r.sharedMaterials)
                    if (m != null && m.shader != null && m.shader.name == "GoF2/Hull")
                    {
                        int q = m.renderQueue;
                        var keywords = m.shaderKeywords;
                        m.shader = lit;
                        foreach (var k in keywords) m.EnableKeyword(k);
                        m.renderQueue = q;
                    }
        }

        /// <summary>Material for renderers without one.</summary>
        public static Material Default()
        {
            var a = ModAssets.Get();
            if (a == null) return null;
            var m = Copy(a.litOpaque, "mod default");
            m.SetColor("_EmissionColor", Color.black);
            m.SetTexture("_BumpMap", null);
            m.SetTexture("_MetallicGlossMap", Solid(new Color(0f, 0f, 0f, 0.5f)));
            return m;
        }
    }
}
