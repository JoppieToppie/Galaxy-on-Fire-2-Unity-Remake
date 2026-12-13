// The seamless planet jump's warp (Visuals.HyperWarpPass, World.HyperJump; Remake, experimental, the user's request
// 2026-12-12: "space distortion" with a clear push and pull, a look of its own and not the Khador Slipstream's; no flash, and
// the middle kept readable so the planet flown at is seen growing). Over the
// whole frame, centred on the course on screen (_WarpCenter, viewport, y up), all of it scaled by _WarpStrength (0..1):
//   lens      space pinched toward the course and stretched at the edges (the frame seen through a bent lens), with rings
//             of distortion running outward from the course (_WarpFlow, seconds) and a slight twist about it
//   streaks   the picture smeared outward from the course, longer at the edges: 8 taps along the ray
//   colour    red and blue pulled apart along the ray, more at the edges
//   lines     thin bright lines of light tearing past radially (a hash of the angle), faster with the strength
//   tunnel    the edges darkened and tinted a cold blue-violet
Shader "Hidden/GoF2/HyperWarp"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off

        Pass
        {
            Name "HyperWarp"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

            float2 _WarpCenter;
            float _WarpStrength, _WarpFlow, _WarpAspect;

            float Hash(float n) { return frac(sin(n * 12.9898) * 43758.5453); }

            float3 Tap(float2 uv) { return SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, saturate(uv)).rgb; }

            float4 Frag(Varyings input) : SV_Target
            {
                float s = saturate(_WarpStrength);
                float2 uv = input.texcoord;
                // Distances in a square frame (the aspect taken out), so the rings stay round.
                float2 d = uv - _WarpCenter;
                d.x *= _WarpAspect;
                float r = length(d);
                float2 dir = d / max(r, 1e-4);
                float ang = atan2(dir.y, dir.x);

                // The lens: r' = r * (1 - k + k * r^2 * 1.6), pinched in the middle, stretched out at the edges, plus the
                // rings riding outward and the twist.
                // (the middle, where the planet flown at stands, bent least: the pinch and the rings grow outward)
                float outer = smoothstep(0.05, 0.45, r);
                float k = 0.32 * s;
                float lensR = r * (1.0 - k * outer + k * min(r * r * 1.6, 2.5));
                float ring = sin(r * 38.0 - _WarpFlow * 14.0) * exp(-r * 1.6) * outer;
                lensR += ring * 0.01 * s;
                float twist = 0.22 * s * s * exp(-r * 2.0) * outer;
                float ca = cos(twist), sa = sin(twist);
                float2 bent = float2(dir.x * ca - dir.y * sa, dir.x * sa + dir.y * ca) * lensR;
                bent.x /= _WarpAspect;
                float2 src = _WarpCenter + bent;

                // Streaks outward from the course and the colour split along the same ray.
                float2 ray = bent / max(length(bent), 1e-4);
                float len = s * s * 0.18 * smoothstep(0.12, 0.7, r);
                float3 sum = 0;
                [unroll] for (int i = 0; i < 8; i++)
                {
                    float t = i / 7.0;
                    sum += Tap(src - ray * len * t);
                }
                float3 col = sum / 8.0;
                float split = 0.018 * s * saturate(r * 1.2);
                col.r = lerp(col.r, Tap(src + ray * split).r, s);
                col.b = lerp(col.b, Tap(src - ray * split).b, s);

                // Lines of light tearing past: thin wedges at hashed angles, their bright parts running outward.
                float lanes = 140.0;
                float lane = floor((ang + PI) / (2.0 * PI) * lanes);
                float within = frac((ang + PI) / (2.0 * PI) * lanes);
                float seed = Hash(lane);
                float wedge = smoothstep(0.5, 0.0, abs(within - 0.5) / max(0.06 + 0.25 * seed, 1e-3));
                float run = frac(r * (1.2 + seed * 2.0) - _WarpFlow * (1.5 + seed * 3.0) * (0.4 + s));
                float streak = wedge * smoothstep(0.0, 0.15, run) * smoothstep(0.55, 0.15, run) * step(0.55, seed);
                streak *= smoothstep(0.08, 0.5, r) * s * s;
                col += streak * float3(0.65, 0.8, 1.0) * 1.6;

                // The tunnel: dark, cold edges; light at the course.
                float edge = saturate(r * 1.25 - 0.25);
                col = lerp(col, col * float3(0.55, 0.6, 1.0) * 0.6, edge * edge * s);
                return float4(col, 1.0);
            }
            ENDHLSL
        }
    }
}
