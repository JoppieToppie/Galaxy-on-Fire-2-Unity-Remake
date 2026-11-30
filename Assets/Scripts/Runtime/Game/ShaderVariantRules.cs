// ShaderVariantRules.cs
// Remake: the shader variants a build leaves out (EditorTools.ShaderVariantStripper; a rule here so the tests reach it, the
// Editor scripts have no assembly of their own). URP's Lit, and GoF2/Hull with it, multiplies out every feature URP may turn on;
// a full Linux build spent 640 of its 940 s on 14 612 variants (2026-10-26), GoF2/Hull 4232 of them at 1.5 s each, of which
// only 8 combinations are real material differences. Each rule is a feature this game can't turn on. Anyone adding such a
// feature must drop its rule: a stripped variant fails quietly, the nearest one left being drawn instead.
//   FOG_EXP, FOG_EXP2: fog is always linear (OrbitBuilder.SetupSky, StationLevelViews) and off in the scenes' own settings.
//   LOD_FADE_CROSSFADE: no LODGroup fades (ShaderVariantTests checks the prefabs, AutoLods makes none).
//   _LIGHT_COOKIES: no light has a cookie.
//   _SHADOWS_PCSS: both URP assets have PCSS off (m_MainLightShadowsPCSS / m_AdditionalLightShadowsPCSS 0), so URP
//   never sets it (ShadowUtils).
//   _SCREEN_SPACE_IRRADIANCE: set only with the Surface Cache GI renderer feature, which neither renderer has (PC: SSAO only).
//   _VOLUMETRIC_FOG, _FOG_VOLUMETRIC: set only by URP's volumetric fog renderer feature, which neither renderer has
//   (_FOG_ANALYTIC, the pair's other half, stays).
//   _LIGHT_FALLOFF_QUADRATIC: the Global Settings' light falloff is Inverse Squared (URPLightFalloffSettings 0).
//   URP's own prefiltering already drops these four with the assets as they are; the rules keep them out should it not.
//   Not stripped, though nothing uses them: _REFLECTION_PROBE_BLENDING / _BOX_PROJECTION / _ATLAS, _LIGHT_LAYERS and
//   REFLECTION_PROBE_ROTATION. URP turns them on every frame from the assets' settings (no scene has a reflection probe or
//   a rendering layer other than the default), so a stripped variant would be the one asked for: switch the settings off
//   in the URP assets / Global Settings instead, and URP strips them itself.
//   Hidden/TerrainEngine: the project has no terrain, yet a build compiles these.
//   STEREO_INSTANCING_ON (Linux, Android, iOS): VR can't start there. OpenXR ships no Linux library, Android has no XR loader in
//   the project and iOS no XR settings at all. Windows keeps it, and so does macOS: OpenXR ships a loader for its players.

namespace GoF2Remake.Data
{
    public static class ShaderVariantRules
    {
        public static bool UnusedKeyword(string keyword, bool vr) => keyword switch
        {
            "FOG_EXP" or "FOG_EXP2" or "LOD_FADE_CROSSFADE" or "_LIGHT_COOKIES" => true,
            "_SHADOWS_PCSS" or "_SCREEN_SPACE_IRRADIANCE" or "_VOLUMETRIC_FOG" or "_FOG_VOLUMETRIC" or "_LIGHT_FALLOFF_QUADRATIC" => true,
            "STEREO_INSTANCING_ON" => !vr,
            _ => false,
        };

        public static bool UnusedShader(string shader) => shader.StartsWith("Hidden/TerrainEngine/");
    }
}
