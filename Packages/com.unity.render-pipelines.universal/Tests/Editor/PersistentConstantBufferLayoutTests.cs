using System.Collections.Generic;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace UnityEditor.Rendering.Universal.Tests
{
    // URP decides in C# whether it fills its light data into persistent constant buffers (RenderingUtils.usePersistentConstantBuffer),
    // and the shaders pick the matching layout with URP_PERSISTENT_CONSTANT_BUFFERS_ACTIVE (GlobalShaderVariables.hlsl).
    // If the two disagree on a platform, URP uploads one layout while the shaders read another.
    // This test compiles Lit for each kind of platform and checks that its light cookie layout is the one
    // RenderingUtils.UsesPersistentConstantBuffer picks for that platform.
    class PersistentConstantBufferLayoutTests
    {
        const string k_LitShaderName = "Universal Render Pipeline/Lit";
        const string k_ForwardLitPassName = "ForwardLit";

        // The persistent layout stores the light types in the LightCookies constant buffer as float4 (yzw are padding).
        // The field-wise GLES3 layout declares them as float.
        const string k_LightCookiesBuffer = "LightCookies";
        const string k_LightTypesField = "_AdditionalLightsLightTypes";

        static readonly string[] k_Keywords = { ShaderKeywordStrings.AdditionalLightsPixel, ShaderKeywordStrings.LightCookies };

        // GLES links both stages into one program, whose parameters can be reported with either stage: check both.
        static readonly ShaderType[] k_Stages = { ShaderType.Vertex, ShaderType.Fragment };

        [TestCase(ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL, GraphicsDeviceType.OpenGLES3)]
        [TestCase(ShaderCompilerPlatform.GLES3x, BuildTarget.Android, GraphicsDeviceType.OpenGLES3)]
        [TestCase(ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, GraphicsDeviceType.Direct3D11)]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void LightCookieLayoutMatchesRenderingUtils(ShaderCompilerPlatform compilerPlatform, BuildTarget buildTarget, GraphicsDeviceType deviceType)
        {
            bool expectPersistent = RenderingUtils.UsesPersistentConstantBuffer(deviceType, buildTarget == BuildTarget.WebGL);

            Shader shader = Shader.Find(k_LitShaderName);
            Assert.IsNotNull(shader, $"Could not find shader '{k_LitShaderName}'.");

            ShaderData.Pass pass = FindPass(ShaderUtil.GetShaderData(shader), k_ForwardLitPassName);
            Assert.IsNotNull(pass, $"Could not find pass '{k_ForwardLitPassName}' in '{k_LitShaderName}'.");

            bool foundField = false;
            bool persistentLayout = false;
            var reflected = new StringBuilder();
            foreach (var stage in k_Stages)
            {
                if (!pass.HasShaderStage(stage))
                    continue;

                ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, k_Keywords, compilerPlatform, buildTarget);
                Assert.IsTrue(info.Success, $"Compiling the {stage} stage of '{k_ForwardLitPassName}' for {compilerPlatform} ({buildTarget}) failed:\n{FormatMessages(info.Messages)}");

                foreach (var constantBuffer in info.ConstantBuffers)
                {
                    reflected.Append($"  {stage} {constantBuffer.Name}:");
                    foreach (var field in constantBuffer.Fields)
                    {
                        reflected.Append($" {field.Name}");
                        if (!field.Name.StartsWith(k_LightTypesField))
                            continue;

                        foundField = true;
                        persistentLayout |= constantBuffer.Name == k_LightCookiesBuffer && field.Columns == 4;
                    }
                    reflected.AppendLine();
                }
            }

            // The field-wise layout can be loose uniforms, which the reflection may not report: only the persistent layout must be found.
            if (expectPersistent)
                Assert.IsTrue(foundField, $"{k_LightTypesField} not found when compiling for {compilerPlatform} ({buildTarget}). Constant buffers:\n{reflected}");

            Assert.AreEqual(expectPersistent, persistentLayout,
                $"For {compilerPlatform} ({buildTarget}), RenderingUtils.usePersistentConstantBuffer is {expectPersistent}, " +
                $"but the shaders use the {(persistentLayout ? "persistent" : "field-wise")} light cookie layout. " +
                $"Check URP_PERSISTENT_CONSTANT_BUFFERS_ACTIVE in GlobalShaderVariables.hlsl. Constant buffers:\n{reflected}");
        }

        const string k_GlobalShaderVariablesBuffer = "GlobalShaderVariables";
        const string k_ProbeVolumesBuffer = "ShaderVariablesProbeVolumes";

        static readonly string[] k_ProbeVolumeKeywords = { ShaderKeywordStrings.ProbeVolumeL1 };

        // The shaders must declare GlobalShaderVariables, probe volume members included, exactly where C# fills it.
        [TestCase(ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, GraphicsDeviceType.Direct3D11)]
        [TestCase(ShaderCompilerPlatform.GLES3x, BuildTarget.Android, GraphicsDeviceType.OpenGLES3)]
        [TestCase(ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL, GraphicsDeviceType.OpenGLES3)]
        [TestCase(ShaderCompilerPlatform.OpenGLCore, BuildTarget.StandaloneWindows64, GraphicsDeviceType.OpenGLCore)]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void GlobalConstantBufferMatchesIsGlobalConstantBufferSupported(ShaderCompilerPlatform compilerPlatform,
            BuildTarget buildTarget, GraphicsDeviceType deviceType)
        {
            bool usePersistent = RenderingUtils.UsesPersistentConstantBuffer(deviceType, buildTarget == BuildTarget.WebGL);
            bool supported = UniversalRenderPipeline.IsGlobalConstantBufferSupported(deviceType, usePersistent);

            Shader shader = Shader.Find(k_LitShaderName);
            Assert.IsNotNull(shader, $"Could not find shader '{k_LitShaderName}'.");

            ShaderData.Pass pass = FindPass(ShaderUtil.GetShaderData(shader), k_ForwardLitPassName);
            Assert.IsNotNull(pass, $"Could not find pass '{k_ForwardLitPassName}' in '{k_LitShaderName}'.");

            var probeVolumeMembers = new HashSet<string>();
            foreach (var field in typeof(GlobalShaderVariablesProbeVolumes).GetFields())
                probeVolumeMembers.Add(field.Name);

            bool globalBufferDeclared = false;
            bool probeVolumesInGlobalBuffer = false;
            bool probeVolumesBufferDeclared = false;
            var reflected = new StringBuilder();
            foreach (var stage in k_Stages)
            {
                if (!pass.HasShaderStage(stage))
                    continue;

                ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, k_ProbeVolumeKeywords, compilerPlatform, buildTarget);
                Assert.IsTrue(info.Success, $"Compiling the {stage} stage of '{k_ForwardLitPassName}' for {compilerPlatform} ({buildTarget}) failed:\n{FormatMessages(info.Messages)}");

                foreach (var constantBuffer in info.ConstantBuffers)
                {
                    reflected.Append($"  {stage} {constantBuffer.Name}:");
                    globalBufferDeclared |= constantBuffer.Name == k_GlobalShaderVariablesBuffer;
                    probeVolumesBufferDeclared |= constantBuffer.Name == k_ProbeVolumesBuffer;
                    foreach (var field in constantBuffer.Fields)
                    {
                        reflected.Append($" {field.Name}");
                        probeVolumesInGlobalBuffer |= constantBuffer.Name == k_GlobalShaderVariablesBuffer && probeVolumeMembers.Contains(field.Name);
                    }
                    reflected.AppendLine();
                }
            }

            Assert.AreEqual(supported, globalBufferDeclared,
                $"For {compilerPlatform} ({buildTarget}), IsGlobalConstantBufferSupported is {supported}, but the shaders " +
                $"{(globalBufferDeclared ? "declare" : "don't declare")} {k_GlobalShaderVariablesBuffer}. " +
                $"Check URP_GLOBAL_CONSTANT_BUFFER_ACTIVE in GlobalShaderVariables.hlsl. Constant buffers:\n{reflected}");
            Assert.AreEqual(supported, probeVolumesInGlobalBuffer,
                $"For {compilerPlatform} ({buildTarget}), the probe volume members should be in " +
                $"{(supported ? k_GlobalShaderVariablesBuffer : k_ProbeVolumesBuffer)}. Constant buffers:\n{reflected}");
            Assert.AreEqual(!supported, probeVolumesBufferDeclared,
                $"For {compilerPlatform} ({buildTarget}), Core's {k_ProbeVolumesBuffer} should " +
                $"{(supported ? "not " : "")}be declared. Constant buffers:\n{reflected}");
        }

        static ShaderData.Pass FindPass(ShaderData shaderData, string passName)
        {
            for (int subshaderIndex = 0; subshaderIndex < shaderData.SerializedSubshaderCount; ++subshaderIndex)
            {
                ShaderData.Subshader subshader = shaderData.GetSerializedSubshader(subshaderIndex);
                for (int passIndex = 0; passIndex < subshader.PassCount; ++passIndex)
                {
                    ShaderData.Pass pass = subshader.GetPass(passIndex);
                    if (pass.Name == passName)
                        return pass;
                }
            }
            return null;
        }

        static string FormatMessages(ShaderMessage[] messages)
        {
            var builder = new StringBuilder();
            foreach (var message in messages)
                builder.AppendLine($"  {message.message}");
            return builder.ToString();
        }
    }
}
