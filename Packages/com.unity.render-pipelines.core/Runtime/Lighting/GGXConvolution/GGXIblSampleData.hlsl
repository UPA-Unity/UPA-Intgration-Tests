#ifndef GGX_IBL_SAMPLE_DATA
#define GGX_IBL_SAMPLE_DATA

#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Common.hlsl"
#include "Packages/com.unity.render-pipelines.core/ShaderLibrary/ImageBasedLighting.hlsl"

// Keep in sync with kIblSampleCounts in ConvolveBRDF.cpp, which convolves imported SpecularGGX cubemaps.
// Desktop counts on every platform, so baked and realtime probes use the same kernel.
static const uint kMaxIblSampleCount = 89;
static const uint kMaxCandidateSampleCount = 4 * kMaxIblSampleCount;

uint GetGGXFilterSampleCount(uint mipLevel)
{
    switch (mipLevel)
    {
        case 1: return 21;
        case 2: return 34;
        case 3: return 55;
        case 4:
        case 5:
        case 6: return kMaxIblSampleCount;
        default: return 0;
    }
}

float4 ComputeGgxIblSample(uint sampleIndex, uint mipLevel)
{
    float roughness = PerceptualRoughnessToRoughness(MipmapLevelToPerceptualRoughness(mipLevel));
    uint requestedSampleCount = GetGGXFilterSampleCount(mipLevel);

    // Single exit: FXC reports an early return here as a potentially uninitialized return value.
    float4 result = float4(0, 0, 0, 0);
    if (sampleIndex < requestedSampleCount)
    {
        float3 V = float3(0, 0, 1);
        float3 localL;
        float NdotL, NdotH, LdotH;

        uint sampleCount = requestedSampleCount;
        bool found = false;
        for (; sampleCount <= kMaxCandidateSampleCount; sampleCount++)
        {
            uint acceptedSampleCount = 0;
            uint shiftedSampleIndex = 0;

            for (uint i = 0; i < sampleCount; i++)
            {
                SampleGGXDir(Golden2dSeq(i, sampleCount), V, k_identity3x3, roughness, localL, NdotL, NdotH, LdotH, true);
                if (NdotL > 0)
                {
                    if (acceptedSampleCount == sampleIndex)
                        shiftedSampleIndex = i;
                    acceptedSampleCount++;
                }
            }

            if (acceptedSampleCount == requestedSampleCount)
            {
                sampleIndex = shiftedSampleIndex;
                found = true;
                break;
            }
        }

        if (found)
        {
            SampleGGXDir(Golden2dSeq(sampleIndex, sampleCount), V, k_identity3x3, roughness, localL, NdotL, NdotH, LdotH, true);

            float pdf = 0.25 * D_GGX(NdotH, roughness);
            float omegaS = rcp(sampleCount * pdf);
            result = float4(localL, omegaS);
        }
    }
    return result;
}

#endif
