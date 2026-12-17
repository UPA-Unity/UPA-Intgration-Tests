Shader "Hidden/Core/GGXConvolve"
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

            SAMPLER(s_trilinear_clamp_sampler);

            TEXTURECUBE(_MainTex);

            TEXTURE2D(_GgxIblSamples);

            float _Level;
            float _InvOmegaP;
            float4x4 _PixelCoordToViewDirWS;

            struct Attributes
            {
                uint vertexID : SV_VertexID;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings Vert(Attributes input)
            {
                Varyings output;
                output.positionCS = GetFullScreenTriangleVertexPosition(input.vertexID);
                return output;
            }

            float4 Frag(Varyings input) : SV_Target
            {
                float3 viewDirWS = normalize(mul(float3(input.positionCS.xy, 1.0), (float3x3)_PixelCoordToViewDirWS));
                float3 N = -viewDirWS;
                float3 V = N;

                float perceptualRoughness = MipmapLevelToPerceptualRoughness(_Level);
                float roughness = PerceptualRoughnessToRoughness(perceptualRoughness);
                uint  sampleCount = GetGGXFilterSampleCount(_Level);

                return IntegrateLD(TEXTURECUBE_ARGS(_MainTex, s_trilinear_clamp_sampler),
                                   _GgxIblSamples,
                                   V, N,
                                   roughness,
                                   _Level - 1,
                                   _InvOmegaP,
                                   sampleCount,
                                   true,
                                   true);
            }
            ENDHLSL
        }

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

            SAMPLER(s_point_clamp_sampler);

            TEXTURECUBE(_MainTex);

            float4x4 _PixelCoordToViewDirWS;

            float4 Vert(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float3 viewDirWS = mul(float3(positionCS.xy, 1.0), (float3x3)_PixelCoordToViewDirWS);
                return SAMPLE_TEXTURECUBE_LOD(_MainTex, s_point_clamp_sampler, -viewDirWS, 0);
            }
            ENDHLSL
        }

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

            SAMPLER(s_point_clamp_sampler);

            TEXTURECUBE(_MainTex);

            float _SourceLevel;
            float4x4 _PixelCoordToViewDirWS;

            float4 Vert(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            // Weights each source texel by its solid angle; a plain 2x2 average over-weights the cube corners.
            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float4 radianceSum = 0.0;
                float weightSum = 0.0;
                for (uint j = 0; j < 2; ++j)
                {
                    for (uint i = 0; i < 2; ++i)
                    {
                        float2 sourcePixel = 2.0 * positionCS.xy + float2(i, j) - 0.5;
                        float3 viewDirWS = mul(float3(sourcePixel, 1.0), (float3x3)_PixelCoordToViewDirWS);
                        float weight = pow(dot(viewDirWS, viewDirWS), -1.5);
                        radianceSum += weight * SAMPLE_TEXTURECUBE_LOD(_MainTex, s_point_clamp_sampler, -viewDirWS, _SourceLevel);
                        weightSum += weight;
                    }
                }
                return radianceSum / weightSum;
            }
            ENDHLSL
        }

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

            TEXTURE2D(_GGXDownsampledFace);

            float4 Vert(uint vertexID : SV_VertexID) : SV_POSITION
            {
                return GetFullScreenTriangleVertexPosition(vertexID);
            }

            float4 Frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                return LOAD_TEXTURE2D(_GGXDownsampledFace, uint2(positionCS.xy));
            }
            ENDHLSL
        }
    }
}
