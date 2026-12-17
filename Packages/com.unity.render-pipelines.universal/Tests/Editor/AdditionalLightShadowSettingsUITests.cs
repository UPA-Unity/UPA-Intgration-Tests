using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal.Tests
{
    class AdditionalLightShadowSettingsUITests
    {
        readonly List<Object> m_CreatedObjects = new List<Object>();

        [TearDown]
        public void TearDown()
        {
            foreach (var createdObject in m_CreatedObjects)
                Object.DestroyImmediate(createdObject);
            m_CreatedObjects.Clear();
        }

        UniversalRendererData CreateRenderer(RenderingMode renderingMode)
        {
            var rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            rendererData.renderingMode = renderingMode;
            m_CreatedObjects.Add(rendererData);
            return rendererData;
        }

        ScriptableRendererData[] CreateRenderers(RenderingMode?[] renderingModes)
        {
            var rendererDataList = new ScriptableRendererData[renderingModes.Length];
            for (int i = 0; i < renderingModes.Length; ++i)
            {
                if (renderingModes[i].HasValue)
                    rendererDataList[i] = CreateRenderer(renderingModes[i].Value);
            }
            return rendererDataList;
        }

        UniversalRenderPipelineAsset CreateAsset(
            RenderingMode renderingMode, LightRenderingMode additionalLightsMode, int perObjectLimit)
        {
            var asset = UniversalRenderPipelineAsset.Create(CreateRenderer(renderingMode));
            asset.additionalLightsRenderingMode = additionalLightsMode;
            asset.maxAdditionalLightsCount = perObjectLimit;
            m_CreatedObjects.Add(asset);
            return asset;
        }

        static bool ApplyToAllTargets(SerializedObject serializedObject)
            => UniversalRenderPipelineAssetUI.AdditionalLightShadowsApplyToAllTargets(
                serializedObject.FindProperty("m_AdditionalLightsRenderingMode"),
                serializedObject.FindProperty("m_AdditionalLightsPerObjectLimit"),
                serializedObject.targetObjects);

        static TestCaseData Case(
            string name, LightRenderingMode mode, bool hasPerObjectLights, bool expected, params RenderingMode?[] renderers)
            => new TestCaseData(mode, hasPerObjectLights, renderers, expected).SetName(name);

        static IEnumerable<TestCaseData> RendererCases()
        {
            yield return Case("PerPixel_ForwardPlusWithoutPerObjectLights_Editable", LightRenderingMode.PerPixel, false, true, RenderingMode.ForwardPlus);
            yield return Case("PerVertex_DeferredPlusWithoutPerObjectLights_Editable", LightRenderingMode.PerVertex, false, true, RenderingMode.DeferredPlus);
            yield return Case("PerVertex_DeferredPlusAfterMissingRenderer_Editable", LightRenderingMode.PerVertex, true, true, null, RenderingMode.DeferredPlus);
            yield return Case("Disabled_ForwardPlus_NotEditable", LightRenderingMode.Disabled, true, false, RenderingMode.ForwardPlus);
        }

        [TestCaseSource(nameof(RendererCases))]
        public void ShadowSettings_AreEditable_OnlyWhenARendererCanRenderAdditionalLightShadows(
            LightRenderingMode additionalLightsMode, bool hasPerObjectLights, RenderingMode?[] renderingModes, bool expected)
        {
            var rendererDataList = CreateRenderers(renderingModes);

            bool editable = UniversalRenderPipelineAssetUI.AdditionalLightShadowsApply(
                additionalLightsMode, hasPerObjectLights, rendererDataList);

            Assert.AreEqual(expected, editable);
        }

        [TestCase(0, false)]
        [TestCase(1, true)]
        public void ShadowSettings_AreEditable_InForward_OnlyWithAPerObjectLimit(int perObjectLimit, bool expected)
        {
            var asset = CreateAsset(RenderingMode.Forward, LightRenderingMode.PerPixel, perObjectLimit);

            Assert.AreEqual(expected, ApplyToAllTargets(new SerializedObject(asset)));
        }

        [Test]
        public void ShadowSettings_AreNotEditable_WhenOneSelectedAssetCannotRenderAdditionalLightShadows()
        {
            var clusterAsset = CreateAsset(RenderingMode.ForwardPlus, LightRenderingMode.PerVertex, 4);
            var forwardAsset = CreateAsset(RenderingMode.Forward, LightRenderingMode.PerVertex, 4);

            Assert.IsFalse(ApplyToAllTargets(new SerializedObject(new Object[] { clusterAsset, forwardAsset })));
        }
    }
}
