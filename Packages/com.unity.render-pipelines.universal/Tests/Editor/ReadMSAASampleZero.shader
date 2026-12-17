// Copies sample 0 of a bindMS render texture into a single-sampled target of the same size.
Shader "Hidden/Test/ReadMSAASampleZero"
{
    SubShader
    {
        ZWrite Off ZTest Always Cull Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5

            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"

            Texture2DMS<float4> _Source;

            float4 Vert(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                return _Source.Load(int2(positionCS.xy), 0);
            }
            ENDHLSL
        }
    }
}
