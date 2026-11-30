// Remake (#334, players' request 2026-11-16): sharpening for every GPU (SharpenPass, Options > Graphics "Sharpening"):
// AMD FidelityFX Contrast Adaptive Sharpening (CAS, MIT licence) in its single-pass form: a cross of 4 neighbours weighted
// by how much room the 3 x 3 neighbourhood leaves before it clips, so edges sharpen without halos and flat areas stay
// smooth. On the tonemapped picture after the post-processing, in gamma space like the shader's reference; _SharpenParams.z
// is CAS's sharpness (0..1: the negative lobe's peak -1/8 .. -1/5).
Shader "Hidden/GoF2/Sharpen"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off

        Pass
        {
            Name "Sharpen"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float4 _SharpenParams;   // x, y: one pixel in uv; z: CAS's sharpness 0..1

            float3 ToGamma(float3 c)
            {
            #if UNITY_COLORSPACE_GAMMA
                return saturate(c);
            #else
                return LinearToSRGB(saturate(c));
            #endif
            }

            float3 ToLinear(float3 c)
            {
            #if UNITY_COLORSPACE_GAMMA
                return c;
            #else
                return SRGBToLinear(c);
            #endif
            }

            float3 S(float2 uv, float x, float y)
            {
                return ToGamma(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv + float2(x, y) * _SharpenParams.xy).rgb);
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 uv = input.texcoord;
                float4 centre = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_PointClamp, uv);
                float3 a = S(uv, -1, -1), b = S(uv, 0, -1), c = S(uv, 1, -1);
                float3 d = S(uv, -1, 0), e = ToGamma(centre.rgb), f = S(uv, 1, 0);
                float3 g = S(uv, -1, 1), h = S(uv, 0, 1), i = S(uv, 1, 1);
                // the soft minimum and maximum of the neighbourhood (cross + the whole 3 x 3)
                float3 mn = min(min(min(d, e), min(f, b)), h);
                mn += min(mn, min(min(a, c), min(g, i)));
                float3 mx = max(max(max(d, e), max(f, b)), h);
                mx += max(mx, max(max(a, c), max(g, i)));
                // how far it may sharpen before clipping, then the negative lobe's weight (CAS: sqrt(amp) x -1 / lerp(8, 5, sharpness))
                float3 amp = sqrt(saturate(min(mn, 2.0 - mx) / max(mx, 1e-5)));
                float3 w = -amp / lerp(8.0, 5.0, _SharpenParams.z);
                float3 sharp = saturate(((b + d + f + h) * w + e) / (4.0 * w + 1.0));
                return float4(ToLinear(sharp), centre.a);
            }
            ENDHLSL
        }
    }
}
