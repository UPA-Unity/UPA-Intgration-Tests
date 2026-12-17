Shader "Hidden/Universal Render Pipeline/VignetteGeometry"
{
    Properties
    {
        _StencilRef ("StencilRef", Int) = 0
        _StencilWriteMask ("StencilWriteMask", Int) = 0
    }

    HLSLINCLUDE
    #pragma multi_compile _ STEREO_INSTANCING_ON STEREO_MULTIVIEW_ON

    #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
    #include "Packages/com.unity.render-pipelines.universal/Shaders/PostProcessing/Common.hlsl"

    // Must match GeometryVignettePass.k_SegmentCount
    #define SEGMENT_COUNT 64

    half4 _Vignette_Params1;
    float4 _Vignette_Params2;
#ifdef USING_STEREO_MATRICES
    float4 _Vignette_ParamsXR;
    float4 _Quad_View_Uv_Remap_scalesXR;  // xy = Eye0 scale, zw = Eye1 scale
    float4 _Quad_View_Uv_Remap_offsetsXR; // xy = Eye0 offset, zw = Eye1 offset
#endif
    float _VignetteGeometry_FlipSign;
    float _VignetteGeometry_FalloffFraction;

    #define VignetteColor       _Vignette_Params1.rgb
    #define VignetteRoundness   _Vignette_Params1.w
    #define VignetteIntensity   _Vignette_Params2.z
    #define VignetteSmoothness  _Vignette_Params2.w

    // Two triangles per segment. x: segment offset, y: 0 on the inner polygon, 1 on the outer polygon
    static const uint2 kRingCorners[6] = { uint2(0, 0), uint2(0, 1), uint2(1, 0), uint2(1, 0), uint2(0, 1), uint2(1, 1) };

    struct RingAttributes
    {
        uint vertexID : SV_VertexID;
        UNITY_VERTEX_INPUT_INSTANCE_ID
    };

    struct RingVaryings
    {
        float4 positionCS : SV_POSITION;
        float2 uv : TEXCOORD0;
        UNITY_VERTEX_OUTPUT_STEREO
    };

    float2 GetVignetteCenter()
    {
    #ifdef USING_STEREO_MATRICES
        return unity_StereoEyeIndex == 0 ? _Vignette_ParamsXR.xy : _Vignette_ParamsXR.zw;
    #else
        return _Vignette_Params2.xy;
    #endif
    }

    // The vignette is evaluated in the outer view's UV, like the post vignette. Identity except in the Quad View inner pass.
    float2 OuterToTargetUV(float2 uv)
    {
    #ifdef USING_STEREO_MATRICES
        float2 scale = unity_StereoEyeIndex == 0 ? _Quad_View_Uv_Remap_scalesXR.xy : _Quad_View_Uv_Remap_scalesXR.zw;
        float2 offset = unity_StereoEyeIndex == 0 ? _Quad_View_Uv_Remap_offsetsXR.xy : _Quad_View_Uv_Remap_offsetsXR.zw;
        return (uv - offset) / scale;
    #else
        return uv;
    #endif
    }

    // innerScale/outerScale are in units of the f == 0 ellipse. circumscribe pushes the polygon outside its ellipse.
    // The caller must run UNITY_SETUP_INSTANCE_ID first, since the eye index is used before this is called.
    RingVaryings RingVertex(RingAttributes input, float innerScale, bool circumscribeInner, float outerScale, bool circumscribeOuter)
    {
        RingVaryings output;
        UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(output);

        float2 center = GetVignetteCenter();
        uint2 corner = kRingCorners[input.vertexID % 6];
        float angle = (input.vertexID / 6 + corner.x) * (TWO_PI / SEGMENT_COUNT);

        bool circumscribe = corner.y ? circumscribeOuter : circumscribeInner;
        float2 direction = float2(cos(angle), sin(angle)) * (circumscribe ? rcp(cos(PI / SEGMENT_COUNT)) : 1.0);
        float2 ellipse = ComputeVignetteEllipse(VignetteIntensity, VignetteRoundness);
        float2 uv = center + direction * ellipse * (corner.y ? outerScale : innerScale);

        float2 positionNDC = OuterToTargetUV(uv) * 2.0 - 1.0;
    #if UNITY_UV_STARTS_AT_TOP
        positionNDC.y *= _VignetteGeometry_FlipSign;
    #endif
        output.positionCS = float4(positionNDC, UNITY_NEAR_CLIP_VALUE, 1.0);
    #ifdef UNITY_PRETRANSFORM_TO_DISPLAY_ORIENTATION
        output.positionCS = ApplyPretransformRotation(output.positionCS);
    #endif
        output.uv = uv;
        return output;
    }

    // Opaque ring: from just outside the f == 0 ellipse to past the screen corners
    RingVaryings VertOpaque(RingAttributes input)
    {
        UNITY_SETUP_INSTANCE_ID(input);
        float2 center = GetVignetteCenter();
        float2 ellipse = ComputeVignetteEllipse(VignetteIntensity, VignetteRoundness);
        float screenReach = length(max(abs(center), abs(1.0 - center)));
        float outerScale = max(1.0, screenReach / min(ellipse.x, ellipse.y));
        return RingVertex(input, 1.0, true, outerScale, true);
    }

    // Transparent ring: from inside the start of the falloff band to the opaque ring's inner edge
    RingVaryings VertTransparent(RingAttributes input)
    {
        UNITY_SETUP_INSTANCE_ID(input);
        return RingVertex(input, 1.0 - _VignetteGeometry_FalloffFraction, false, 1.0, true);
    }

    half4 FragOpaque(RingVaryings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        return half4(VignetteColor, 1.0);
    }

    // Deferred: writes the lighting buffer (GBuffer 3) and the depth slice (GBuffer 4), which deferred passes read
    // instead of the depth buffer with framebuffer fetch. Targets match DeferredLights.GBufferLightingIndex and GBufferDepthIndex.
    struct DeferredRingOutput
    {
        half4 color : SV_Target3;
        float depth : SV_Target4;
    };

    DeferredRingOutput FragOpaqueDeferred(RingVaryings input)
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        DeferredRingOutput output;
        output.color = half4(VignetteColor, 1.0);
        output.depth = input.positionCS.z;
        return output;
    }

    // Clear inside the falloff, then the ComputeVignetteFactor curve across it. Matches ComputeVignetteFactor at maximum smoothness.
    // falloffFraction is the fraction of the ellipse covered by the falloff (GeometryVignettePass.GetFalloffFraction).
    float ComputeGeometryVignetteFactor(float2 uv, float2 center, float intensity, float roundness, float smoothness, float falloffFraction)
    {
        center = UnityStereoTransformScreenSpaceTex(center);
        float2 dist = abs(uv - center) * intensity;

        dist.x *= roundness;
        float t = saturate((length(dist) - (1.0 - falloffFraction)) / falloffFraction);
        return pow(saturate(1.0 - t * t), smoothness);
    }

    half4 FragTransparent(RingVaryings input) : SV_Target
    {
        UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
        half f = ComputeGeometryVignetteFactor(input.uv, GetVignetteCenter(), VignetteIntensity, VignetteRoundness, VignetteSmoothness, _VignetteGeometry_FalloffFraction);
    #if UNITY_COLORSPACE_GAMMA
        // The band blends over gamma-encoded colors, so the factor is converted to gamma too
        f = LinearToSRGB(f);
    #endif
        return half4(VignetteColor, 1.0 - f);
    }
    ENDHLSL

    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline"}

        Pass
        {
            Name "VignetteGeometryOpaque"

            ZWrite On
            ZTest LEqual   // Must match the opaque pass compare direction to keep Adreno LRZ enabled
            Blend Off
            Cull Off
            ColorMask 0 1  // Rendering layers attachment, when the opaque pass binds one

            HLSLPROGRAM
            #pragma vertex VertOpaque
            #pragma fragment FragOpaque
            ENDHLSL
        }

        Pass
        {
            Name "VignetteGeometryTransparent"

            ZWrite Off
            ZTest LEqual
            Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha   // Alpha also reaches 1 at the opaque ring, so passthrough is covered without a seam
            Cull Off

            HLSLPROGRAM
            #pragma vertex VertTransparent
            #pragma fragment FragTransparent
            ENDHLSL
        }

        Pass
        {
            Name "VignetteGeometryOpaqueDeferred"

            ZWrite On
            ZTest LEqual   // Must match the GBuffer pass compare direction to keep Adreno LRZ enabled
            Blend Off
            Cull Off
            ColorMask 0 0
            ColorMask 0 1
            ColorMask 0 2
            ColorMask RGBA 3
            ColorMask R 4
            ColorMask 0 5
            ColorMask 0 6

            // Set by GeometryVignetteFeature
            Stencil
            {
                Ref [_StencilRef]
                WriteMask [_StencilWriteMask]
                Comp Always
                Pass Replace
            }

            HLSLPROGRAM
            #pragma vertex VertOpaque
            #pragma fragment FragOpaqueDeferred
            ENDHLSL
        }
    }
}
