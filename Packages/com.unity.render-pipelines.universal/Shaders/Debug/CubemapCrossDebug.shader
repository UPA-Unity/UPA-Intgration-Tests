Shader "Hidden/Universal Render Pipeline/Debug/CubemapCrossDebug"
{
    SubShader
    {
        Pass
        {
            ZWrite Off
            ZTest Always
            Blend Off
            Cull Off

            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            TEXTURECUBE(_Cubemap);
            // Metal ignores the explicit mip level with a point sampler.
            SAMPLER(s_linear_clamp_sampler);
            float _Mip;
            float _MipSize;
            float _Exposure;

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float2 uv : TEXCOORD0;
            };

            Varyings Vert(uint vertexID : SV_VertexID)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(vertexID);
                output.uv = GetFullScreenTriangleTexCoord(vertexID);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float2 cellCoord = float2(input.uv.x * 4.0, (1.0 - input.uv.y) * 3.0);
                int2 cell = min(int2(cellCoord), int2(3, 2));
                float2 st = (floor(frac(cellCoord) * _MipSize) + 0.5) / _MipSize * 2.0 - 1.0;

                float3 direction;
                if (cell.y == 0 && cell.x == 1)      direction = float3(st.x, 1.0, st.y);
                else if (cell.y == 2 && cell.x == 1) direction = float3(st.x, -1.0, -st.y);
                else if (cell.y == 1 && cell.x == 0) direction = float3(-1.0, -st.y, st.x);
                else if (cell.y == 1 && cell.x == 1) direction = float3(st.x, -st.y, 1.0);
                else if (cell.y == 1 && cell.x == 2) direction = float3(1.0, -st.y, -st.x);
                else if (cell.y == 1 && cell.x == 3) direction = float3(-st.x, -st.y, -1.0);
                else return float4(0.0, 0.0, 0.0, 0.0);

                float3 color = SAMPLE_TEXTURECUBE_LOD(_Cubemap, s_linear_clamp_sampler, direction, _Mip).rgb;
                return float4(color * exp2(_Exposure), 1.0);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
