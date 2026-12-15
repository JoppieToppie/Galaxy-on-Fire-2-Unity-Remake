// GoF2/Hull: URP Lit (com.unity.render-pipelines.universal 17.7's Shaders/Lit.shader, copied unchanged) with one change: the
// ForwardLit pass's fragment is HullPassFragment (HullForwardPass.hlsl), URP's own fragment plus the original's
// BumpRimCubeShader reflection and rim terms. The ship / station / object materials with a specular map use it
// (AssetImport, ModAssetsBuilder: the mods' templates too). Every pass includes HullInput.hlsl (URP's LitInput.hlsl with the
// livery and decal values in UnityPerMaterial) and the _Livery* / _Decal* properties are declared: a kit's liveries and
// decals (ModShips.ApplyLivery / ApplyDecals). When
// URP is updated, copy its Lit.shader again and repeat the marked lines (and HullInput.hlsl).
Shader "GoF2/Hull"
{
    Properties
    {
        // Specular vs Metallic workflow
        _WorkflowMode("WorkflowMode", Float) = 1.0

        [MainTexture] _BaseMap("Albedo", 2D) = "white" {}
        [MainColor] _BaseColor("Color", Color) = (1,1,1,1)

        _Cutoff("Alpha Cutoff", Range(0.0, 1.0)) = 0.5

        _Smoothness("Smoothness", Range(0.0, 1.0)) = 0.5
        _SmoothnessTextureChannel("Smoothness texture channel", Float) = 0

        _Metallic("Metallic", Range(0.0, 1.0)) = 0.0
        _MetallicGlossMap("Metallic", 2D) = "white" {}

        _SpecColor("Specular", Color) = (0.2, 0.2, 0.2)
        _SpecGlossMap("Specular", 2D) = "white" {}

        [ToggleOff] _SpecularHighlights("Specular Highlights", Float) = 1.0
        [ToggleOff] _EnvironmentReflections("Environment Reflections", Float) = 1.0
        [ToggleOff] _ScreenSpaceReflections("Screen Space Reflections", Float) = 1.0
        [ToggleUI] _ScreenSpaceReflectionsContributeTransparent("Screen Space Reflections Contribute Transparent", Float) = 1.0

        _BumpScale("Scale", Float) = 1.0
        _BumpMap("Normal Map", 2D) = "bump" {}

        _Parallax("Scale", Range(0.005, 0.08)) = 0.005
        _ParallaxMap("Height Map", 2D) = "black" {}

        _OcclusionStrength("Strength", Range(0.0, 1.0)) = 1.0
        _OcclusionMap("Occlusion", 2D) = "white" {}

        [HDR] _EmissionColor("Color", Color) = (0,0,0)
        _EmissionMap("Emission", 2D) = "white" {}

        _DetailMask("Detail Mask", 2D) = "white" {}
        _DetailAlbedoMapScale("Scale", Range(0.0, 2.0)) = 1.0
        _DetailAlbedoMap("Detail Albedo x2", 2D) = "linearGrey" {}
        _DetailNormalMapScale("Scale", Range(0.0, 2.0)) = 1.0
        [Normal] _DetailNormalMap("Normal Map", 2D) = "bump" {}

        // SRP batching compatibility for Clear Coat (Not used in Lit)
        [HideInInspector] _ClearCoatMask("_ClearCoatMask", Float) = 0.0
        [HideInInspector] _ClearCoatSmoothness("_ClearCoatSmoothness", Float) = 0.0

        // Blending state
        _Surface("__surface", Float) = 0.0
        _Blend("__blend", Float) = 0.0
        _ReceiveFog("__receiveFog", Float) = 1.0
        _Cull("__cull", Float) = 2.0
        [ToggleUI] _AlphaClip("__clip", Float) = 0.0
        [HideInInspector] _SrcBlend("__src", Float) = 1.0
        [HideInInspector] _DstBlend("__dst", Float) = 0.0
        [HideInInspector] _SrcBlendAlpha("__srcA", Float) = 1.0
        [HideInInspector] _DstBlendAlpha("__dstA", Float) = 0.0
        [HideInInspector] _ZWrite("__zw", Float) = 1.0
        [HideInInspector] _BlendModePreserveSpecular("_BlendModePreserveSpecular", Float) = 1.0
        [HideInInspector] _AlphaToMask("__alphaToMask", Float) = 0.0
        [HideInInspector] _AddPrecomputedVelocity("_AddPrecomputedVelocity", Float) = 0.0
        [HideInInspector] _XRMotionVectorsPass("_XRMotionVectorsPass", Float) = 1.0

        [ToggleUI] _ReceiveShadows("Receive Shadows", Float) = 1.0
        // Editmode props
        _QueueOffset("Queue offset", Float) = 0.0

        // ObsoleteProperties
        // GoF2: a kit's livery (ModShips.ApplyLivery, HullForwardPass.hlsl; HullInput.hlsl's UnityPerMaterial)
        [HideInInspector][NoScaleOffset] _LiveryMap("Livery", 2D) = "black" {}
        [HideInInspector] _LiveryParams("Livery params", Vector) = (0, 0, 0, 0)
        [HideInInspector] _LiveryTransform("Livery transform", Vector) = (1, 1, 0, 0)
        [HideInInspector] _LiveryParams2("Livery params 2", Vector) = (0, 0, 1, 0.4)
        [HideInInspector] _LiveryColor("Livery colour", Color) = (1, 1, 1, 0)
        [HideInInspector] _LiveryForward("Livery forward", Vector) = (-1, 0, 0, 0)
        [HideInInspector] _LiveryRight("Livery right", Vector) = (0, 0, 1, 0)
        [HideInInspector] _LiveryUp("Livery up", Vector) = (0, 1, 0, 0)
        [HideInInspector] _DecalParams("Decal params", Vector) = (0, 0, 0, 0)
        [HideInInspector] _DecalColor1("Decal colour 1", Color) = (1, 1, 1, 1)
        [HideInInspector] _DecalColor2("Decal colour 2", Color) = (1, 1, 1, 1)
        [HideInInspector] _DecalColor3("Decal border colour", Color) = (0, 0, 0, 1)
        // GoF2: EVERSPACE 2's structure layers (HullInput.hlsl, HullForwardPass.hlsl Es2StructureLayers; ModMaterials)
        [HideInInspector] _Es2Wear("ES2 wear", Vector) = (1, 0.5, 0, 0.5)
        [HideInInspector] _Es2Wear2("ES2 wear 2", Vector) = (0.5, 1, 0, -1)
        [HideInInspector] _Es2Grunge("ES2 grunge", Vector) = (0, 1, 0, 0)
        [HideInInspector] _Es2WearMap("ES2 wear (C_R_MT_H)", 2D) = "black" {}
        [HideInInspector] [Normal] _Es2WearNormalMap("ES2 wear normal", 2D) = "bump" {}
        [HideInInspector] _Es2WearNoiseMap("ES2 wear noise", 2D) = "white" {}
        [HideInInspector] _Es2GrungeMap("ES2 grunge", 2D) = "white" {}
        // GoF2: Chorus's trim sheets and platings (HullInput.hlsl, HullForwardPass.hlsl ChorusLayers; ModMaterials.ChorusLayers)
        [HideInInspector] _ChorusParams("Chorus params", Vector) = (0, 1, 1, 1)
        [HideInInspector] _ChorusAccent("Chorus accent", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusAccent2("Chorus accent 2", Vector) = (0, 0, 1, 0)
        [HideInInspector] _ChorusEmitR("Chorus emissive R", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusEmitG("Chorus emissive G", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusEmitB("Chorus emissive B", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusKicker("Chorus kicker", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusKicker2("Chorus kicker 2", Vector) = (0, 1, 1, 0)
        [HideInInspector] _ChorusDirt("Chorus dirt", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusDirt2("Chorus dirt 2", Vector) = (1, 1, 1, 0)
        [HideInInspector] _ChorusDirt3("Chorus dirt 3", Vector) = (0, 0, 0, 0)
        [HideInInspector] _ChorusPalette("Chorus palette", 2D) = "grey" {}
        [HideInInspector] _ChorusDirtRough("Chorus dirt roughness", 2D) = "grey" {}
        // GoF2: a glow travelling along a pattern (Chorus's M_Phoenix glow lines; HullForwardPass.hlsl GlowWave; ModMaterials
        // GlowWave): x its multiplier (0 = off), y the pattern's tiling, z its speed, w the mask's channel (0 R, 1 G, 2 B)
        [HideInInspector] _WaveParams("Glow wave", Vector) = (0, 1, 1, 1)
        [HideInInspector] _WaveMin("Glow wave min", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WaveMax("Glow wave max", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WavePattern("Glow wave pattern", 2D) = "black" {}
        // GoF2: a wreck piece's burn and disintegration (HullWreck.hlsl; World.WreckBreakup): x burn, y cut away, z cells a
        // unit, w the edge's width; the glow's colour
        [HideInInspector] _WreckFx("Wreck burn / dissolve", Vector) = (0, 0, 1, 0.1)
        [HideInInspector] _WreckBurnColor("Wreck burn colour", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WreckBurn("Wreck burn map: tiling, offset, falloff, by vertex red", Vector) = (1, 0, 0, 0)
        [HideInInspector] _WreckBurnMap("Wreck burn noise", 2D) = "black" {}
        // GoF2: Chorus's flowing lava (HullForwardPass.hlsl LavaFlow; ModMaterials.LavaFlow): its numbers (HullInput.hlsl), _LavaE.w
        // the glow's scale (0 = off), its three packed maps
        [HideInInspector] _LavaA("Lava A", Vector) = (6, 0.1, 1, 0.1)
        [HideInInspector] _LavaB("Lava B", Vector) = (1, 1, 0, 0)
        [HideInInspector] _LavaC("Lava C", Vector) = (30, 0.1, 1, 0.1)
        [HideInInspector] _LavaD("Lava D", Vector) = (1, 1, 1, 1)
        [HideInInspector] _LavaE("Lava E", Vector) = (1, 400, 3000, 0)
        [HideInInspector] _LavaF("Lava F", Vector) = (0, 0, 0, 0)
        [HideInInspector] _LavaEmit("Lava emissives", 2D) = "black" {}
        [HideInInspector] _LavaFlowMaps("Lava flowmaps", 2D) = "grey" {}
        [HideInInspector] _LavaMasks("Lava masks", 2D) = "black" {}
        // GoF2: the hit flash (HullForwardPass.hlsl HitFlash; World.HullHitFlash): age, radius (m), duration, pattern mode
        [HideInInspector] _HitFx("Hit flash", Vector) = (1, 1, 0.04, 0)
        [HideInInspector] _HitPos("Hit position", Vector) = (0, 0, 0, 0)
        [HideInInspector] _HitColor("Hit colour", Vector) = (0, 0, 0, 0)
        [HideInInspector] _WaveMask("Glow wave mask", 2D) = "black" {}
        // GoF2: a mod specular material's GoF3 terms (HullForwardPass.hlsl GoF3ShipShader; ModMaterials): x environment, y rim,
        // z GoF3's specular multiplier, w 1 = that multiplier is in the map (on the whole specular) / 0 = on the highlight
        [HideInInspector] _GoF3Params("GoF3 params", Vector) = (1, 1, 1, 0)
        // GoF2: a GoF3 material's own environment cube (HullForwardPass.hlsl GoF3ShipShader; ModMaterials.GoF3Environment): x 1 =
        // _GoF3EnvMap holds it (a 6:1 strip), y the strip's texel height. Declared so a material copy (a kit skin's) keeps them.
        [HideInInspector] _GoF3Env("GoF3 environment cube", Vector) = (0, 0, 0, 0)
        [HideInInspector] _GoF3EnvMap("GoF3 environment strip", 2D) = "black" {}

        [HideInInspector] _MainTex("BaseMap", 2D) = "white" {}
        [HideInInspector] _Color("Base Color", Color) = (1, 1, 1, 1)
        [HideInInspector] _GlossMapScale("Smoothness", Float) = 0.0
        [HideInInspector] _Glossiness("Smoothness", Float) = 0.0
        [HideInInspector] _GlossyReflections("EnvironmentReflections", Float) = 0.0

        [HideInInspector][NoScaleOffset]unity_Lightmaps("unity_Lightmaps", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset]unity_LightmapsInd("unity_LightmapsInd", 2DArray) = "" {}
        [HideInInspector][NoScaleOffset]unity_ShadowMasks("unity_ShadowMasks", 2DArray) = "" {}
    }

    SubShader
    {
        // Universal Pipeline tag is required. If Universal render pipeline is not set in the graphics settings
        // this Subshader will fail. One can add a subshader below or fallback to Standard built-in to make this
        // material work with both Universal Render Pipeline and Builtin Unity Pipeline
        Tags
        {
            "RenderType" = "Opaque"
            "RenderPipeline" = "UniversalPipeline"
            "UniversalMaterialType" = "Lit"
            "IgnoreProjector" = "True"
        }
        LOD 300

        // ------------------------------------------------------------------
        //  Forward pass. Shades all light in a single pass. GI + emission + Fog
        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "ForwardLit"
            Tags
            {
                "LightMode" = "UniversalForward"
            }

            // -------------------------------------
            // Render State Commands
            Blend[_SrcBlend][_DstBlend], [_SrcBlendAlpha][_DstBlendAlpha]
            ZWrite[_ZWrite]
            Cull[_Cull]
            AlphaToMask[_AlphaToMask]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex LitPassVertex
            #pragma fragment HullPassFragment   // GoF2: the original's reflection and rim (HullForwardPass.hlsl)

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local_fragment _SURFACE_TYPE_TRANSPARENT
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON _ALPHAMODULATE_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _GOF2_BICUBIC   // Modified: bicubic sampling up close (HullInput)
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma shader_feature_local _GOF2_PBR   // GoF2: a mod's PBR material, no GoF2 terms (HullForwardPass.hlsl); both stages: the shell's push (HullInput.hlsl ChorusIsShell)
            #pragma multi_compile_local_fragment _ _GOF2_WRECK   // GoF2: a wreck piece / warp-in (HullWreck.hlsl): set on runtime copies (WreckBreakup.WreckVariant), so multi_compile

            // -------------------------------------
            // Universal Pipeline keywords
#if defined(UNITY_PLATFORM_META_QUEST)
            #pragma multi_compile _ META_QUEST_LIGHTUNROLL
#endif
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOW_RECEIVER_NORMAL_BIAS
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHTS
            #pragma multi_compile _ _LIGHT_FALLOFF_QUADRATIC
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_ATLAS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SHADOWS_PCSS
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile_fragment _ _VOLUMETRIC_FOG
            #pragma multi_compile_fragment _FOG_ANALYTIC _FOG_VOLUMETRIC
            #pragma shader_feature_local_fragment _TRANSPARENT_RECEIVE_FOG
            #pragma multi_compile _ _LIGHT_LAYERS
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ _EXPOSURE
#if defined(UNITY_PLATFORM_META_QUEST)
            #pragma multi_compile _ META_QUEST_ORTHO_PROJ
            #pragma multi_compile _ META_QUEST_NO_SPOTLIGHTS_LIGHT_LOOP
#endif
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"


            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ DEBUG_DISPLAY
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Fog.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "HullLitForwardPass.hlsl"   // GoF2: URP's LitForwardPass with the vertex colour (EVERSPACE 2's layers)
            #include "HullForwardPass.hlsl"   // GoF2
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags
            {
                "LightMode" = "ShadowCaster"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ZTest LEqual
            ColorMask 0
            Cull[_Cull]
            ZClip [_ZClip]

            HLSLPROGRAM
            #define _SHADOW_CASTER_ZCLIP 1
            #pragma target 3.0   // GoF2: (2.0) the shell's push reads its noise in the vertex shader

            // -------------------------------------
            // Shader Stages
            #pragma vertex HullShadowPassVertex   // GoF2: URP's, Chorus's shell pushed and dissolved (HullInput.hlsl)
            #pragma fragment HullShadowPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _GOF2_PBR   // GoF2: the shell's push and dissolve only in the mods' variant (ChorusIsShell)

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Universal Pipeline keywords

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            // This is used during shadow map generation to differentiate between directional and punctual light shadows, as they use different formulas to apply Normal Bias
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW

            // -------------------------------------
            // Includes
            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "Packages/com.unity.render-pipelines.universal/Shaders/ShadowCasterPass.hlsl"
            Varyings HullShadowPassVertex(Attributes input)
            {
                if (ChorusIsShell()) input.positionOS.xyz += input.normalOS * ChorusShellPush(input.texcoord);
                return ShadowPassVertex(input);
            }
            half4 HullShadowPassFragment(Varyings input) : SV_TARGET
            {
            #if defined(_ALPHATEST_ON)
                if (ChorusIsShell()) ChorusShellClip(input.uv, input.positionCS.xy);
            #endif
                return ShadowPassFragment(input);
            }
            ENDHLSL
        }

        Pass
        {
            // Lightmode matches the ShaderPassName set in UniversalRenderPipeline.cs. SRPDefaultUnlit and passes with
            // no LightMode tag are also rendered by Universal Render Pipeline
            Name "GBuffer"
            Tags
            {
                "LightMode" = "UniversalGBuffer"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite[_ZWrite]
            ZTest LEqual
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 4.5

            // Deferred Rendering Path does not support the OpenGL-based graphics API:
            // Desktop OpenGL, OpenGL ES 3.0, WebGL 2.0.
            #pragma exclude_renderers gles3 glcore

            // -------------------------------------
            // Shader Stages
            #pragma vertex LitGBufferPassVertex
            #pragma fragment LitGBufferPassFragment

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            //#pragma shader_feature_local_fragment _ALPHAPREMULTIPLY_ON
            #pragma shader_feature_local_fragment _EMISSION
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _OCCLUSIONMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED

            #pragma shader_feature_local_fragment _SPECULARHIGHLIGHTS_OFF
            #pragma shader_feature_local_fragment _ENVIRONMENTREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma shader_feature_local _RECEIVE_SHADOWS_OFF

            // -------------------------------------
            // Universal Pipeline keywords
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOW_RECEIVER_NORMAL_BIAS
            //#pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            //#pragma multi_compile _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SCREEN_SPACE_REFLECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _DBUFFER_MRT1 _DBUFFER_MRT2 _DBUFFER_MRT3
            #pragma multi_compile_fragment _ _RENDER_PASS_ENABLED
            #pragma multi_compile_fragment _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ EVALUATE_SH_MIXED EVALUATE_SH_VERTEX
            #pragma multi_compile _ _EXPOSURE
            #include_with_pragmas "Packages/com.unity.render-pipelines.core/ShaderLibrary/FoveatedRenderingKeywords.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LIGHTMAP_SHADOW_MIXING
            #pragma multi_compile _ SHADOWS_SHADOWMASK
            #pragma multi_compile _ DIRLIGHTMAP_COMBINED
            #pragma multi_compile _ LIGHTMAP_ON
            #pragma multi_compile_fragment _ LIGHTMAP_BICUBIC_SAMPLING
            #pragma multi_compile_fragment _ REFLECTION_PROBE_ROTATION
            #pragma multi_compile _ DYNAMICLIGHTMAP_ON
            #pragma multi_compile _ USE_LEGACY_LIGHTMAPS
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            #pragma multi_compile_fragment _ _SCREEN_SPACE_IRRADIANCE
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #pragma instancing_options renderinglayer
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitGBufferPass.hlsl"
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/GBufferOutputFormat.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags
            {
                "LightMode" = "DepthOnly"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            ColorMask R
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0   // GoF2: (2.0) the shell's push reads its noise in the vertex shader

            // -------------------------------------
            // Shader Stages
            #pragma vertex HullDepthOnlyVertex   // GoF2: URP's, Chorus's shell pushed
            #pragma fragment HullDepthOnlyFragment   // GoF2: URP's, a wreck's cut-away part and the shell's dissolve left out (HullWreck.hlsl)

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _GOF2_PBR   // GoF2: the shell's push and dissolve only in the mods' variant (ChorusIsShell)
            #pragma multi_compile_local_fragment _ _GOF2_WRECK   // GoF2: the wreck cut only in the wreck variant (HullWreck.hlsl)

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "Packages/com.unity.render-pipelines.universal/Shaders/DepthOnlyPass.hlsl"
            #include "HullWreck.hlsl"   // GoF2
            struct HullDepthAttributes   // (URP's Attributes with the normal: the shell's push)
            {
                float4 position : POSITION;
                float3 normalOS : NORMAL;
                float4 tangentOS : TANGENT;
                float2 texcoord : TEXCOORD0;
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };
            Varyings HullDepthOnlyVertex(HullDepthAttributes i)
            {
                Attributes a = (Attributes)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, a);
                a.position = i.position;
                a.texcoord = i.texcoord;
            #if defined(REQUIRES_TANGENT_SPACE_VIEW_DIR_INTERPOLATOR)
                a.normalOS = i.normalOS;
                a.tangentOS = i.tangentOS;
            #endif
                if (ChorusIsShell()) a.position.xyz += i.normalOS * ChorusShellPush(i.texcoord);
                return DepthOnlyVertex(a);
            }
            half HullDepthOnlyFragment(Varyings input) : SV_TARGET
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                HullWreckClip(HullWreckPixelToWorld(input.positionCS));
            #if defined(_ALPHATEST_ON)
                if (ChorusIsShell()) ChorusShellClip(input.uv, input.positionCS.xy);
            #endif
                return DepthOnlyFragment(input);
            }
            ENDHLSL
        }

        // This pass is used when drawing to a _CameraNormalsTexture texture
        Pass
        {
            Name "DepthNormals"
            Tags
            {
                "LightMode" = "DepthNormals"
            }

            // -------------------------------------
            // Render State Commands
            ZWrite On
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 3.0   // GoF2: (2.0) the shell's push reads its noise in the vertex shader

            // -------------------------------------
            // Shader Stages
            #pragma vertex HullDepthNormalsVertex   // GoF2: URP's, Chorus's shell pushed
            #pragma fragment HullDepthNormalsFragment   // GoF2: URP's, a wreck's cut-away part and the shell's dissolve left out (HullWreck.hlsl)

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local _NORMALMAP
            #pragma shader_feature_local _PARALLAXMAP
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma shader_feature_local_fragment _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _SCREENSPACEREFLECTIONS_OFF
            #pragma shader_feature_local _GOF2_PBR   // GoF2: the shell's push and dissolve only in the mods' variant (ChorusIsShell)
            #pragma multi_compile_local_fragment _ _GOF2_WRECK   // GoF2: the wreck cut only in the wreck variant (HullWreck.hlsl)

            // -------------------------------------
            // Unity defined keywords
            #pragma multi_compile _ LOD_FADE_CROSSFADE

            // -------------------------------------
            // Universal Pipeline keywords
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/RenderingLayers.hlsl"
            #pragma multi_compile _ _WRITE_SMOOTHNESS
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT

            //--------------------------------------
            // GPU Instancing
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitDepthNormalsPass.hlsl"
            #include "HullWreck.hlsl"   // GoF2
            Varyings HullDepthNormalsVertex(Attributes input)
            {
                if (ChorusIsShell()) input.positionOS.xyz += input.normal * ChorusShellPush(input.texcoord);
                return DepthNormalsVertex(input);
            }
            void HullDepthNormalsFragment(Varyings input, out half4 outNormalWS : SV_Target0
            #ifdef _WRITE_RENDERING_LAYERS
                , out uint outRenderingLayers : SV_Target1
            #endif
            )
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                HullWreckClip(HullWreckPixelToWorld(input.positionCS));
            #if defined(REQUIRES_UV_INTERPOLATOR)
                if (ChorusIsShell()) ChorusShellClip(input.uv, input.positionCS.xy);
            #endif
                DepthNormalsFragment(input, outNormalWS
            #ifdef _WRITE_RENDERING_LAYERS
                    , outRenderingLayers
            #endif
                );
            }
            ENDHLSL
        }

        // This pass it not used during regular rendering, only for lightmap baking.
        Pass
        {
            Name "Meta"
            Tags
            {
                "LightMode" = "Meta"
            }

            // -------------------------------------
            // Render State Commands
            Cull Off

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex UniversalVertexMeta
            #pragma fragment UniversalFragmentMetaLit

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _SPECULAR_SETUP
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _SMOOTHNESS_TEXTURE_ALBEDO_CHANNEL_A
            #pragma shader_feature_local _ _DETAIL_MULX2 _DETAIL_SCALED
            #pragma shader_feature_local_fragment _SPECGLOSSMAP
            #pragma shader_feature EDITOR_VISUALIZATION

            // Required for SampleEmission to sample the emission; GI extraction gates emission
            // by the material's GI flags instead of the keyword.
            #define _EMISSION 1

            // -------------------------------------
            // Includes
            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitMetaPass.hlsl"

            ENDHLSL
        }

        Pass
        {
            Name "Universal2D"
            Tags
            {
                "LightMode" = "Universal2D"
            }

            // -------------------------------------
            // Render State Commands
            Blend[_SrcBlend][_DstBlend]
            ZWrite[_ZWrite]
            Cull[_Cull]

            HLSLPROGRAM
            #pragma target 2.0

            // -------------------------------------
            // Shader Stages
            #pragma vertex vert
            #pragma fragment frag

            // -------------------------------------
            // Material Keywords
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma shader_feature_local_fragment _ _ALPHAPREMULTIPLY_ON

            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DOTS.hlsl"

            // -------------------------------------
            // Includes
            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include "Packages/com.unity.render-pipelines.universal/Shaders/Utils/Universal2D.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "MotionVectors"
            Tags { "LightMode" = "MotionVectors" }
            ColorMask RG

            HLSLPROGRAM
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY

            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }

        Pass
        {
            Name "XRMotionVectors"
            Tags { "LightMode" = "XRMotionVectors" }
            ColorMask RGBA

            // Stencil write for obj motion pixels
            Stencil
            {
                WriteMask 1
                Ref 1
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma shader_feature_local _ALPHATEST_ON
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile _ APPLICATION_SPACE_WARP_MOTION_TRANSPARENT
            #pragma shader_feature_local_vertex _ADD_PRECOMPUTED_VELOCITY
            #define APPLICATION_SPACE_WARP_MOTION 1

            #include "HullInput.hlsl"   // GoF2: URP's LitInput with the livery values
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/Shaders/Utils/ObjectMotionVectors.hlsl"
            ENDHLSL
        }
    }

    FallBack "Hidden/Universal Render Pipeline/FallbackError"
    CustomEditor "UnityEditor.Rendering.Universal.ShaderGUI.LitShader"
}
