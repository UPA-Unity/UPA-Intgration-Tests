Shader "Hidden/Core/GGXIblSampleData"
{
    SubShader
    {
        Pass
        {
            Cull   Off
            ZTest  Always
            ZWrite Off
            Blend  Off

            HLSLPROGRAM
            #pragma editor_sync_compilation
            #pragma target 3.5

            #pragma vertex Vert
            #pragma fragment Frag

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
            #include "GGXIblSampleData.hlsl"

            float4 Vert(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                uint2 texCoord = uint2(positionCS.xy);
                return ComputeGgxIblSample(texCoord.x, texCoord.y + 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
