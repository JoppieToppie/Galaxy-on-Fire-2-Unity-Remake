// ModMaterialsEffects.cs
// ModMaterials: effect layers (GoF3 environment, ES2 wear, hit flash, lava, glow wave) and the flame, hologram, glow and shimmer materials (part of the partial ModMaterials; its fields are in ModMaterials.cs).

using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using GoF2Remake.Data;
using UnityEngine;
using UnityEngine.Rendering;

namespace GoF2Remake.Modding
{
    public static partial class ModMaterials
    {
        /// <summary>A GoF3 material's own environment cube (a JSON material's or a glTF material's "extras" "environmentCube"):
        /// a 6:1 strip of its faces (right, left, up, down, front, back, as the mods' skies), GoF3's generic cube as GoF3 has
        /// it, monochrome with four blurs in R G B A (R the sharpest), linear. GoF2/Hull's GoF3ShipShader reflects it, its blur
        /// picked by the gloss, as GoF3's ShipShader does; without one the place's environment stands in. Anything but 6:1 is
        /// left out with a warning.</summary>
        internal static void GoF3Environment(Material m, Texture2D strip)
        {
            if (strip != null && Mathf.Abs(strip.width / (float)Mathf.Max(1, strip.height) - 6f) > 0.05f)
            {
                Debug.LogWarning($"Mods: {strip.name} is {strip.width} x {strip.height}: an environment cube is a 6:1 strip of its faces");
                strip = null;
            }
            if (strip == null) { m.SetVector(GoF3EnvId, Vector4.zero); return; }
            m.SetTexture(GoF3EnvMapId, strip);
            m.SetVector(GoF3EnvId, new Vector4(1f, 1f / strip.height, 0f, 0f));
        }
        /// <summary>A material with an emission map or colour draws it: _EMISSION on its copy, whatever the template holds. The
        /// templates' keyword is lost whenever the Editor re-saves them (a shader reimport did, 2026-11-02: every mod room and
        /// glow went dark, the Manticore's hangar a flat grey with GoF3's baked lighting in its emission); ModAssetsGuard
        /// only restores it before a build. The flag is RealtimeDirectEmission, the templates' own since Unity 7000.0.0a20
        /// (ModAssetsBuilder): URP's Lit check keeps _EMISSION only with it, and with None every mod object but the kit ships
        /// came out without its glow in the 2026.11.20 release (the GoF3 Manticore's hangar flat grey again, the stations,
        /// gates and capital ships without their baked lights, all of which live in the emission).</summary>
        public static void Glowing(Material m)
        {
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = EmissionFlags;
        }

        /// <summary>The emission flag a glowing mod material carries (Glowing): the one URP's Lit check keeps _EMISSION by.</summary>
        public const MaterialGlobalIlluminationFlags EmissionFlags = MaterialGlobalIlluminationFlags.RealtimeDirectEmission;

        /// <summary>EVERSPACE 2's structure layers (CustomShipMaterial "wear" / "grunge", GoF2/Hull's Es2StructureLayers): on
        /// with either map; off (_Es2Wear2.z 0) otherwise, as the templates have it.</summary>
        static void Es2Layers(ModInfo mod, CustomShipMaterial e, Material m)
        {
            if (string.IsNullOrEmpty(e.wear) && string.IsNullOrEmpty(e.grunge)) return;
            var wear = Texture(mod, e.wear, true);
            m.SetTexture("_Es2WearMap", wear != null ? wear : Solid(new Color(0f, 0f, 0f, 0f)));
            m.SetTexture("_Es2WearNormalMap", Texture(mod, e.wearNormal, true, normal: true));
            var noise = Texture(mod, e.wearNoise, true);
            m.SetTexture("_Es2WearNoiseMap", noise != null ? noise : Solid(Color.white));
            var grunge = Texture(mod, e.grunge, true);
            m.SetTexture("_Es2GrungeMap", grunge != null ? grunge : Solid(Color.white));
            // without a wear map nothing wears (a cap of 0: the threshold below every mask)
            m.SetVector(Es2WearId, new Vector4(Mathf.Max(0.01f, e.wearTiling), Mathf.Max(0.01f, e.wearExponent), wear != null ? Mathf.Clamp01(e.wearCap) : 0f, Mathf.Max(0f, e.wearWidth)));
            m.SetVector(Es2Wear2Id, new Vector4(Mathf.Clamp01(e.wearBrightness), Mathf.Max(0f, e.wearMetal), 1f, e.baseRoughness >= 0f ? Mathf.Clamp01(e.baseRoughness) : -1f));
            m.SetVector(Es2GrungeId, new Vector4(grunge != null ? Mathf.Clamp01(e.grungeAmount) : 0f, Mathf.Max(0.01f, e.grungeTiling), Mathf.Max(0f, e.rimBoost), 0f));
        }
        /// <summary>A "wave" block (GlowWaveSpec, GoF2/Hull's GlowWave): its pattern and mask as data; off (_WaveParams.x 0)
        /// without one, as the templates have it.</summary>
        /// <summary>The "hit" block (GoF2/Hull's HitFlash, World.HullHitFlash drives it): _HitFx (y radius in metres, z duration,
        /// w 1 = its pattern in the wave pattern's alpha, 2 = none), _HitColor; x (the flash's age, 0..1) stays 1 (off).</summary>
        static void HitFlash(CustomShipMaterial e, Material m, bool wave)
        {
            var h = e.hit;
            if (h == null || !m.HasProperty("_HitFx")) return;
            m.SetVector("_HitFx", new Vector4(1f, Mathf.Max(0.01f, h.radius * 0.05f), Mathf.Max(0.001f, h.duration), h.pattern && wave ? 1f : 2f));
            m.SetVector("_HitColor", Rgb(h.color, new Color(750f, 0f, 0f)));
        }
        /// <summary>A "lava" block (ChorusLavaSpec, GoF2/Hull's LavaFlow): its three packed maps as data, repeating; off
        /// (_LavaE.w 0) without one.</summary>
        static void LavaFlow(ModInfo mod, CustomShipMaterial e, Material m)
        {
            var l = e.lava;
            if (l == null || !l.On || !m.HasProperty("_LavaE")) return;
            Texture2D Map(string path)
            {
                var t = Texture(mod, path, true);
                if (t != null) t.wrapMode = TextureWrapMode.Repeat;
                return t;
            }
            var emit = Map(l.emit); var flow = Map(l.flow); var masks = Map(l.masks);
            if (emit == null || flow == null || masks == null) return;
            m.SetTexture("_LavaEmit", emit); m.SetTexture("_LavaFlowMaps", flow); m.SetTexture("_LavaMasks", masks);
            Vector4 V(float[] f) => f != null && f.Length >= 4 ? new Vector4(f[0], f[1], f[2], f[3]) : Vector4.zero;
            m.SetVector("_LavaA", V(l.a)); m.SetVector("_LavaB", V(l.b)); m.SetVector("_LavaC", V(l.c)); m.SetVector("_LavaD", V(l.d));
            m.SetVector("_LavaE", new Vector4(l.magma2Exp, l.tempMin, l.tempMax, Mathf.Max(0f, l.glow)));
            m.SetVector("_LavaF", new Vector4(l.mip, l.mip2, 0f, 0f));
            Glowing(m);
        }
        static bool GlowWave(ModInfo mod, CustomShipMaterial e, Material m)
        {
            var w = e.wave;
            if (w == null || !w.On || !m.HasProperty("_WaveParams")) return false;
            var pattern = Texture(mod, w.pattern, true);
            var mask = Texture(mod, w.mask, true);
            if (pattern == null || mask == null) return false;
            pattern.wrapMode = TextureWrapMode.Repeat;
            m.SetTexture("_WavePattern", pattern);
            m.SetTexture("_WaveMask", mask);
            m.SetVector("_WaveParams", new Vector4(Mathf.Max(0f, w.multiplier), Mathf.Max(1e-3f, w.tiling), w.speed, Mathf.Clamp(w.channel, 0, 2)));
            m.SetVector("_WaveMin", Rgb(w.min, Color.black));
            m.SetVector("_WaveMax", Rgb(w.max, Color.white));
            return true;
        }
        /// <summary>A "flame" entry: a copy of GoF2/ModEngineFlame (EngineFlame drives it per ship) in the entry's colour
        /// (emissionColor x emissionIntensity, the kit colour slots' emission target too), boost colour, length and noise.</summary>
        static Material Flame(ModInfo mod, CustomShipMaterial e, string name, ModAssets a)
        {
            if (a.engineFlame == null) { Debug.LogWarning("Mods: no engine flame template (GoF2 > Build > Mod Assets)"); return null; }
            var m = Copy(a.engineFlame, name);
            float k = e.emissionIntensity > 0f ? e.emissionIntensity : 1f;
            var c = Rgb(e.emissionColor, new Color(1f, 0.4f, 0.1f)) * k; c.a = 1f;
            m.SetColor("_EmissionColor", c);
            var b = Rgb(e.boostColor, new Color(0.2f, 0.6f, 1f)) * k; b.a = 1f;
            m.SetColor("_BoostColor", b);
            m.SetFloat("_Length", e.flameLength > 0f ? e.flameLength : 5f);
            m.SetFloat("_IdleLength", Mathf.Clamp01(e.flameIdle));
            // EVERSPACE 2's own exhaust formula (GoF2/ModEngineFlame's _Es2: its M_Vehicle_EngineExhaust, decompiled)
            m.SetFloat("_Es2", 1f);
            m.SetFloat("_Brightness", Es2FlameGain);
            var noise = Texture(mod, e.flameNoise, true);
            if (noise != null) { noise.wrapMode = TextureWrapMode.Repeat; m.SetTexture("_NoiseMap", noise); }
            else m.SetFloat("_NoiseStrength", 0f);
            return m;
        }
        /// <summary>A "hologram" entry: a copy of GoF2/ModHologram in the entry's colour (emissionColor x emissionIntensity, the
        /// kit colour slots' emission target too) with its pattern (emission).</summary>
        static Material Hologram(ModInfo mod, CustomShipMaterial e, string name, ModAssets a)
        {
            if (a.hologram == null) { Debug.LogWarning("Mods: no hologram template (GoF2 > Build > Mod Assets)"); return null; }
            var m = Copy(a.hologram, name);
            float k = e.emissionIntensity > 0f ? e.emissionIntensity : 1f;
            var c = Rgb(e.emissionColor, new Color(0.05f, 0.525f, 1f)) * k; c.a = 1f;
            m.SetColor("_EmissionColor", c);
            var pattern = Texture(mod, e.emission, false);
            if (pattern != null) m.SetTexture("_EmissionMap", pattern);
            return m;
        }
        /// <summary>An "additive" entry: a copy of GoF2/ModGlow, its texture (emission, else diffuse) x emissionColor (else
        /// color, else white) x emissionIntensity x the vertex colours, scrolling by "scroll".</summary>
        static Material Glow(ModInfo mod, CustomShipMaterial e, string name, ModAssets a)
        {
            if (a.glow == null) { Debug.LogWarning("Mods: no glow template (GoF2 > Build > Mod Assets)"); return null; }
            var m = Copy(a.glow, name);
            float k = e.emissionIntensity > 0f ? e.emissionIntensity : 1f;
            var c = Rgb(e.emissionColor, Rgb(e.color, Color.white)) * k; c.a = 1f;
            m.SetColor("_EmissionColor", c);
            var tex = Texture(mod, string.IsNullOrEmpty(e.emission) ? e.diffuse : e.emission, false);
            if (tex != null) { tex.wrapMode = TextureWrapMode.Repeat; m.SetTexture("_EmissionMap", tex); }
            if (e.scroll != null && e.scroll.Length >= 2) m.SetVector("_Scroll", new Vector4(e.scroll[0], e.scroll[1], 0f, 0f));
            m.SetFloat("_UseVertexColor", e.ignoreVertexColors ? 0f : 1f);
            var g = new ModGlbImages.Glow { billboard = e.billboard };
            if (e.angleFade != null && e.angleFade.Length >= 2) g.angleFade = new Vector2(e.angleFade[0], e.angleFade[1]);
            if (e.pulse != null && e.pulse.Length >= 3)
            {
                g.pulseFrequency = e.pulse[0]; g.pulseMin = e.pulse[1]; g.pulseMax = e.pulse[2];
                g.pulseThreshold = e.pulse.Length > 3 ? e.pulse[3] : 0f;
                g.pulseStep = e.pulse.Length > 4 && e.pulse[4] > 0.5f; g.pulseSmooth = e.pulse.Length > 5 && e.pulse[5] > 0.5f;
                g.pulseVertexOffset = e.pulse.Length > 6 && e.pulse[6] > 0.5f;
            }
            GlowTerms(m, g);
            return m;
        }
        /// <summary>A glow layer's GoF3 effect terms on its GoF2/ModGlow material: the angle fade (_FxAngle: on, min, max,
        /// absolute), the pulse (_FxPulse: frequency, threshold, min, max; _FxPulseMode: on, step, smooth, vertex offset) and
        /// the billboard (_Billboard: its sprites face the camera, UV1 their corners' view-space offsets).</summary>
        internal static void GlowTerms(Material m, ModGlbImages.Glow g)
        {
            m.SetVector(FxAngleId, g.angleFade is Vector2 af ? new Vector4(1f, af.x, Mathf.Max(af.y, af.x + 1e-4f), g.angleAbsolute ? 1f : 0f) : Vector4.zero);
            m.SetVector(FxPulseId, new Vector4(g.pulseFrequency, g.pulseThreshold, g.pulseMin, g.pulseMax));
            m.SetVector(FxPulseModeId, new Vector4(g.pulseFrequency != 0f ? 1f : 0f, g.pulseStep ? 1f : 0f, g.pulseSmooth ? 1f : 0f, g.pulseVertexOffset ? 1f : 0f));
            m.SetFloat(BillboardId, g.billboard ? 1f : 0f);
        }
        /// <summary>A glTF material whose "extras" say "additive": true (ModGlbImages.Glow: the GoF3 importer's effect layers,
        /// their colour baked into the texture) as a GoF2/ModGlow copy: its emissive texture (else its base colour texture) x
        /// "intensity", its vertex colours, scroll, angle fade, pulse and billboard (GlowTerms).</summary>
        public static Material GlowFromGltf(GLTFast.Schema.MaterialBase g, GLTFast.IGltfReadable gltf,
            System.Func<int, ModGlbImages.Role, float, float, Texture2D> images, ModGlbImages.Glow glow)
        {
            var a = ModAssets.Get();
            if (a == null || a.glow == null) { Debug.LogWarning("Mods: no glow template (GoF2 > Build > Mod Assets)"); return null; }
            var m = Copy(a.glow, string.IsNullOrEmpty(g.name) ? "glTF glow" : g.name);
            var info = g.EmissiveTexture != null && g.EmissiveTexture.index >= 0 ? g.EmissiveTexture : g.PbrMetallicRoughness?.BaseColorTexture;
            if (info != null && info.index >= 0)
            {
                var t = images?.Invoke(info.index, ModGlbImages.Role.Color, 0f, 1f) ?? gltf.GetTexture(info.index);
                if (t != null)
                {
                    m.SetTexture("_EmissionMap", t);
                    if (gltf.IsTextureYFlipped(info.index)) { m.SetTextureScale("_EmissionMap", new Vector2(1f, -1f)); m.SetTextureOffset("_EmissionMap", new Vector2(0f, 1f)); }
                }
            }
            var c = Color.white * Mathf.Max(0f, glow.intensity); c.a = 1f;
            m.SetColor("_EmissionColor", c);
            m.SetVector("_Scroll", new Vector4(glow.scroll.x, glow.scroll.y, 0f, 0f));
            m.SetFloat("_UseVertexColor", glow.vertexColors ? 1f : 0f);
            GlowTerms(m, glow);
            return m;
        }
        static Shader unlitShader;

        /// <summary>A glTF material with an "unlit" look in its extras (ModGlbImages.Unlit) as a GoF2/ModUnlit material: the
        /// base colour texture, GoF3's colour terms, its blend factors, depth write, cull and draw order (Transparent +
        /// layer for the blended ones, Geometry for an opaque one).</summary>
        public static Material UnlitFromGltf(GLTFast.Schema.MaterialBase g, GLTFast.IGltfReadable gltf,
            System.Func<int, ModGlbImages.Role, float, float, Texture2D> images, ModGlbImages.Unlit u)
        {
            if (unlitShader == null) unlitShader = Resources.Load<Shader>("GoF2Mods/ModUnlit");
            if (unlitShader == null) { Debug.LogWarning("Mods: no GoF2/ModUnlit shader"); return null; }
            var m = new Material(unlitShader) { name = string.IsNullOrEmpty(g.name) ? "glTF unlit" : g.name };
            var info = g.PbrMetallicRoughness?.BaseColorTexture;
            if (info != null && info.index >= 0)
            {
                var t = images?.Invoke(info.index, ModGlbImages.Role.Color, 0f, 1f) ?? gltf.GetTexture(info.index);
                if (t != null)
                {
                    m.SetTexture("_MainTex", t);
                    if (gltf.IsTextureYFlipped(info.index)) { m.SetTextureScale("_MainTex", new Vector2(1f, -1f)); m.SetTextureOffset("_MainTex", new Vector2(0f, 1f)); }
                }
            }
            m.SetColor("_Color", new Color(u.color[0], u.color[1], u.color[2], u.color[3]));
            m.SetFloat("_UseVertexColor", u.vertexColors ? 1f : 0f);
            m.SetFloat("_Colorize", u.colorize ? 1f : 0f);
            m.SetFloat("_ColorizeVertex", u.colorizeVertex ? 1f : 0f);
            m.SetFloat("_ColorizeMode", u.colorizeMultiply ? 1f : 0f);
            m.SetColor("_Color1", new Color(u.color1[0], u.color1[1], u.color1[2], u.color1[3]));
            m.SetColor("_Color2", new Color(u.color2[0], u.color2[1], u.color2[2], u.color2[3]));
            m.SetFloat("_ColorizeMul", u.multiplier);
            m.SetFloat("_Alpha", u.alpha);
            if (u.rimColor != null)
            {
                m.SetColor("_RimColor", new Color(u.rimColor[0], u.rimColor[1], u.rimColor[2], 0f));
                m.SetVector("_Rim", new Vector4(u.rimMin, u.rimMax, 0f, 0f));
            }
            m.SetVector("_Scroll", new Vector4(u.scroll.x, u.scroll.y, 0f, 0f));
            if (u.flowTexture >= 0 && u.flowStrength > 0f)
            {
                var ft = images?.Invoke(u.flowTexture, ModGlbImages.Role.Color, 0f, 1f) ?? gltf.GetTexture(u.flowTexture);
                if (ft != null)
                {
                    ft.wrapMode = TextureWrapMode.Repeat;
                    m.SetTexture("_FlowMap", ft);
                    m.SetVector("_Flow", new Vector4(u.flowTiling, u.flowStrength, 0f, 0f));
                    m.SetVector("_FlowSpeed", new Vector4(u.flowSpeed.x, u.flowSpeed.y, 0f, 0f));
                }
            }
            if (u.angleBlend) m.SetVector("_AngleBlend", new Vector4(1f, u.angleMin, u.angleMax, u.angleAbsolute ? 1f : 0f));
            var (src, dst, op) = UnlitBlend(u.blend);
            m.SetFloat("_SrcBlend", (float)src); m.SetFloat("_DstBlend", (float)dst); m.SetFloat("_BlendOp", (float)op);
            m.SetFloat("_ZWrite", u.depthWrite ? 1f : 0f);
            m.SetFloat("_Cull", (float)(u.cull == "none" ? UnityEngine.Rendering.CullMode.Off : u.cull == "front" ? UnityEngine.Rendering.CullMode.Front : UnityEngine.Rendering.CullMode.Back));
            m.renderQueue = u.blend == "opaque" ? 2000 : 3000 + Mathf.Clamp(u.layer, -200, 200);
            return m;
        }

        /// <summary>A Fork particle emitter's material (ForkParticles, a room's "particles"): GoF2/ModUnlit, its PNG (gamma) x
        /// the particles' vertex colours (the Fork colour keys), added by its alpha (SrcAlpha, One) as GoF3's particles are;
        /// no depth write, both sides. Null without the texture or the shader.</summary>
        public static Material ForkParticles(ModInfo mod, string texture, string label)
        {
            if (unlitShader == null) unlitShader = Resources.Load<Shader>("GoF2Mods/ModUnlit");
            var tex = string.IsNullOrEmpty(texture) ? null : Texture(mod, texture, false, wrap: TextureWrapMode.Clamp);
            if (unlitShader == null || tex == null) return null;
            var m = new Material(unlitShader) { name = label };
            m.SetTexture("_MainTex", tex);
            m.SetFloat("_UseVertexColor", 1f);
            var (src, dst, op) = UnlitBlend("addAlpha");
            m.SetFloat("_SrcBlend", (float)src); m.SetFloat("_DstBlend", (float)dst); m.SetFloat("_BlendOp", (float)op);
            m.SetFloat("_ZWrite", 0f);
            m.SetFloat("_Cull", (float)UnityEngine.Rendering.CullMode.Off);
            m.renderQueue = 3010;
            return m;
        }

        /// <summary>An unlit look's blend (GoF3's BlendStateDescriptor kSolid .. kForkAddAlpha).</summary>
        public static (UnityEngine.Rendering.BlendMode src, UnityEngine.Rendering.BlendMode dst, UnityEngine.Rendering.BlendOp op) UnlitBlend(string blend)
        {
            const UnityEngine.Rendering.BlendOp Add = UnityEngine.Rendering.BlendOp.Add;
            switch (blend)
            {
                case "alpha": return (UnityEngine.Rendering.BlendMode.SrcAlpha, UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha, Add);
                case "addAlpha": return (UnityEngine.Rendering.BlendMode.SrcAlpha, UnityEngine.Rendering.BlendMode.One, Add);
                case "subtract": return (UnityEngine.Rendering.BlendMode.SrcAlpha, UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendOp.ReverseSubtract);
                case "multiply": return (UnityEngine.Rendering.BlendMode.Zero, UnityEngine.Rendering.BlendMode.SrcColor, Add);
                case "multiplyAlpha": return (UnityEngine.Rendering.BlendMode.Zero, UnityEngine.Rendering.BlendMode.SrcAlpha, Add);
                case "add": return (UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendMode.One, Add);
                case "screen": return (UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendMode.OneMinusSrcColor, Add);
                case "premultiplied": return (UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha, Add);
                default: return (UnityEngine.Rendering.BlendMode.One, UnityEngine.Rendering.BlendMode.Zero, Add);
            }
        }

        /// <summary>A "shimmer" entry: a copy of GoF2/ModNozzleShimmer in the entry's colour (emissionColor x emissionIntensity,
        /// the kit colour slots' emission target too), its glow pattern (emission) and noise (flameNoise).</summary>
        static Material Shimmer(ModInfo mod, CustomShipMaterial e, string name, ModAssets a)
        {
            if (a.nozzleShimmer == null) { Debug.LogWarning("Mods: no nozzle shimmer template (GoF2 > Build > Mod Assets)"); return null; }
            var m = Copy(a.nozzleShimmer, name);
            float k = e.emissionIntensity > 0f ? e.emissionIntensity : 1f;
            var c = Rgb(e.emissionColor, new Color(1f, 0.3f, 0.05f)) * k; c.a = 1f;
            m.SetColor("_EmissionColor", c);
            var pattern = Texture(mod, e.emission, false);
            if (pattern != null) m.SetTexture("_EmissionMap", pattern);
            var noise = Texture(mod, e.flameNoise, true);
            if (noise != null) { noise.wrapMode = TextureWrapMode.Repeat; m.SetTexture("_NoiseMap", noise); }
            return m;
        }
    }
}
