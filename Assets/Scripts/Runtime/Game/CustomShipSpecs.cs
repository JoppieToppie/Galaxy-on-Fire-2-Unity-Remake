// CustomShipSpecs.cs
// The mods' Chorus layer, rift, portal and engine fx specs (moved out of Database.cs, which loads them).

using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using GoF2Remake.Flight;

namespace GoF2Remake.Data
{
    /// <summary>Chorus's trim sheets and platings on a mod material (a ships.json / station "materials" entry's "chorus";
    /// GoF2/Hull's ChorusLayers, after M_TrimLayersMaster / M_NPCShipTrimMaster / M_PlatingMaster's compiled base passes;
    /// Modding/README.md "Chorus layers"). The model carries UV0 (the trim sheet, or the plating), UV1 (the tiling layer and
    /// dirt) and UV3 (the palette: one swatch per face). 'palette': LayerColors (left half, its colours already linear) and
    /// LayerData (right half) side by side, read linear by texel. Trim: 'tilingDiffuse' / 'tilingRmo' / 'tilingNormal' over
    /// UV1 x 'tiling'; 'trimAo' (Trim AAO: R the accent mask, B occlusion x 'aoIntensity'), 'trimNormal', 'trimEmissive'
    /// (its channels x 'emissiveR' / 'G' / 'B' x 'emissiveAmount'; 'emissiveUvShift' only on faces shifted out of the
    /// palette) over UV0; 'accentColor' (null = none) with 'accentMetal' / 'accentRoughness' / 'accentNormal'. Plating:
    /// 'tilingDiffuse' / 'tilingRmo' / 'tilingNormal' are Albedo / ORM / Normal over UV0 x 'tiling'. 'dirt' / 'dirtMask' /
    /// 'dirtRoughness' (Dirt BaseColor x 'dirtTint', over UV1) by the vertex colour's red ('dirtAlpha': x its alpha too;
    /// 'dirtByAlpha': by its alpha instead of its red; 'dirtOverEmissive': the dirt covers the trim emissive too, the
    /// M_NPCShipTrimMaster's dirt).
    /// 'kickerColor' / 'kickerExp' (0 = none): the far rim, faded in past 'kickerFadeOffset' over 'kickerFadeLength' (world
    /// units), with the emissive x 'distanceBoost' there; 'nearEmission' the emissive's factor up close (M_NPCShipTrimMaster's
    /// 2). Every emission x 'emissionScale' (Chorus's HDR to the remake's bloom).</summary>
    /// <summary>A material's "portal" block: Chorus's FTL portal (M_FTL_Portal) or its glow (M_FTL_PortalGlow), drawn by
    /// GoF2/ChorusPortal. kind "portal": 'noise' (T_main) in polar coordinates x (1, tilingV), scrolling by panningV, ^
    /// structurePower x structureMult into the colour 'curve' (one row), 'height' (its bump offset by heightRatio and the
    /// refraction's mask), 'sphereNormal' / 'ringNormal' and 'ior' / 'pulseSpeed' / 'pulseB' / 'refraction' the scene
    /// bent behind it, x 'fade'. kind "glow": 'gradient' at -UV, lerp(color x g, the curve at g, lerpColor) x g. kind "core"
    /// (Guilt's, MP_Guilt_Core_Radial_02): 'noise' (the threads) in polar coordinates of the card's UVs pinched by 'pinch' x
    /// (tilingU, tilingV), read panned by (speedU, panningV) and (-speedU, panningV), added; the core 1 - e^-(2.333 edge)^2
    /// ^ corePower x coreMult; the colour the 'curve' at threads + core (x 'fade'); the alpha (threads + threads^threadsPower
    /// x threadsMult + core) x the core's edge - (1 - masterAlpha), faded within 'depthFade' (game units) of what is behind
    /// it; alpha-blended.</summary>
    [System.Serializable] public class ChorusPortalSpec
    {
        public string kind;   // "portal" or "glow"; empty = off
        public string noise, height, curve, sphereNormal, ringNormal, gradient;
        public float tilingV = 0.15f, panningV = 0.33f, structurePower = 1.5f, structureMult = 1f, heightRatio = -1f, fade = 1f;
        public float ior = 1.5f, pulseSpeed = -0.4f, pulseB = 3f, refraction = 0.05f;
        public float[] color;
        public float lerpColor = 1f;
        public float tilingU = 1f, speedU = 0.05f, pinch = -1.6f, corePower = 8.845f, coreMult = 1.2f, threadsPower = 1.5f;
        public float threadsMult = 5f, masterAlpha = 1f, depthFade;
        public bool On => kind == "portal" || kind == "core" ? !string.IsNullOrEmpty(noise) : kind == "glow" && !string.IsNullOrEmpty(gradient);
        public bool Glow => kind == "glow";
        public bool Core => kind == "core";

        /// <summary>Its maps: (path, linear, normal map).</summary>
        public System.Collections.Generic.IEnumerable<(string path, bool linear, bool normal)> Textures()
        {
            if (!On) yield break;
            foreach (var t in new[] { (noise, true, false), (height, true, false), (curve, true, false), (sphereNormal, true, false), (ringNormal, true, false), (gradient, true, false) })
                if (!string.IsNullOrEmpty(t.Item1)) yield return t;
        }
    }

    /// <summary>A material's "wave" block (GoF2/Hull's GlowWave; ModMaterials.GlowWave), after Chorus's M_Phoenix (its compiled
    /// base pass): the 'pattern' (R its strength, G and B its phase) over UV0 x 'tiling'; at each texel the phase
    /// frac(G - B - time x 'speed') makes a triangle wave t (0 at its ends, 1 in its middle) that runs along the pattern;
    /// the glow lerp('min', 'max', t) x t x R x the 'mask' image's 'channel' (0 R, 1 G, 2 B; over UV0) x 'multiplier', added to
    /// the emission. Both images read as data.</summary>
    /// <summary>Chorus's hit flash (M_Phoenix's compiled base pass): for 'duration' seconds after a hit, 'color' (HDR: HitColor x
    /// HitEmissiveStrength) fading out, in a ring growing from the hit to 'radius' (game units) and a fresnel^7 glow within it,
    /// x the pattern (the wave pattern's alpha: T_Lu_Noise_29 at 2 uv and at 5 uv turning, ((a + b) / 2)^4) with 'pattern'.</summary>
    [System.Serializable] public class HitFlashSpec
    {
        public float[] color;
        public float radius = 648f, duration = 0.04f;
        public bool pattern;
    }

    [System.Serializable] public class GlowWaveSpec
    {
        public string pattern, mask;
        public int channel = 1;
        public float tiling = 1f, speed = 1f, multiplier = 1f;
        public float[] min, max;
        public bool On => !string.IsNullOrEmpty(pattern) && !string.IsNullOrEmpty(mask);
    }

    /// <summary>A material's "rift" block: Chorus's rift vortex (M_PortalRift_2, on SM_Rift_Vortex), drawn added by
    /// GoF2/ChorusRift. Its maps (each read as data, R unless said): 'tiled' (T_HeroRift_Tileable), 'strip' (the bolts' 1D
    /// pulse), 'lightning' / 'cloudMask' (N x N flipbooks, 'frames' N, over UV0 / UV1), 'cloud' (R the clouds, G their
    /// height), 'rock' (the dark background). Each "...UV" is [tiling u, v, pan u, v a second]; the rest as the material
    /// instance's parameters (see the shader's header). 'exposure' scales the whole (Chorus's HDR to the remake's).</summary>
    [System.Serializable] public class ChorusRiftSpec
    {
        public string tiled, strip, lightning, cloudMask, cloud, rock;
        public float[] mainUV, detailUV, cloudsUV, rockUV, detailOffset, heightPan;
        public float mainPow = 0.7f, detailPow = 7f, detailMul = 1f, redCenter = 1794f, cloudsPow = 2f, heightRatio = 1.5f;
        public float cloudPow = 15f, cloudMul = 100f, boltSpeed = 0.1f, pulseRate1 = 0.05f, pulseRate2 = 0.02f, sequenceTime = 0.1f;
        public float frames = 4f, lightningMul = 100000f, lightningCloud = 200f, gradation = 4f;
        public float blendExp = 1f, blendMult = 1f, corePow = 35f, coreTint = 0.05f, exposure = 0.4f;
        public float[] inner, outer, core, brightness, background, clouds;
        /// <summary>Remake (2026-11-11): "bottom": Chorus's M_PortalRift_BOTTOM (the Rift seen from inside, LocRFA's vortex):
        /// one 'emissive' colour for the inner / outer blend, the rock in 'baseColor', the bolts and the cloud lightning not
        /// held to the red centre, the clouds in the emissive colour without the g^2; alpha-blended, fading out within
        /// 'depthFade' of what is behind it and nearer than 'fadeOffset' + 'fadeLength' to the camera (game units).</summary>
        public string mode;
        public float[] emissive, baseColor;
        public float depthFade, fadeOffset, fadeLength;
        /// <summary>The vertex shader's world position offset (M_PortalRift_2's / _BOTTOM's: the vertex along its normal by
        /// 'wpoMap' (R) at uv x tiling + t x pan, x saturate(5 g (1 - g)) x the strength): 'wpo' [strength in the model's
        /// own units, tiling u, v, pan u, v]; none = still.</summary>
        public string wpoMap;
        public float[] wpo;
        public bool Bottom => string.Equals(mode, "bottom", System.StringComparison.OrdinalIgnoreCase);
        public bool On => !string.IsNullOrEmpty(tiled);

        /// <summary>Its maps: (path, linear, normal map).</summary>
        public System.Collections.Generic.IEnumerable<(string path, bool linear, bool normal)> Textures()
        {
            if (!On) yield break;
            foreach (var t in new[] { tiled, strip, lightning, cloudMask, cloud, rock, wpoMap })
                if (!string.IsNullOrEmpty(t)) yield return (t, true, false);
        }
    }

    /// <summary>A material's "shield" block: Chorus's M_Shield (its compiled translucent pass on MI_Shield_PlayerCapital_Auxiliary),
    /// drawn added by GoF2/ChorusShield on both faces; the formula is in the shader's header. 'mask' (R, over UV0 x
    /// 'noiseScale', panned by 'pan' [u1, v1, u2, v2]), 'noise' (R, over UV1); lengths ('radius' [start, end], 'ring' [radius
    /// start, end, width start, end]) in the model's own units from its origin; 'cameraFade' [offset, length] and 'depthFade'
    /// in game units; 'exposure' scales it (Chorus's HDR to the remake's).</summary>
    /// <summary>A material's "lava" block: Chorus's flowing lava (M_BrokenPlanet_Core's compiled base pass) added to the
    /// glow of a GoF2/Hull material (HullForwardPass.hlsl LavaFlow, its formula there). Its three maps, read as data: 'emit'
    /// (R the first flow emissive, G the second), 'flow' (RG the first flowmap, BA the second), 'masks' (R / G the time
    /// offsets, B the part mask, A the core mask); 'a' [Magma Tiling, FlowSpeed, Flowmap Tiling, FlowIntensity], 'b'
    /// [TimeOffset Tiling, its intensity, Flowmap UV Texture Offset u, v], 'c' [2nd Magma Tiling, FlowSpeed 2, Flowmap Tiling
    /// 2, FlowIntensity 2], 'd' [TimeOffset 2 Tiling, 2nd core mask multiply, its exp, 2nd magma multiply], 'magma2Exp',
    /// 'tempMin' / 'tempMax' (K), 'mip' / 'mip2' the flowmaps' mip levels, 'glow' the glow's scale.</summary>
    [System.Serializable] public class ChorusLavaSpec
    {
        public string emit, flow, masks;
        public float[] a, b, c, d;
        public float magma2Exp = 1f, tempMin = 400f, tempMax = 3000f, mip, mip2, glow = 1f;
        public bool On => !string.IsNullOrEmpty(emit) && !string.IsNullOrEmpty(flow) && !string.IsNullOrEmpty(masks);
    }

    [System.Serializable] public class ChorusShieldSpec
    {
        public string mask, noise;
        public float[] pan, radius, ring, cameraFade;
        public float noiseScale = 4f, noiseTimeScalar = 0.01f, noisePanSpeed = 0.01f, timeExponent = 0.37f;
        public float edgeModulateAmount = 0.2f, edgeModulateIntensity = 10f, edgeModulateWidth = 0.08f, fresnelExponent = 1f;
        public float modulateColorAmount = 0.3f, timeModulationAmount = 0.2f, opacityNoise = 0.571429f;
        public float radiusExponent = 3f, radiusIntensity = 1f, ringExponent = 3f, ringIntensity = 1f;
        public float opacityStart = 1f, opacityEnd, opacityFacing = 1f, opacityBackface = 0.1f, depthFade, exposure = 1f;
        public bool On => !string.IsNullOrEmpty(mask);

        /// <summary>Its maps: (path, linear, normal map).</summary>
        public System.Collections.Generic.IEnumerable<(string path, bool linear, bool normal)> Textures()
        {
            if (!On) yield break;
            yield return (mask, true, false);
            if (!string.IsNullOrEmpty(noise)) yield return (noise, true, false);
        }
    }

    [System.Serializable] public class ChorusLayersSpec
    {
        public string kind;   // "trim" or "plating"; empty = off
        public string palette, tilingDiffuse, tilingRmo, tilingNormal, trimAo, trimNormal, trimEmissive, dirt, dirtMask, dirtRoughness;
        public float tiling = 1f, aoIntensity = 1f, emissionScale = 1f;
        public float[] accentColor;
        public float accentMetal, accentRoughness, accentNormal = 1f;
        public float[] emissiveR, emissiveG, emissiveB;
        public float emissiveAmount = 1f, distanceBoost = 1f, nearEmission = 1f;
        public bool emissiveUvShift;
        public float[] kickerColor;
        public float kickerExp, kickerFadeOffset, kickerFadeLength = 1f;
        public float[] dirtTint;
        public float dirtUvScale = 1f, dirtMaskUvScale = 1f, dirtAo = 1f, dirtContrast;
        public bool dirtAlpha, dirtByAlpha, dirtOverEmissive;
        // kind "shell" (Chorus's M_Guilt_Shell, its compiled base, depth and vertex passes): no palette; 'mask' (T_Guilt_A: R the
        // body, G the arms), 'noise' (the grey that flows), 'flow' (RG its flow vectors), 'phase' (R the flow's offset) over UV0.
        // A noise flowing at flowSpeed along the flow x flowStrength over UV0 x tiling (the phase's at UV0 x randomness) dissolves
        // it: ((mask.r + armsFade) x 0.5 + a dither - 0.5) x saturate(2 coverage - (1 - noise) x (1 - mask.g)^erode) - (1 -
        // masterAlpha) >= 1/3; pushes it out along its normals by push + pushNoise x (1 - noise) (model units); glows (the mask
        // flowing the same way - emissiveExponent) x emissiveColor x emissiveIntensity x saturate(1 - distance from the model's
        // origin / centerRadius)^2; base colour, metallic and roughness flat.
        public string mask, noise, flow, phase;
        // Remake (2026-11-11): 'glow' the map that flows for the glow (M_Guilt_Shell's: the obsidian rock's AO; none: the
        // mask); the noise map's red and green are also its normal (the base pass's, Unreal's green flipped).
        public string glow;
        public float randomness = 1f, flowSpeed = 1f, flowStrength = 1f, armsFade = 1f, coverage = 0.5f, erode = 1f, masterAlpha = 1f;
        public float push, pushNoise, baseColor, metal = 0.5f, roughness = 0.5f, emissiveExponent = 1f, emissiveIntensity, centerRadius = 1f;
        public float[] emissiveColor;
        // kind "crystal" (Chorus's M_JTU_Blend, its compiled base pass: the Omen crystal, the Prophet's crown; HullForwardPass.hlsl
        // ChorusCrystal): two surfaces A and B ('diffuseA' / 'normalA' / 'mroA' (R metal, G roughness) / 'maskA' (R), and B's),
        // each mapped along the mesh's tangent frame at 'scaleA' / 'scaleB' (Chorus centimetres; the model's units its metres),
        // blended by the vertex colour's red sharpened by a turbulence ('noiseScale', 'noiseContrast', 'noiseOffset') and the
        // breath, against maskA as a height ('transitionSoftness'); A tinted to 'macroColor' by maskA at x 'macroTiling'
        // ('macroAmount'; its roughness toward 'macroRoughness' by 'macroRoughnessAmount'); both overlaid with the inner
        // 'variation' (G), looked up at the position / 'innerScale' pushed along the view by the 'heightmap' (R) x
        // 'innerHeightRatio' and along the normal by 'innerRefraction'; the glow: variation x 'innerGlow' x the breath ('breath':
        // a curve row, R the glow, G added to the blend x 'breathAmount', at frac(time / 'breathInterval' - the distance from
        // the origin / 'pulsePeriod'); a breathInterval of 0 holds it at the row's start) x maskA x 'glowA', or maskB x
        // 'glowPulseB' x 'glowB'; normals x
        // 'normalIntensityA' / 'B', roughness + 'roughnessBiasA' / 'B'; x emissionScale.
        public string diffuseA, normalA, mroA, maskA, diffuseB, normalB, mroB, maskB, heightmap, variation, breath;
        public float scaleA = 25000f, scaleB = 30000f, normalIntensityA = 1f, normalIntensityB = 1f, roughnessBiasA, roughnessBiasB;
        public float[] macroColor, innerGlow;
        public float macroAmount = 1f, macroTiling = 0.05f, macroRoughness = 0.2f, macroRoughnessAmount = 0.5f;
        public float glowA = 2f, glowPulseB = 1f, glowB = 5f, innerRefraction = 1f, innerHeightRatio = 0.37f, innerScale = 150000f;
        public float noiseScale = 50000f, noiseContrast = 0.1f, noiseOffset, breathInterval = 8f, pulsePeriod = 4000000f, breathAmount = 1f;
        public float transitionSoftness = 0.44f;
        // kind "tissue" (Chorus's M_JTU_Faceless, its compiled base pass: the Omen's Faceless ships; GoF2/Hull's ChorusTissue): all
        // glow on a black base, over UV0: 'thickness' (R its thickness, G toward smooth), 'outerVariation' / 'innerVariation'
        // (R) through a parallax of (thickness - 0.5) x 'depth', 'dirt' (B) and the 'ice' mask (R, scrolling 0.1 a second) at x
        // 'noiseTiling', 'normal', 'ao'; lerp('outerGlow' x (dirt + outer), 'innerGlow' x (ice x the inverse fresnel + inner),
        // clamp((outer + inner) x saturate(1 / (thickness x 'strength')) + the breath, 0.5, 1)) (the breath as the crystal's:
        // 'breath', 'breathInterval', 'pulsePeriod'); roughness lerp('roughnessIntensity', 0.05, thickness G); x emissionScale.
        public string thickness, outerVariation, innerVariation, ice, normal, ao;
        public float[] outerGlow;   // (and 'innerGlow', 'dirt', 'breath' as the other kinds')
        public float noiseTiling = 1f, depth = 0.1f, strength = 1f, roughnessIntensity = 1f;
        // Its core (Enable Core: the Omen drones' and the bat swarms' cores): + m x (the glow + saturate(N.V)^'coreContrast' x
        // 'coreColor'), m = saturate(1 - the distance from 'sphereOffset' / 'sphereRadius' (object space, Chorus's cm)) x the
        // thickness x the inverse fresnel^5. No 'coreColor' or a 'coreContrast' of 0: none.
        public float[] coreColor, sphereOffset;
        public float coreContrast, sphereRadius = 1000000f;

        public bool On => !string.IsNullOrEmpty(kind) && (Shell ? !string.IsNullOrEmpty(mask) : Crystal ? !string.IsNullOrEmpty(diffuseA)
            : Tissue ? !string.IsNullOrEmpty(thickness) : !string.IsNullOrEmpty(palette));
        public bool Plating => kind == "plating";
        public bool Shell => kind == "shell";
        public bool Crystal => kind == "crystal";
        public bool Tissue => kind == "tissue";

        /// <summary>The PNGs it reads, and how (linear, normal map): ModMaterials.ChorusLayers, the preloads.</summary>
        public System.Collections.Generic.IEnumerable<(string path, bool linear, bool normal)> Textures()
        {
            if (!On) yield break;
            foreach (var t in new[] { (palette, true, false), (tilingDiffuse, false, false), (tilingRmo, true, false), (tilingNormal, true, true),
                                      (trimAo, true, false), (trimNormal, true, true), (trimEmissive, false, false), (dirt, false, false),
                                      (dirtMask, true, false), (dirtRoughness, true, false), (mask, true, false), (noise, true, false),
                                      (flow, true, false), (phase, true, false), (glow, true, false), (diffuseA, false, false), (normalA, true, true),
                                      (mroA, true, false), (maskA, true, false), (diffuseB, false, false), (normalB, true, true), (mroB, true, false),
                                      (maskB, true, false), (heightmap, true, false), (variation, true, false), (breath, true, false),
                                      (thickness, true, false), (outerVariation, true, false), (innerVariation, true, false), (ice, true, false),
                                      (normal, true, true), (ao, true, false) })
                if (!string.IsNullOrEmpty(t.Item1)) yield return t;
        }
    }

    /// <summary>A mod ship's throttle-driven glow (Modding.ModShipBuilder, ThrottleGlow): the
    /// hull triangles of the renderers whose name contains 'mesh' (empty = any) and of 'submesh' (-1 = all) whose UVs
    /// touch the lit part of 'mask' (a PNG in the mod; a plain white mask takes them all), copied
    /// 'offset' game units out along their normals and drawn additive with the mask, tinted 'color' (RGB); the glow
    /// intensity runs from 'idle' (throttle 0) to 'full' (throttle 100 %) and up to 'boost' while boosting.</summary>
    [System.Serializable] public class CustomThrottleGlow
    {
        public int submesh = -1;
        public string mask, mesh;
        public float[] color;
        public float idle = 0.35f, full = 4f, boost = 7f, offset = 0.5f;
        public float off = -1f;           // remake mods: the level while parked in a hangar (engines off); below 0 = idle
        public float trailWidth;          // game units; > 0: a trail in the glow's colour from the glow's rear ends while
        public float trailTime = 0.6f;    // boosting or travelling (planet jump, jumpgate, Khador Drive), 'trailTime' s long
        public float trailBrightness = 0.3f;   // the trail x the glow's level
        public int trailCount;            // 0 = one trail at each side's rear end; > 0 = that many along the glow's whole
                                          // rear edge, shaped like an ellipse across it: 'trailWidth' / 'trailTime' /
                                          // brightness in the middle, less toward the ends (the Millennium Falcon's band)
    }

    /// <summary>One assembled prefab (assemblies.json): Resources/Assembled/{pack}/{category}/{name}.prefab.</summary>
    /// <summary>Remake mods: an engine effect like Galaxy on Fire 3's at every exhaust mount (slotType 3; Modding.EngineFx), in
    /// place of the glow disc and the exhaust particles. Up to three parts, each a PNG in the mod (additive: black shows
    /// nothing), in the mount's glowColor (else the ship's engineGlowColor, else 'color'); sizes in game units. Each follows the
    /// engines like the other engine effects (EngineDrive: off while the engine part is, longer with the throttle and boost).</summary>
    /// <summary>Remake mods: Galaxy on Fire 3's engine effect at every exhaust (ships.json / an exhaust style's / a mobile
    /// station's "engineFx", Modding.EngineFx), as GoF3 draws it: its engine scene's parts and its Fork particles.</summary>
    [System.Serializable] public class CustomEngineFx
    {
        /// <summary>The nozzle radius an engine is drawn for when its "nozzle" isn't given (game units: GoF3's Nivelian
        /// exhaust, 1.62 GoF3 units x 53.5).</summary>
        public const float DefaultNozzle = 87f;
        public string meshes;                // GoF3's engine scene (Modding.EngineModel: its parts' meshes, textures and shader
                                             // options, from the GoF3 importer)
        public float meshScale = 1f;         // game units per unit of the meshes (GoF3's: 53.5)
        public float meshGlow = 1f;          // x the meshes' brightness (GoF3 draws them into an 8-bit frame: 1 = never past
                                             // white, more blooms)
        public float nozzle;                 // the nozzle radius the effect is drawn for (game units; 0 = DefaultNozzle):
                                             // exhaust styles are sized against it, on this ship and as a style (Modding.ModExhausts)
        public CustomForkEmitter trailParticles;     // GoF3's engine trail as its Fork particles, at each exhaust
        public CustomForkEmitter contrailParticles;  // GoF3's contrails, at the "contrails" points
        public CustomForkEmitter boostParticles;     // GoF3's booster flash at each exhaust, emitted only while boosting
        public float[] contrails;            // [x, y, z, ...] game units from the ship's centre (position_engine's axes)
        public bool Any => !string.IsNullOrEmpty(meshes) || trailParticles?.Any == true || contrailParticles?.Any == true || boostParticles?.Any == true;
        public float NozzleRadius => nozzle > 0f ? nozzle : DefaultNozzle;
    }

    /// <summary>Remake mods: one Fork Particle Studio emitter of Galaxy on Fire 3 (its .psb's EData, the GoF3 importer's
    /// tools/fork_psb.py), as GoF3's Fork runtime runs it (Modding.EngineFx): particles born at the emitter at 'rate' a second,
    /// spread along the path it moved, still where they were born (speed 0: a wake), each living 'life' seconds, sized
    /// start -> mid (at 'sizeMidTime' of its life) -> end, coloured through four keys at 'colorTimes', drawn additively
    /// with 'texture' stretched along the wake. Sizes in the units of the engineFx's "meshScale".</summary>
    [System.Serializable] public class CustomForkEmitter
    {
        public string texture;               // a PNG in the mod
        public float[] life;                 // [min, max] seconds
        public float[] sizeStart, sizeMid, sizeEnd;   // [min, max]
        public float sizeMidTime = 0.5f;
        public float[] colors;               // 4 x rgba (0..1, gamma as GoF3 draws them)
        public float[] colorTimes;           // 4 shares of the life (0, a, b, 1)
        public float rate = 30f;             // particles a second
        public int max = 100;                // the most alive per emitter
        public bool local;                   // the particles ride with the emitter (else they stay where they were born)
        // Thrown particles (a room's "particles", Modding.ForkParticles; GoF3's hangar sparks): Fork's cone birth
        // (_frkParticleBirthCone: a direction within atan(spread / 10) of the emitter's axis, at a speed in [min, max]) and its
        // gravity (EData +0xd0, _frkParticleDefaultPhysics), in the room's metres
        public float[] speed;                // [min, max] metres a second (none: still)
        public float spread;                 // Fork's cone (EData +0xe0): the direction's sideways part against 10 up
        public float[] axis;                 // the emitter's up (room space; default straight up)
        public float gravity;                // metres a second squared along the room's y (GoF3's falling sparks: negative)
        public float[] burstEvery;           // [min, max] seconds between bursts: the emitter only bursts (Fork's burst-only
        public int[] burstCount;             // emitters, rate 0, which the game fires), [min, max] particles each
        public bool Any => !string.IsNullOrEmpty(texture) && life != null && life.Length >= 1 && life[life.Length - 1] > 0f;   // (Fork's lives often start at 0)
    }
}
