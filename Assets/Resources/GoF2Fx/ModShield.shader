// GoF2/ModShield: a mod ship's shield bubble (ships.json / items.json "shieldLook", Flight.ShieldLook). Additive and unlit:
// _Color (HDR; ShieldLook sets it each frame: the shield's colour at its charge, a hit's flare, the opacity in a) x the
// texture (_MainTex over the bubble's UVs, u round it, v pole to pole; tiled by _MainTex_ST, moving by _Scroll tiles a
// second) x the edge glow (1 - N.V)^_Rim (0: even all over; a faint 15 % in the middle so a hit still shows there).
// _Inflate: the "hull" shape's shell, the hull's meshes pushed out along their normals (0 on the bubble).
Shader "GoF2/ModShield"
{
    Properties
    {
        [HDR] _Color ("Colour (a: opacity)", Color) = (0.3, 0.7, 1, 0.15)
        _MainTex ("Pattern", 2D) = "white" {}
        _Scroll ("Scroll (tiles/s)", Vector) = (0, 0, 0, 0)
        _Rim ("Edge sharpness (0: even)", Float) = 2
        _Inflate ("Pushed out along the normals (world units)", Float) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "RenderPipeline" = "UniversalPipeline" }
        Blend One One
        ZWrite Off
        Cull Back

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float4 _MainTex_ST;
                float4 _Scroll;
                float _Rim;
                float _Inflate;
            CBUFFER_END

            struct Attributes { float4 positionOS : POSITION; float3 normalOS : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct Varyings { float4 positionCS : SV_POSITION; float2 uv : TEXCOORD0; float3 normalWS : TEXCOORD1; float3 viewWS : TEXCOORD2; UNITY_VERTEX_OUTPUT_STEREO };

            Varyings vert(Attributes i)
            {
                Varyings o;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.normalWS = TransformObjectToWorldNormal(i.normalOS);
                float3 pos = TransformObjectToWorld(i.positionOS.xyz) + normalize(o.normalWS) * _Inflate;   // the hull shell
                o.positionCS = TransformWorldToHClip(pos);
                o.viewWS = GetWorldSpaceViewDir(pos);
                o.uv = i.uv * _MainTex_ST.xy + _MainTex_ST.zw + _Scroll.xy * _Time.y;
                return o;
            }

            half4 frag(Varyings i) : SV_Target
            {
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);
                half ndv = saturate(dot(normalize(i.normalWS), normalize(i.viewWS)));
                half edge = _Rim > 0 ? saturate(0.15 + pow(1 - ndv, _Rim) * 1.5) : 1;
                half3 tex = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv).rgb;
                return half4(_Color.rgb * tex * edge * _Color.a, 0);
            }
            ENDHLSL
        }
    }
}
