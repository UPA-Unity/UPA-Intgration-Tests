using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UnityEditor.Rendering.Universal.Tests
{
    // Custom shaders outside this package still call the older MainLightShadow overloads.
    class MainLightShadowBackCompatTests
    {
        const string k_ShaderTemplate = @"Shader ""Hidden/URPTests/MainLightShadowBackCompat""
{
    SubShader
    {
        Tags { ""RenderPipeline"" = ""UniversalPipeline"" }
        Pass
        {
            Tags { ""LightMode"" = ""UniversalForward"" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include ""Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl""

            float4 vert(float4 positionOS : POSITION) : SV_POSITION
            {
                return TransformObjectToHClip(positionOS.xyz);
            }

            half4 frag(float4 positionCS : SV_POSITION) : SV_Target
            {
                float3 positionWS = positionCS.xyz;
                float4 shadowCoord = TransformWorldToShadowCoord(positionWS, false);
                half4 shadowMask = half4(1.0, 1.0, 1.0, 1.0);
                half4 occlusionProbeChannels = half4(0.0, 0.0, 0.0, 0.0);
                return MAIN_LIGHT_SHADOW_CALL;
            }
            ENDHLSL
        }
    }
}";

        static readonly string[] k_Calls =
        {
            "MainLightShadow(shadowCoord, positionWS, shadowMask, occlusionProbeChannels)",
            "MainLightShadow(shadowCoord, positionWS, shadowMask, occlusionProbeChannels, true, false, positionCS.xy)",
            "MainLightShadow(shadowCoord, positionWS, shadowMask, occlusionProbeChannels, true, false, GetMainLightCascadeIndex(positionWS), positionCS.xy, true)",
        };

        [TestCaseSource(nameof(k_Calls))]
        public void ShaderCallingDeprecatedMainLightShadowOverload_Compiles(string call)
        {
            var shader = ShaderUtil.CreateShaderAsset(k_ShaderTemplate.Replace("MAIN_LIGHT_SHADOW_CALL", call), false);
            var material = new Material(shader);
            try
            {
                ShaderUtil.CompilePass(material, 0, true);
                var errors = ShaderUtil.GetShaderMessages(shader)
                    .Where(m => m.severity == ShaderCompilerMessageSeverity.Error)
                    .Select(m => $"{m.message} ({m.file}:{m.line})");
                Assert.IsEmpty(errors, $"A shader calling {call} does not compile.");
            }
            finally
            {
                Object.DestroyImmediate(material);
                Object.DestroyImmediate(shader);
            }
        }
    }
}
