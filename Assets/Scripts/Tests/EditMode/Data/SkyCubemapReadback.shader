Shader "Hidden/GoF2/Tests/CubemapReadback"
{
    Properties { _Cube ("Cube", Cube) = "black" {} }
    SubShader
    {
        Cull Off ZWrite Off ZTest Always
        Pass
        {
            CGPROGRAM
            #pragma vertex vert_img
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"
            samplerCUBE _Cube;
            float _Face, _Mip;
            float4 frag(v2f_img input) : SV_Target
            {
                float2 p = input.uv * 2.0 - 1.0;
                float3 direction;
                if (_Face < 0.5) direction = float3(1, -p.y, -p.x);
                else if (_Face < 1.5) direction = float3(-1, -p.y, p.x);
                else if (_Face < 2.5) direction = float3(p.x, 1, p.y);
                else if (_Face < 3.5) direction = float3(p.x, -1, -p.y);
                else if (_Face < 4.5) direction = float3(p.x, -p.y, 1);
                else direction = float3(-p.x, -p.y, -1);
                return texCUBElod(_Cube, float4(direction, _Mip));
            }
            ENDCG
        }
    }
}
