using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal.Tests
{
    class ProbeVolumeHelpURLTests
    {
        RenderPipelineAsset m_PrevDefault;
        RenderPipelineAsset m_PrevQuality;
        UniversalRendererData m_RendererData;
        UniversalRenderPipelineAsset m_Asset;

        [SetUp]
        public void SetUp()
        {
            m_PrevDefault = GraphicsSettings.defaultRenderPipeline;
            m_PrevQuality = QualitySettings.renderPipeline;
            m_RendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            m_Asset = UniversalRenderPipelineAsset.Create(m_RendererData);
            GraphicsSettings.defaultRenderPipeline = m_Asset;
            QualitySettings.renderPipeline = m_Asset;
        }

        [TearDown]
        public void TearDown()
        {
            GraphicsSettings.defaultRenderPipeline = m_PrevDefault;
            QualitySettings.renderPipeline = m_PrevQuality;
            Object.DestroyImmediate(m_Asset);
            Object.DestroyImmediate(m_RendererData);
        }

        [TestCase(typeof(ProbeVolume), "probevolumes-inspector-reference")]
        [TestCase(typeof(ProbeAdjustmentVolume), "probevolumes-adjustment-volume-component-reference")]
        [TestCase(typeof(ProbeVolumeBakingSet), "probevolumes-usebakingsets")]
        public void ProbeVolumeHelpURL_WithURPActive_PointsToURPPageInManual(System.Type type, string pageName)
        {
            Assert.IsTrue(DocumentationUtils.TryGetHelpURL(type, out var url));

            StringAssert.DoesNotContain("high-definition", url);
            StringAssert.EndsWith($"/Manual/urp/{pageName}.html", url);
        }
    }
}
