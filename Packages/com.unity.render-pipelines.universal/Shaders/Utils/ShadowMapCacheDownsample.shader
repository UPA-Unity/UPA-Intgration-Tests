Shader "Hidden/Universal Render Pipeline/ShadowMapCacheDownsample"
{
    HLSLINCLUDE
        #pragma target 3.5
        #pragma editor_sync_compilation
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"

        static const int k_CubeFaceCount = 6;

        TEXTURE2D_FLOAT(_ShadowMapCacheDownsampleSource);
        float _ShadowMapCacheDownsampleSourceSize;
        float4x4 _ShadowMapCacheDownsampleDestinationToWorld;
        float4x4 _ShadowMapCacheDownsampleWorldToDestination;
        float4x4 _ShadowMapCacheDownsampleWorldToSourceFaces[k_CubeFaceCount];
        float4x4 _ShadowMapCacheDownsampleSourceFacesToWorld[k_CubeFaceCount];
        float4 _ShadowMapCacheDownsampleSourceFaceTiles[k_CubeFaceCount];
        float4 _ShadowMapCacheDownsampleLightPosition;
        float _ShadowMapCacheDownsampleMissingSlopeBias;

        #if UNITY_REVERSED_Z
        #define FAR_DEPTH 0.0
        #define FARTHER_BY(depth, offset) ((depth) - (offset))
        #else
        #define FAR_DEPTH 1.0
        #define FARTHER_BY(depth, offset) ((depth) + (offset))
        #endif

        float LoadSourceDepth(int2 texel)
        {
            return LOAD_TEXTURE2D(_ShadowMapCacheDownsampleSource, texel).r;
        }

        float ReconstructCenterDepth(float2 texelPosition, int2 tileMin, int2 tileMax)
        {
            int2 first = (int2)floor(texelPosition - 0.5) - 1;
            float depth[4][4];
            for (int y = 0; y < 4; ++y)
            {
                for (int x = 0; x < 4; ++x)
                    depth[y][x] = LoadSourceDepth(clamp(first + int2(x, y), tileMin, tileMax));
            }

            float slopeX = 0.5 * abs(depth[1][2] - depth[1][1] + depth[2][2] - depth[2][1]);
            float slopeY = 0.5 * abs(depth[2][1] - depth[1][1] + depth[2][2] - depth[1][2]);
            float curvature = 0.0;
            for (int row = 0; row < 4; ++row)
            {
                for (int i = 1; i < 3; ++i)
                {
                    curvature = max(curvature, abs(depth[row][i - 1] - 2.0 * depth[row][i] + depth[row][i + 1]));
                    curvature = max(curvature, abs(depth[i - 1][row] - 2.0 * depth[i][row] + depth[i + 1][row]));
                }
            }
            bool coversEveryTexel = depth[1][1] != FAR_DEPTH && depth[1][2] != FAR_DEPTH && depth[2][1] != FAR_DEPTH && depth[2][2] != FAR_DEPTH;

            float slope = max(slopeX, slopeY);
            if (!coversEveryTexel || curvature > 0.5 * slope + 1e-6)
                return LoadSourceDepth(clamp((int2)floor(texelPosition), tileMin, tileMax));

            float centerDepth = 0.25 * (depth[1][1] + depth[1][2] + depth[2][1] + depth[2][2]);
            return saturate(FARTHER_BY(centerDepth, _ShadowMapCacheDownsampleMissingSlopeBias * slope));
        }

        float FragCenterDepth(Varyings input) : SV_Depth
        {
            int lastTexel = (int)_ShadowMapCacheDownsampleSourceSize - 1;
            return ReconstructCenterDepth(input.texcoord * _ShadowMapCacheDownsampleSourceSize, int2(0, 0), int2(lastTexel, lastTexel));
        }

        float FragCubeFaceCenterDepth(Varyings input) : SV_Depth
        {
            float4 destinationPoint = mul(_ShadowMapCacheDownsampleDestinationToWorld, float4(input.texcoord, 0.5, 1.0));
            float3 positionWS = destinationPoint.xyz / destinationPoint.w;
            int face = (int)CubeMapFaceID(positionWS - _ShadowMapCacheDownsampleLightPosition.xyz);

            float4 sourceCoord = mul(_ShadowMapCacheDownsampleWorldToSourceFaces[face], float4(positionWS, 1.0));
            float2 sourceUV = sourceCoord.xy / sourceCoord.w;
            float4 tile = _ShadowMapCacheDownsampleSourceFaceTiles[face];
            int2 tileMin = (int2)tile.xy;
            float sourceDepth = ReconstructCenterDepth(tile.xy + sourceUV * tile.z, tileMin, tileMin + (int)tile.z - 1);
            if (sourceDepth == FAR_DEPTH)
                return FAR_DEPTH;

            float4 occluder = mul(_ShadowMapCacheDownsampleSourceFacesToWorld[face], float4(sourceUV, sourceDepth, 1.0));
            float4 destinationCoord = mul(_ShadowMapCacheDownsampleWorldToDestination, float4(occluder.xyz / occluder.w, 1.0));
            return saturate(destinationCoord.z / destinationCoord.w);
        }
    ENDHLSL

    SubShader
    {
        Tags{ "RenderPipeline" = "UniversalPipeline" }

        Pass
        {
            Name "CenterDepth"
            ZWrite On ZTest Always Blend Off Cull Off ColorMask 0

            HLSLPROGRAM
                #pragma vertex Vert
                #pragma fragment FragCenterDepth
            ENDHLSL
        }

        Pass
        {
            Name "CubeFaceCenterDepth"
            ZWrite On ZTest Always Blend Off Cull Off ColorMask 0

            HLSLPROGRAM
                #pragma vertex Vert
                #pragma fragment FragCubeFaceCenterDepth
            ENDHLSL
        }
    }

    Fallback Off
}
