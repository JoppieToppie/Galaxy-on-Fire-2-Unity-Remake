// ModMaterialsChorus.cs
// ModMaterials: Chorus layered hulls (tissue, crystal, shell) and the portal, shield and rift materials (part of the partial ModMaterials; its fields are in ModMaterials.cs).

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
        static Vector4 Rgba(float[] c, float a) => c != null && c.Length >= 3 ? new Vector4(c[0], c[1], c[2], a) : new Vector4(0f, 0f, 0f, a);
        /// <summary>The "tissue" kind (Chorus's M_JTU_Faceless; GoF2/Hull's ChorusTissue): its normal in URP's bump slot, the AO in
        /// the occlusion slot, the thickness in the metallic slot, the outer variation in the detail colour slot, the inner
        /// variation and the ice in the wear slots, the dirt in the palette slot, the breath row in the dirt roughness slot; its
        /// numbers in the _Chorus* vectors, _ChorusParams.x 5.</summary>
        static void ChorusTissue(ModInfo mod, ChorusLayersSpec c, Material m)
        {
            Texture2D Map(string path, Color none)
            {
                var t = Texture(mod, path, true);
                if (t == null) return Solid(none, true);
                t.wrapMode = TextureWrapMode.Repeat;
                return t;
            }
            var black = Solid(Color.black, false);
            m.SetTexture("_BaseMap", black); m.SetTexture("_MainTex", black);
            m.SetColor("_BaseColor", Color.white);
            var nrm = Texture(mod, c.normal, true, normal: true);
            m.SetTexture("_BumpMap", nrm);
            m.EnableKeyword("_NORMALMAP");   // (the tangent frame: the parallax)
            m.SetTexture("_OcclusionMap", Map(c.ao, Color.white));
            m.SetTexture("_MetallicGlossMap", Map(c.thickness, new Color(0.5f, 0f, 0f, 1f)));
            m.SetTexture("_DetailAlbedoMap", Map(c.outerVariation, Color.black));
            m.SetTexture("_Es2WearMap", Map(c.innerVariation, Color.black));
            m.SetTexture("_Es2WearNoiseMap", Map(c.ice, Color.black));
            m.SetTexture("_ChorusPalette", Map(c.dirt, Color.black));
            var breath = Texture(mod, c.breath, true);
            if (breath != null) breath.wrapMode = TextureWrapMode.Clamp;
            m.SetTexture("_ChorusDirtRough", breath != null ? breath : Solid(Color.black, true));
            m.SetTexture("_EmissionMap", null);
            m.SetColor("_EmissionColor", Color.black);   // (the layer makes the emission itself)
            m.SetVector(ChorusParamsId, new Vector4(5f, 1f, 1f, Mathf.Max(0f, c.emissionScale)));
            bool core = c.coreColor != null && c.coreColor.Length >= 3 && c.coreContrast > 0f;
            m.SetVector(ChorusAccentId, core ? Rgba(c.coreColor, c.coreContrast) : Vector4.zero);
            m.SetVector(ChorusEmitRId, Rgba(c.outerGlow ?? new[] { 0.17f, 0f, 0f }, 0f));
            m.SetVector(ChorusEmitGId, Rgba(c.innerGlow ?? new[] { 3f, 0f, 0.08f }, 0f));
            m.SetVector(ChorusEmitBId, new Vector4(Mathf.Max(1e-3f, c.noiseTiling), c.depth, Mathf.Max(0f, c.strength), Mathf.Clamp01(c.roughnessIntensity)));
            m.SetVector(ChorusKickerId, new Vector4(Mathf.Max(0f, c.breathInterval), Mathf.Max(1f, c.pulsePeriod), 0f, 0f));
            m.SetVector(ChorusKicker2Id, new Vector4(0f, 1f, 1f, 0f));
            var so = c.sphereOffset != null && c.sphereOffset.Length >= 3 ? c.sphereOffset : new float[3];
            m.SetVector(ChorusDirtId, core ? new Vector4(so[0], so[1], so[2], Mathf.Max(1e-3f, c.sphereRadius)) : Vector4.zero);
            m.SetVector(ChorusDirt2Id, Vector4.one);
            m.SetVector(ChorusDirt3Id, Vector4.zero);
        }
        /// <summary>The "crystal" kind (Chorus's M_JTU_Blend; GoF2/Hull's ChorusCrystal): its maps in the slots the HLSL reads
        /// them from (A's in URP's base / bump / metallic, B's in the detail and occlusion slots, the masks in the emission and
        /// palette slots, the veins and variation in the wear slots, the breath row in the dirt roughness slot), its numbers in
        /// the _Chorus* vectors, _ChorusParams.x 4.</summary>
        static void ChorusCrystal(ModInfo mod, ChorusLayersSpec c, Material m)
        {
            Texture2D Map(string path, bool linear, Color none, bool normal = false)
            {
                var t = Texture(mod, path, linear, normal: normal);
                if (t == null) return normal ? null : Solid(none, linear);
                t.wrapMode = TextureWrapMode.Repeat;
                return t;
            }
            var a = Map(c.diffuseA, false, Color.grey);
            m.SetTexture("_BaseMap", a); m.SetTexture("_MainTex", a);
            m.SetTextureScale("_BaseMap", Vector2.one); m.SetTextureScale("_MainTex", Vector2.one);
            m.SetColor("_BaseColor", Color.white);
            m.SetTexture("_BumpMap", Map(c.normalA, true, Color.grey, true));
            m.EnableKeyword("_NORMALMAP");   // (the tangent frame the surfaces are mapped along)
            m.SetTexture("_MetallicGlossMap", Map(c.mroA, true, new Color(0f, 0.5f, 1f, 1f)));
            m.SetTexture("_EmissionMap", Map(c.maskA, true, Color.black));
            m.SetColor("_EmissionColor", Color.black);   // (the layer makes the emission itself)
            m.SetTexture("_DetailAlbedoMap", Map(c.diffuseB, false, Color.grey));
            m.SetTexture("_DetailNormalMap", Map(c.normalB, true, Color.grey, true));
            m.SetTexture("_OcclusionMap", Map(c.mroB, true, new Color(0f, 0.5f, 1f, 1f)));
            m.SetTexture("_ChorusPalette", Map(c.maskB, true, Color.black));
            m.SetTexture("_Es2WearMap", Map(c.heightmap, true, Color.grey));
            m.SetTexture("_Es2WearNoiseMap", Map(c.variation, true, Color.grey));
            var breath = Texture(mod, c.breath, true);
            if (breath != null) breath.wrapMode = TextureWrapMode.Clamp;
            m.SetTexture("_ChorusDirtRough", breath != null ? breath : Solid(new Color(1f, 0f, 0f, 1f)));
            m.SetVector(ChorusParamsId, new Vector4(4f, Mathf.Max(1f, c.scaleA), Mathf.Max(1f, c.scaleB), Mathf.Max(0f, c.emissionScale)));
            m.SetVector(ChorusAccentId, Rgba(c.macroColor ?? new[] { 0f, 0f, 0f }, c.macroColor != null ? Mathf.Clamp01(c.macroAmount) : 0f));
            m.SetVector(ChorusAccent2Id, new Vector4(c.macroTiling, Mathf.Clamp01(c.macroRoughness), Mathf.Clamp01(c.macroRoughnessAmount), 0.5f));
            m.SetVector(ChorusEmitRId, Rgba(c.innerGlow ?? new[] { 1f, 0.05f, 0.05f }, Mathf.Max(0f, c.glowA)));
            m.SetVector(ChorusEmitGId, new Vector4(Mathf.Max(0f, c.glowPulseB), Mathf.Max(0f, c.glowB), c.innerRefraction, c.innerHeightRatio));
            m.SetVector(ChorusEmitBId, new Vector4(Mathf.Max(1f, c.innerScale), Mathf.Max(1f, c.noiseScale), Mathf.Max(0f, c.noiseContrast), c.noiseOffset));
            m.SetVector(ChorusKickerId, new Vector4(Mathf.Max(0f, c.breathInterval), Mathf.Max(1f, c.pulsePeriod), c.breathAmount, Mathf.Max(1e-4f, c.transitionSoftness)));
            m.SetVector(ChorusKicker2Id, new Vector4(c.normalIntensityA, c.normalIntensityB, 1f, 0f));
            m.SetVector(ChorusDirtId, new Vector4(c.roughnessBiasA, c.roughnessBiasB, 0f, 0f));
            m.SetVector(ChorusDirt2Id, Vector4.one);
            m.SetVector(ChorusDirt3Id, Vector4.zero);
        }
        /// <summary>Chorus's trim sheets and platings (CustomShipMaterial "chorus", GoF2/Hull's ChorusLayers): its maps in URP's
        /// slots, which the layer reads in their place (_BaseMap the tiling diffuse / plating albedo, _MetallicGlossMap its RMO /
        /// ORM, _DetailNormalMap the tiling normal, _BumpMap the trim normal (the plating's normal), _OcclusionMap Trim AAO,
        /// _EmissionMap Trim Emissive, _DetailAlbedoMap / _DetailMask the dirt and its mask), and the palette and dirt roughness
        /// in their own. The template's keywords stay (no detail or occlusion keyword: Lit doesn't apply them itself). Off
        /// (_ChorusParams.x 0) without a kind or a palette, as the templates have it.</summary>
        static void ChorusLayers(ModInfo mod, CustomShipMaterial e, Material m)
        {
            var c = e.chorus;
            if (c == null || !c.On) return;
            if (c.Shell) { ChorusShell(mod, c, m); return; }
            if (c.Crystal) { ChorusCrystal(mod, c, m); return; }
            if (c.Tissue) { ChorusTissue(mod, c, m); return; }
            var palette = Texture(mod, c.palette, true);
            if (palette == null) return;
            bool plating = c.Plating;
            m.SetTexture("_ChorusPalette", palette);
            var diffuse = Texture(mod, c.tilingDiffuse, false);
            if (diffuse == null) diffuse = Solid(Color.white, false);
            m.SetTexture("_BaseMap", diffuse);
            m.SetTexture("_MainTex", diffuse);
            m.SetTextureScale("_BaseMap", Vector2.one);   // (the layer scales its own UVs)
            m.SetTextureScale("_MainTex", Vector2.one);
            m.SetColor("_BaseColor", Color.white);
            var rmo = Texture(mod, c.tilingRmo, true);
            // without one: mid roughness, no metal, no occlusion (trim RMO: R G B; plating ORM: R G B)
            m.SetTexture("_MetallicGlossMap", rmo != null ? rmo : Solid(plating ? new Color(1f, 0.5f, 0f, 1f) : new Color(0.5f, 0f, 1f, 1f)));
            m.SetTexture(plating ? "_BumpMap" : "_DetailNormalMap", Texture(mod, c.tilingNormal, true, normal: true));
            if (!plating)
            {
                m.SetTexture("_BumpMap", Texture(mod, c.trimNormal, true, normal: true));
                var ao = Texture(mod, c.trimAo, true);
                m.SetTexture("_OcclusionMap", ao != null ? ao : Solid(new Color(0f, 1f, 1f, 1f)));
            }
            var emissive = plating ? null : Texture(mod, c.trimEmissive, false);
            m.SetTexture("_EmissionMap", emissive);
            m.SetColor("_EmissionColor", Color.black);   // (the layer makes the emission itself)
            float kind = plating ? 2f : 1f;
            m.SetVector(ChorusParamsId, new Vector4(kind, Mathf.Max(1e-4f, c.tiling), Mathf.Clamp01(c.aoIntensity), Mathf.Max(0f, c.emissionScale)));
            bool accent = !plating && c.accentColor != null && c.accentColor.Length >= 3;
            m.SetVector(ChorusAccentId, Rgba(c.accentColor, accent ? 1f : 0f));
            m.SetVector(ChorusAccent2Id, new Vector4(c.accentMetal, c.accentRoughness, c.accentNormal, 0f));
            m.SetVector(ChorusEmitRId, Rgba(c.emissiveR, emissive != null ? Mathf.Max(0f, c.emissiveAmount) : 0f));
            m.SetVector(ChorusEmitGId, Rgba(c.emissiveG, c.emissiveUvShift ? 1f : 0f));
            m.SetVector(ChorusEmitBId, Rgba(c.emissiveB, c.distanceBoost));
            m.SetVector(ChorusKickerId, Rgba(c.kickerColor, c.kickerColor != null ? Mathf.Max(0f, c.kickerExp) : 0f));
            m.SetVector(ChorusKicker2Id, new Vector4(c.kickerFadeOffset, Mathf.Max(1e-3f, c.kickerFadeLength), Mathf.Max(0f, c.nearEmission), 0f));
            var dirt = Texture(mod, c.dirt, false);
            m.SetVector(ChorusDirtId, Rgba(c.dirtTint ?? new[] { 1f, 1f, 1f }, dirt != null ? 1f : 0f));
            m.SetVector(ChorusDirt2Id, new Vector4(c.dirtUvScale, c.dirtMaskUvScale, c.dirtAo, c.dirtContrast));
            m.SetVector(ChorusDirt3Id, new Vector4(c.dirtAlpha ? 1f : 0f, c.dirtByAlpha ? 1f : 0f, c.dirtOverEmissive ? 1f : 0f, 0f));
            if (dirt != null)
            {
                m.SetTexture("_DetailAlbedoMap", dirt);
                var mask = Texture(mod, c.dirtMask, true);
                m.SetTexture("_DetailMask", mask != null ? mask : Solid(Color.white));
                var dr = Texture(mod, c.dirtRoughness, true);
                m.SetTexture("_ChorusDirtRough", dr != null ? dr : Solid(new Color(0.5f, 0f, 1f, 1f)));
            }
        }
        /// <summary>Chorus's M_Guilt_Shell (a "chorus" block of kind "shell"; GoF2/Hull's ChorusShell): the mask in _BaseMap
        /// (the shadow pass reads its alpha), the flowing noise in _OcclusionMap, the flow vectors in _DetailNormalMap (read as
        /// plain data), the flow's phase in _DetailMask; its values in _ChorusParams (x 3, y tiling, z randomness, w the
        /// emission's scale), _ChorusAccent (rgb emissiveColor, a emissiveIntensity), _ChorusAccent2 (x emissiveExponent, y
        /// centerRadius, z flowSpeed, w flowStrength), _ChorusEmitR (x armsFade, y coverage, z erode, w masterAlpha),
        /// _ChorusEmitG (x push, y pushNoise, z baseColor, w metallic), _ChorusEmitB (x roughness).</summary>
        static void ChorusShell(ModInfo mod, ChorusLayersSpec c, Material m)
        {
            var mask = Texture(mod, c.mask, true);
            if (mask == null) return;
            m.SetTexture("_BaseMap", mask); m.SetTexture("_MainTex", mask);
            m.SetTextureScale("_BaseMap", Vector2.one); m.SetTextureScale("_MainTex", Vector2.one);
            m.SetColor("_BaseColor", Color.white);
            var noise = Texture(mod, c.noise, true);
            m.SetTexture("_OcclusionMap", noise != null ? noise : Solid(new Color(0.5f, 0.5f, 0.5f, 1f)));
            var flow = Texture(mod, c.flow, true);
            m.SetTexture("_DetailNormalMap", flow != null ? flow : Solid(new Color(0.5f, 0.5f, 1f, 1f)));
            var phase = Texture(mod, c.phase, true);
            m.SetTexture("_DetailMask", phase != null ? phase : Solid(new Color(0.5f, 0.5f, 0.5f, 1f)));
            var glow = Texture(mod, c.glow, true);
            m.SetTexture("_EmissionMap", glow != null ? glow : mask);   // (none: the mask, as before)
            // its normal (the noise's red and green) needs the tangent frame; the alpha test carries the UVs to the shadow and
            // depth passes for its dissolve (a cutoff of 0: URP's own test never clips)
            m.EnableKeyword("_NORMALMAP");
            m.EnableKeyword("_ALPHATEST_ON");
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0f);
            m.SetColor("_EmissionColor", Color.black);
            m.SetVector(ChorusParamsId, new Vector4(3f, Mathf.Max(1e-4f, c.tiling), Mathf.Max(1e-4f, c.randomness), Mathf.Max(0f, c.emissionScale)));
            m.SetVector(ChorusAccentId, Rgba(c.emissiveColor, Mathf.Max(0f, c.emissiveIntensity)));
            m.SetVector(ChorusAccent2Id, new Vector4(c.emissiveExponent, Mathf.Max(1e-4f, c.centerRadius), c.flowSpeed, c.flowStrength));
            m.SetVector(ChorusEmitRId, new Vector4(c.armsFade, c.coverage, Mathf.Max(1e-4f, c.erode), c.masterAlpha));
            m.SetVector(ChorusEmitGId, new Vector4(c.push, c.pushNoise, Mathf.Clamp01(c.baseColor), Mathf.Clamp01(c.metal)));
            m.SetVector(ChorusEmitBId, new Vector4(Mathf.Clamp01(c.roughness), 0f, 0f, 0f));
            m.SetVector(ChorusKickerId, Vector4.zero);
            m.SetVector(ChorusDirtId, Vector4.zero);
        }
        /// <summary>A "portal" block (Chorus's FTL portal, its glow or Guilt's core) on GoF2/ChorusPortal: its maps as data (linear), the curve
        /// row clamped; World.PortalRefraction gives it the scene behind (URP's opaque texture).</summary>
        static Material Portal(ModInfo mod, ChorusPortalSpec p, string name)
        {
            if (portalShader == null) portalShader = Resources.Load<Shader>("GoF2Fx/ChorusPortal");
            if (portalShader == null) return null;
            var m = new Material(portalShader) { name = name };
            void Map(string prop, string path, TextureWrapMode wrap)
            {
                var t = Texture(mod, path, true);
                if (t == null) return;
                t.wrapMode = wrap;
                m.SetTexture(prop, t);
            }
            Map("_Noise", p.noise, TextureWrapMode.Repeat);
            Map("_Height", p.height, TextureWrapMode.Clamp);
            Map("_Curve", p.curve, TextureWrapMode.Clamp);
            Map("_SphereNormal", p.sphereNormal, TextureWrapMode.Clamp);
            Map("_RingNormal", p.ringNormal, TextureWrapMode.Clamp);
            Map("_Gradient", p.gradient, TextureWrapMode.Repeat);
            m.SetFloat("_Kind", p.Core ? 2f : p.Glow ? 1f : 0f);
            m.SetFloat("_SrcBlend", (float)(p.Core ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.One));
            m.SetFloat("_DstBlend", (float)(p.Core ? UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : UnityEngine.Rendering.BlendMode.One));
            m.SetVector("_CoreUV", new Vector4(p.tilingU, p.tilingV, p.speedU, p.panningV));
            m.SetVector("_CoreShape", new Vector4(p.pinch, p.corePower, p.coreMult, p.threadsPower));
            m.SetVector("_CoreAlpha", new Vector4(p.threadsMult, p.masterAlpha, Mathf.Max(0f, p.depthFade) * 0.05f, p.fade));
            m.SetVector("_Polar", new Vector4(p.tilingV, p.panningV, p.structurePower, p.structureMult));
            m.SetVector("_Bump", new Vector4(p.heightRatio, p.fade, p.ior, p.refraction));
            m.SetVector("_Pulse", new Vector4(p.pulseSpeed, p.pulseB, 0f, 0f));
            var c = p.color != null && p.color.Length >= 3 ? p.color : new[] { 1f, 1f, 1f };
            m.SetVector("_GlowColor", new Vector4(c[0], c[1], c[2], p.lerpColor));
            return m;
        }
        /// <summary>A "shield" block (Chorus's M_Shield) on GoF2/ChorusShield: its maps as data (linear), repeating; its lengths
        /// as given (model units), the fades game units to metres.</summary>
        static Material Shield(ModInfo mod, ChorusShieldSpec p, string name)
        {
            if (shieldShader == null) shieldShader = Resources.Load<Shader>("GoF2Fx/ChorusShield");
            if (shieldShader == null) return null;
            var m = new Material(shieldShader) { name = name };
            void Map(string prop, string path)
            {
                var t = Texture(mod, path, true);
                if (t == null) return;
                t.wrapMode = TextureWrapMode.Repeat;
                m.SetTexture(prop, t);
            }
            Map("_Mask", p.mask); Map("_Noise", p.noise);
            Vector4 V(float[] f, Vector4 d) => f == null ? d : new Vector4(f.Length > 0 ? f[0] : d.x, f.Length > 1 ? f[1] : d.y, f.Length > 2 ? f[2] : d.z, f.Length > 3 ? f[3] : d.w);
            const float M = 0.05f;
            m.SetVector("_ShieldPan", V(p.pan, new Vector4(-0.42435f, 0f, 0f, -0.37348f)));
            m.SetVector("_ShieldNoise", new Vector4(p.noiseScale, p.noiseTimeScalar, p.noisePanSpeed, p.timeExponent));
            m.SetVector("_ShieldEdge", new Vector4(p.edgeModulateAmount, p.edgeModulateIntensity, Mathf.Max(1e-5f, p.edgeModulateWidth), p.fresnelExponent));
            m.SetVector("_ShieldMod", new Vector4(p.modulateColorAmount, p.timeModulationAmount, p.opacityNoise, 0f));
            var r = V(p.radius, new Vector4(0f, 4.5f, 0f, 0f));
            m.SetVector("_ShieldRadius", new Vector4(r.x, r.y, p.radiusExponent, p.radiusIntensity));
            m.SetVector("_ShieldRing", V(p.ring, new Vector4(0f, 3.5f, 0.25f, 0f)));
            m.SetVector("_ShieldRing2", new Vector4(p.ringExponent, p.ringIntensity, p.opacityStart, p.opacityEnd));
            var cf = V(p.cameraFade, new Vector4(720f, 288f, 0f, 0f));
            m.SetVector("_ShieldFade", new Vector4(p.opacityFacing, p.opacityBackface, Mathf.Max(0f, cf.x) * M, Mathf.Max(0f, p.exposure)));
            m.SetVector("_ShieldDepth", new Vector4(Mathf.Max(1e-3f, cf.y * M), Mathf.Max(0f, p.depthFade) * M, 0f, 0f));
            return m;
        }
        /// <summary>A "rift" block (Chorus's rift vortex) on GoF2/ChorusRift: its maps as data (linear), repeating.</summary>
        static Material Rift(ModInfo mod, ChorusRiftSpec r, string name)
        {
            if (riftShader == null) riftShader = Resources.Load<Shader>("GoF2Fx/ChorusRift");
            if (riftShader == null) return null;
            var m = new Material(riftShader) { name = name };
            void Map(string prop, string path)
            {
                var t = Texture(mod, path, true);
                if (t == null) return;
                t.wrapMode = TextureWrapMode.Repeat;
                m.SetTexture(prop, t);
            }
            Map("_Tiled", r.tiled); Map("_Strip", r.strip); Map("_Lightning", r.lightning);
            Map("_CloudMask", r.cloudMask); Map("_Cloud", r.cloud); Map("_Rock", r.rock);
            Vector4 V(float[] f, Vector4 d) => f == null ? d : new Vector4(f.Length > 0 ? f[0] : d.x, f.Length > 1 ? f[1] : d.y, f.Length > 2 ? f[2] : d.z, f.Length > 3 ? f[3] : d.w);
            m.SetVector("_MainUV", V(r.mainUV, new Vector4(1.5f, 1f, 0.01f, 0.03f)));
            m.SetVector("_DetailUV", V(r.detailUV, new Vector4(1f, 1.5f, 0f, 0.02f)));
            m.SetVector("_ParUV", V(r.cloudsUV, new Vector4(2f, 1f, 0.018f, 0.02f)));
            m.SetVector("_RockUV", V(r.rockUV, new Vector4(3f, 1f, 0.009f, 0.018f)));
            m.SetVector("_Shape", new Vector4(r.mainPow, r.detailPow, r.detailMul, r.redCenter));
            var off = V(r.detailOffset, new Vector4(0.4f, 0.4f, 0f, 0f));
            m.SetVector("_Detail2", new Vector4(off.x, off.y, r.cloudsPow, r.heightRatio));
            var pan = V(r.heightPan, new Vector4(0.018f, 0.02f, 0f, 0f));
            m.SetVector("_HeightPan", new Vector4(pan.x, pan.y, r.cloudPow, r.cloudMul));
            m.SetVector("_Bolts", new Vector4(r.boltSpeed, r.pulseRate1, r.pulseRate2, r.sequenceTime));
            m.SetVector("_Bolts2", new Vector4(Mathf.Max(1f, r.frames), r.lightningMul, r.lightningCloud, r.gradation));
            m.SetVector("_Blend", new Vector4(r.blendExp, r.blendMult, r.corePow, r.coreTint));
            m.SetVector("_Inner", V(r.inner, new Vector4(0.1f, 0f, 0.003f, 0f)));
            m.SetVector("_Outer", V(r.outer, new Vector4(0.1f, 0f, 0.0333f, 0f)));
            m.SetVector("_Core", V(r.core, Vector4.zero));
            m.SetVector("_Brightness", V(r.brightness, new Vector4(200f, 0.8f, 5f, 0f)));
            m.SetVector("_Background", V(r.background, new Vector4(0.01f, 0.013f, 0.02f, 0f)));
            m.SetVector("_Clouds", V(r.clouds, new Vector4(0.0064f, 0.0061f, 0.02f, 0f)));
            m.SetFloat("_Exposure", Mathf.Max(0f, r.exposure));
            // M_PortalRift_BOTTOM ("bottom"): its colours, alpha-blended, its fades (game units -> metres)
            bool bottom = r.Bottom;
            m.SetFloat("_Mode", bottom ? 1f : 0f);
            m.SetFloat("_SrcBlend", (float)(bottom ? UnityEngine.Rendering.BlendMode.SrcAlpha : UnityEngine.Rendering.BlendMode.One));
            m.SetFloat("_DstBlend", (float)(bottom ? UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha : UnityEngine.Rendering.BlendMode.One));
            m.SetVector("_Emissive", V(r.emissive, new Vector4(0.05f, 0.0075f, 0.0088f, 0f)));
            m.SetVector("_BaseCol", V(r.baseColor, new Vector4(0.05f, 0.0097f, 0.0092f, 0f)));
            m.SetVector("_Fade", new Vector4(Mathf.Max(0f, r.depthFade) * 0.05f, Mathf.Max(0f, r.fadeOffset) * 0.05f, Mathf.Max(0f, r.fadeLength) * 0.05f, 0f));
            // the vertex shader's offset along the normal
            Map("_WpoMap", r.wpoMap);
            var w = V(r.wpo, new Vector4(0f, 1f, 2f, 0f));
            m.SetVector("_Wpo", new Vector4(string.IsNullOrEmpty(r.wpoMap) ? 0f : w.x, 0f, 0f, 0f));
            m.SetVector("_WpoUV", r.wpo != null && r.wpo.Length >= 5 ? new Vector4(r.wpo[1], r.wpo[2], r.wpo[3], r.wpo[4]) : new Vector4(1f, 2f, 0.01f, 0.04f));
            return m;
        }
    }
}
