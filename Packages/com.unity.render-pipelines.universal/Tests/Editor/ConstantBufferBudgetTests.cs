using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace UnityEditor.Rendering.Universal.Tests
{
    // Devices allow a maximum number of constant buffers bound per shader stage.
    // If a URP shader variant exceeds that budget it will fail to run,
    // this test compile the worst-case variant of the shader assumely most at risk (Lit) and fails if the budget is blown.
    class ConstantBufferBudgetTests
    {
        // Maximum number of constant buffers that can be bound per shader stage on the most
        // constrained Android mobile devices we support (see maxPerStageDescriptorUniformBuffers for Vulkan).
        const int k_MaxConstantBuffersPerStage = 12;

        const string k_LitShaderName = "Universal Render Pipeline/Lit";

        // Unity shader D3D compiler provides metadata at shader stage granularity, Vulkan doesn't.
        const ShaderCompilerPlatform k_CompilerPlatform = ShaderCompilerPlatform.D3D;

        // We use Standalone Win as a build target for simplicity, it should not affect the number of CBs used.
        const BuildTarget k_BuildTarget = BuildTarget.StandaloneWindows64;

        static readonly ShaderType[] k_Stages = { ShaderType.Vertex, ShaderType.Fragment };

        // Manually selecting keywords in order to try to maximize constant buffer budget.
        // This not perfect and might miss some costly variants,
        // but we lack a shader API to get the list of all keywords that can coexist,
        // and even then it would be too costly to compile all of the variants.
        // Also, we purposefully don't use any XR keyword (for i.e. STEREO_INSTANCING_ON), as it would increase the count of CB by 1
        // but XR devices have a higher max CB count around 15.
        static readonly string[] k_Keywords = {
            ShaderKeywordStrings.MainLightShadowCascades,
            ShaderKeywordStrings.AdditionalLightsPixel,
            ShaderKeywordStrings.LightLayers,
            ShaderKeywordStrings.ClusterLightLoop,
            ShaderKeywordStrings.ShadowsShadowMask,
            ShaderKeywordStrings.LIGHTMAP_ON,
            ShaderKeywordStrings.AdditionalLightShadows,
            ShaderKeywordStrings.SoftShadows,
            ShaderKeywordStrings.ShadowsPCSS,
            ShaderKeywordStrings.MainLightSoftShadowsKernelRadius,
            ShaderKeywordStrings.AdditionalLightSoftShadowsKernelRadius,
            ShaderKeywordStrings.ScreenSpaceReflection,
            ShaderKeywordStrings.ScreenSpaceOcclusion,
            ShaderKeywordStrings.DBufferMRT3,
            ShaderKeywordStrings.LightCookies,
            ShaderKeywordStrings.WriteRenderingLayers,
            ShaderKeywordStrings.DEBUG_DISPLAY,
            ShaderKeywordStrings._ALPHATEST_ON,
            ShaderKeywordStrings.ReflectionProbeBlending,
            ShaderKeywordStrings.ReflectionProbeAtlas,
            "DOTS_INSTANCING_ON", // engine keyword - 4 CBs
            "INSTANCING_ON" }; // engine keyword

        const string k_ForwardLitPassName = "ForwardLit";
        const string k_DotsInstancingKeyword = "DOTS_INSTANCING_ON";
        const string k_InstancingKeyword = "INSTANCING_ON";

        // No instancing (SRP Batcher), DOTS instancing and GPU instancing bind different constant buffers.
        static readonly string[] k_InstancingKeywords = { null, k_DotsInstancingKeyword, k_InstancingKeyword };

        // Upper limits on the constant buffers that ForwardLit binds: each one takes a binding slot per stage on every platform, so put new data in an existing one.
        // Set to today's counts: lower one when a change removes a constant buffer, raise one only with a reason in the PR.
        enum MaxConstantBuffers
        {
            // Distinct constant buffers over every variant that LitShaderVariantsStayWithinMaxConstantBuffers compiles on D3D.
            AllVariantsD3D = 14,

            // The heaviest variant: the fragment stage on D3D and Metal, the whole program on Vulkan and OpenGL.
            HeaviestD3D = 10,
            HeaviestMetal = 10,
            HeaviestVulkanAndroid = 11,
            HeaviestOpenGLES3Android = 10,
            HeaviestWebGL = 13,
            HeaviestOpenGLCore = 14,
        }

        // The keywords of ForwardLit's heaviest variant without XR, which binds the most constant buffers with DOTS instancing.
        static readonly string[] k_HeaviestKeywords = {
            ShaderKeywordStrings.MainLightShadows,
            ShaderKeywordStrings.AdditionalLightsPixel,
            ShaderKeywordStrings.AdditionalLightShadows,
            ShaderKeywordStrings.ClusterLightLoop,
            ShaderKeywordStrings.LightCookies,
            ShaderKeywordStrings.SoftShadows,
            ShaderKeywordStrings.ShadowsPCSS,
            ShaderKeywordStrings.ProbeVolumeL1,
            ShaderKeywordStrings.ReflectionProbeBlending,
            ShaderKeywordStrings.ReflectionProbeBoxProjection,
            ShaderKeywordStrings.ReflectionProbeAtlas,
            ShaderKeywordStrings.ReflectionProbeRotation };

        // OpenGL ES 3.0 and WebGL 2 guarantee 12 uniform blocks per stage; $Globals holds the loose uniforms, it is not a block.
        const int k_MaxUniformBlocksPerStageGLES = 12;
        const string k_GlobalsConstantBuffer = "$Globals";

        [Test]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void LitShaderWorstCaseVariantStaysWithinConstantBufferBudget()
        {
            Shader shader = Shader.Find(k_LitShaderName);
            Assert.IsNotNull(shader, $"Could not find shader '{k_LitShaderName}'.");

            ShaderData shaderData = ShaderUtil.GetShaderData(shader);
            Assert.IsNotNull(shaderData, $"Could not get ShaderData for '{k_LitShaderName}'.");

            TestContext.WriteLine($"Keywords enabled for every variant ({k_Keywords.Length}): {FormatKeywords(k_Keywords)}");

            var budgetViolations = new List<string>();
            int worstCount = 0;

            for (int subshaderIndex = 0; subshaderIndex < shaderData.SerializedSubshaderCount; ++subshaderIndex)
            {
                ShaderData.Subshader subshader = shaderData.GetSerializedSubshader(subshaderIndex);

                for (int passIndex = 0; passIndex < subshader.PassCount; ++passIndex)
                {
                    ShaderData.Pass pass = subshader.GetPass(passIndex);

                    foreach (var stage in k_Stages)
                    {
                        if (!pass.HasShaderStage(stage))
                            continue;

                        ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, k_Keywords, k_CompilerPlatform, k_BuildTarget);

                        string location = $"subshader {subshaderIndex}, pass {passIndex} ('{pass.Name}'), {stage} stage";

                        if (!info.Success)
                        {
                            budgetViolations.Add($"{location}: compilation failed:\n{FormatMessages(info.Messages)}");
                            continue;
                        }

                        int count = info.ConstantBuffers.Length;
                        worstCount = Mathf.Max(worstCount, count);

                        TestContext.WriteLine(
                            $"{location}: {count} constant buffers\n" +
                            $"  Constant buffers:\n{FormatConstantBuffers(info.ConstantBuffers)}");

                        if (count > k_MaxConstantBuffersPerStage)
                        {
                            budgetViolations.Add(
                                $"{location}: {count} constant buffers (budget is {k_MaxConstantBuffersPerStage}):\n" +
                                FormatConstantBuffers(info.ConstantBuffers));
                        }
                    }
                }
            }

            TestContext.WriteLine(
                $"Worst-case constant buffer count for '{k_LitShaderName}' was {worstCount} " +
                $"(budget is {k_MaxConstantBuffersPerStage}).");

            Assert.IsEmpty(budgetViolations,
                $"'{k_LitShaderName}' exceeds the {k_MaxConstantBuffersPerStage} constant buffers/stage budget:\n" +
                string.Join("\n\n", budgetViolations));
        }

        // Compiles each ForwardLit keyword alone and with each instancing keyword, then the heaviest variants, on D3D.
        [Test]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void LitShaderVariantsStayWithinMaxConstantBuffers()
        {
            ShaderData.Pass pass = FindForwardLitPass(out Shader shader, out PassIdentifier passId);
            IgnoreIfDeclaredAsDynamicBranches(shader, passId);
            var errors = new List<string>();
            var passKeywords = new HashSet<string>();
            var firstVariantBinding = new Dictionary<string, string>();

            foreach (var stage in k_Stages)
            {
                foreach (LocalKeyword keyword in ShaderUtil.GetPassKeywords(shader, passId, stage))
                {
                    // The engine sets the builtin keywords for XR, whose devices allow more constant buffers.
                    if (keyword.type == ShaderKeywordType.BuiltinDefault)
                        continue;

                    passKeywords.Add(keyword.name);
                    if (keyword.name == k_DotsInstancingKeyword || keyword.name == k_InstancingKeyword)
                        continue;

                    foreach (string instancingKeyword in k_InstancingKeywords)
                        AddConstantBuffers(pass, stage, WithInstancing(new[] { keyword.name }, instancingKeyword), firstVariantBinding, errors);
                }

                foreach (string instancingKeyword in k_InstancingKeywords)
                    AddConstantBuffers(pass, stage, WithInstancing(k_HeaviestKeywords, instancingKeyword), firstVariantBinding, errors);
            }

            foreach (string keyword in WithInstancing(k_HeaviestKeywords, k_DotsInstancingKeyword))
            {
                if (!passKeywords.Contains(keyword))
                    errors.Add($"{k_ForwardLitPassName} has no {keyword} keyword any more: update the keyword lists of this test.");
            }

            if (!passKeywords.Contains(k_InstancingKeyword))
                errors.Add($"{k_ForwardLitPassName} has no {k_InstancingKeyword} keyword any more: update the keyword lists of this test.");

            Assert.IsEmpty(errors, $"'{k_LitShaderName}' {k_ForwardLitPassName} pass:\n" + string.Join("\n", errors));

            var boundBuffers = new StringBuilder();
            foreach (var bufferAndVariant in firstVariantBinding)
                boundBuffers.AppendLine($"  {bufferAndVariant.Key}, first bound by the {bufferAndVariant.Value}");

            int count = firstVariantBinding.Count;
            const int maxCount = (int)MaxConstantBuffers.AllVariantsD3D;
            TestContext.WriteLine($"{count} distinct constant buffers, {maxCount} allowed:\n{boundBuffers}");
            Assert.LessOrEqual(count, maxCount,
                $"Maximum constant buffer count exceeded: {count} distinct constant buffers, {nameof(MaxConstantBuffers)}.{nameof(MaxConstantBuffers.AllVariantsD3D)} allows {maxCount}. Put the new data in an existing constant buffer, or raise the max with a reason.");
        }

        // Ints, not enum arguments: members share values, so a test name could show another member's name.
        [TestCase(ShaderCompilerPlatform.D3D, BuildTarget.StandaloneWindows64, (int)MaxConstantBuffers.HeaviestD3D)]
        [TestCase(ShaderCompilerPlatform.Metal, BuildTarget.iOS, (int)MaxConstantBuffers.HeaviestMetal)]
        [TestCase(ShaderCompilerPlatform.Vulkan, BuildTarget.Android, (int)MaxConstantBuffers.HeaviestVulkanAndroid)]
        [TestCase(ShaderCompilerPlatform.GLES3x, BuildTarget.Android, (int)MaxConstantBuffers.HeaviestOpenGLES3Android)]
        [TestCase(ShaderCompilerPlatform.GLES3x, BuildTarget.WebGL, (int)MaxConstantBuffers.HeaviestWebGL)]
        [TestCase(ShaderCompilerPlatform.OpenGLCore, BuildTarget.StandaloneWindows64, (int)MaxConstantBuffers.HeaviestOpenGLCore)]
        [UnityPlatform(RuntimePlatform.WindowsEditor)]
        public void LitShaderHeaviestVariantStaysWithinMaxConstantBuffers(ShaderCompilerPlatform compilerPlatform, BuildTarget buildTarget, int maxCount)
        {
            // D3D and Metal report each stage, Vulkan and OpenGL the whole program with the vertex stage.
            bool reportsProgram = compilerPlatform == ShaderCompilerPlatform.Vulkan || compilerPlatform == ShaderCompilerPlatform.GLES3x || compilerPlatform == ShaderCompilerPlatform.OpenGLCore;
            ShaderType stage = reportsProgram ? ShaderType.Vertex : ShaderType.Fragment;

            ShaderData.Pass pass = FindForwardLitPass(out Shader shader, out PassIdentifier passId);
            IgnoreIfDeclaredAsDynamicBranches(shader, passId);
            string[] keywords = WithInstancing(k_HeaviestKeywords, k_DotsInstancingKeyword);
            ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, keywords, compilerPlatform, buildTarget);
            Assert.IsTrue(info.Success, $"Compilation failed with {FormatKeywords(keywords)}:\n{FormatMessages(info.Messages)}");

            int count = info.ConstantBuffers.Length;
            TestContext.WriteLine($"{(reportsProgram ? "Program" : stage.ToString())}: {count} constant buffers, {maxCount} allowed:\n{FormatConstantBuffers(info.ConstantBuffers)}");

            if (compilerPlatform == ShaderCompilerPlatform.GLES3x)
            {
                // A stage binds at most the uniform blocks of its program.
                int uniformBlocks = 0;
                foreach (var constantBuffer in info.ConstantBuffers)
                {
                    if (constantBuffer.Name != k_GlobalsConstantBuffer)
                        ++uniformBlocks;
                }

                TestContext.WriteLine($"{uniformBlocks} uniform blocks, {k_MaxUniformBlocksPerStageGLES} guaranteed per stage.");
                Assert.LessOrEqual(uniformBlocks, k_MaxUniformBlocksPerStageGLES,
                    $"Maximum uniform block count exceeded: {uniformBlocks} uniform blocks, OpenGL ES 3.0 and WebGL 2 guarantee {k_MaxUniformBlocksPerStageGLES} per stage.");
            }

            Assert.LessOrEqual(count, maxCount,
                $"Maximum constant buffer count exceeded: {count} constant buffers, {nameof(MaxConstantBuffers)} allows {maxCount} for this compiler. Put the new data in an existing constant buffer, or raise the max with a reason.");
        }

        static ShaderData.Pass FindForwardLitPass(out Shader shader, out PassIdentifier passId)
        {
            shader = Shader.Find(k_LitShaderName);
            Assert.IsNotNull(shader, $"Could not find shader '{k_LitShaderName}'.");
            ShaderData shaderData = ShaderUtil.GetShaderData(shader);

            for (int subshaderIndex = 0; subshaderIndex < shaderData.SerializedSubshaderCount; ++subshaderIndex)
            {
                ShaderData.Subshader subshader = shaderData.GetSerializedSubshader(subshaderIndex);
                for (int passIndex = 0; passIndex < subshader.PassCount; ++passIndex)
                {
                    ShaderData.Pass pass = subshader.GetPass(passIndex);
                    if (pass.Name == k_ForwardLitPassName)
                    {
                        passId = new PassIdentifier((uint)subshaderIndex, (uint)passIndex);
                        return pass;
                    }
                }
            }

            passId = default;
            Assert.Fail($"'{k_LitShaderName}' has no {k_ForwardLitPassName} pass.");
            return null;
        }

        // Dynamic branches (Shader Build Settings) add a constant buffer that the maximums leave out.
        static void IgnoreIfDeclaredAsDynamicBranches(Shader shader, PassIdentifier passId)
        {
            var dynamicKeywords = new HashSet<string>();
            foreach (var stage in k_Stages)
            {
                foreach (LocalKeyword keyword in ShaderUtil.GetPassKeywords(shader, passId, stage))
                {
                    if (keyword.isDynamic && System.Array.IndexOf(k_HeaviestKeywords, keyword.name) >= 0)
                        dynamicKeywords.Add(keyword.name);
                }
            }

            if (dynamicKeywords.Count > 0)
                Assert.Ignore($"This project declares {string.Join(", ", dynamicKeywords)} as dynamic branches, which adds the engine's UnityDynamicKeywords constant buffer.");
        }

        static string[] WithInstancing(string[] keywords, string instancingKeyword)
        {
            if (instancingKeyword == null)
                return keywords;

            var result = new string[keywords.Length + 1];
            keywords.CopyTo(result, 0);
            result[keywords.Length] = instancingKeyword;
            return result;
        }

        static void AddConstantBuffers(ShaderData.Pass pass, ShaderType stage, string[] keywords, Dictionary<string, string> firstVariantBinding, List<string> errors)
        {
            ShaderData.VariantCompileInfo info = pass.CompileVariant(stage, keywords, k_CompilerPlatform, k_BuildTarget);
            if (!info.Success)
            {
                errors.Add($"{stage} stage with {FormatKeywords(keywords)}: compilation failed:\n{FormatMessages(info.Messages)}");
                return;
            }

            foreach (var constantBuffer in info.ConstantBuffers)
            {
                if (!firstVariantBinding.ContainsKey(constantBuffer.Name))
                    firstVariantBinding.Add(constantBuffer.Name, $"{stage} stage with {FormatKeywords(keywords)}");
            }
        }

        static string FormatKeywords(string[] keywords)
        {
            return keywords.Length == 0 ? "<none>" : string.Join(", ", keywords);
        }

        static string FormatConstantBuffers(ShaderData.ConstantBufferInfo[] constantBuffers)
        {
            var builder = new StringBuilder();

            foreach (var constantBuffer in constantBuffers)
                builder.AppendLine($"  {constantBuffer.Name} ({constantBuffer.Size} bytes)");

            return builder.ToString();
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
