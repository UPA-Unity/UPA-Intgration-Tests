using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal.Tests
{
    // UUM-159939: a temporal upscaler replaces the TAA pass, so the camera must not keep a TAA history texture,
    // but the upscaler must still be told when its history is invalid.
    class TemporalUpscalerHistoryTests
    {
        class TestTemporalUpscaler : AbstractUpscaler
        {
            internal const string k_Id = "unity.tests.temporal-upscaler";
            internal const string k_Name = "Test Temporal Upscaler";

            public override string upscalerId => k_Id;
            public override string name => k_Name;
            public override bool isTemporal => true;
            public override bool supportsSharpening => false;

            internal static readonly List<bool> s_ResetHistoryPerFrame = new List<bool>();

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                s_ResetHistoryPerFrame.Add(frameData.Get<UpscalingIO>().resetHistory);
            }
        }

        class OtherTestTemporalUpscaler : TestTemporalUpscaler
        {
            internal new const string k_Id = "unity.tests.other-temporal-upscaler";
            internal new const string k_Name = "Other Test Temporal Upscaler";

            public override string upscalerId => k_Id;
            public override string name => k_Name;
        }

        const int k_TargetSize = 64;
        const int k_FrameCount = 2;

        UniversalRendererData m_RendererData;
        UniversalRenderPipelineAsset m_PipelineAsset;
        RenderPipelineAsset m_PreviousQualityPipeline;
        bool m_PipelineOverridden;
        bool m_TestUpscalerRegistered;
        bool m_OtherTestUpscalerRegistered;
        GameObject m_CameraGO;
        Camera m_Camera;
        UniversalAdditionalCameraData m_CameraData;
        RenderTexture m_TargetTexture;

        [SetUp]
        public void SetUp()
        {
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset)
                Assert.Ignore("Requires URP to be the active render pipeline.");

            m_PreviousQualityPipeline = QualitySettings.renderPipeline;

            m_RendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            // Without post-process data the renderer skips post-processing, and with it the upscaler pass.
            m_RendererData.postProcessData = PostProcessData.GetDefaultPostProcessData();
            m_PipelineAsset = UniversalRenderPipelineAsset.Create(m_RendererData);

            m_TargetTexture = new RenderTexture(k_TargetSize, k_TargetSize, 24) { hideFlags = HideFlags.HideAndDontSave };
            m_CameraGO = new GameObject("TemporalUpscalerHistoryTestCamera") { hideFlags = HideFlags.HideAndDontSave };
            m_Camera = m_CameraGO.AddComponent<Camera>();
            m_Camera.targetTexture = m_TargetTexture;
            m_CameraData = m_CameraGO.AddComponent<UniversalAdditionalCameraData>();
            m_CameraData.renderPostProcessing = true;

            TestTemporalUpscaler.s_ResetHistoryPerFrame.Clear();
        }

        [TearDown]
        public void TearDown()
        {
            if (m_PipelineOverridden)
            {
                QualitySettings.renderPipeline = m_PreviousQualityPipeline;
                m_PipelineOverridden = false;
            }

            // The pipeline instantiates every registered upscaler, so unregister only after it is gone.
            if (m_TestUpscalerRegistered)
            {
                UpscalerRegistry.s_RegisteredUpscalers.Remove(TestTemporalUpscaler.k_Id);
                m_TestUpscalerRegistered = false;
            }
            if (m_OtherTestUpscalerRegistered)
            {
                UpscalerRegistry.s_RegisteredUpscalers.Remove(OtherTestTemporalUpscaler.k_Id);
                m_OtherTestUpscalerRegistered = false;
            }

            if (m_CameraGO != null)
                UnityEngine.Object.DestroyImmediate(m_CameraGO);
            if (m_TargetTexture != null)
            {
                m_TargetTexture.Release();
                UnityEngine.Object.DestroyImmediate(m_TargetTexture);
            }
            if (m_PipelineAsset != null)
                UnityEngine.Object.DestroyImmediate(m_PipelineAsset);
            if (m_RendererData != null)
                UnityEngine.Object.DestroyImmediate(m_RendererData);
        }

        void UseTestTemporalUpscaler()
        {
            UpscalerRegistry.Register<TestTemporalUpscaler>(TestTemporalUpscaler.k_Id, TestTemporalUpscaler.k_Name);
            m_TestUpscalerRegistered = true;

            var serializedAsset = new SerializedObject(m_PipelineAsset);
            var priority = serializedAsset.FindProperty("m_UpscalerPriority");
            priority.arraySize = 1;
            var entry = priority.GetArrayElementAtIndex(0);
            entry.FindPropertyRelative("upscalerId").stringValue = TestTemporalUpscaler.k_Id;
            entry.FindPropertyRelative("upscalerName").stringValue = TestTemporalUpscaler.k_Name;
            serializedAsset.ApplyModifiedPropertiesWithoutUndo();
        }

        void UsePipeline(ScalingMode scalingMode)
        {
            m_PipelineAsset.scalingMode = scalingMode;
            QualitySettings.renderPipeline = m_PipelineAsset;
            m_PipelineOverridden = true;
            Assert.AreSame(m_PipelineAsset, GraphicsSettings.currentRenderPipeline, "The test asset is not the active pipeline asset.");
        }

        TaaHistory RenderAndGetTAAHistory(ScalingMode scalingMode)
        {
            UsePipeline(scalingMode);

            for (int i = 0; i < k_FrameCount; ++i)
                m_Camera.Render();

            var taaHistory = m_CameraData.history.GetHistoryForRead<TaaHistory>();
            Assert.IsNotNull(taaHistory, "URP did not update the camera's TAA history.");
            return taaHistory;
        }

        static UniversalRenderPipeline currentPipeline => (UniversalRenderPipeline)RenderPipelineManager.currentPipeline;

        static string activeUpscalerName => currentPipeline.activeUpscalerName;

        [Test]
        public void TemporalUpscaler_DoesNotAllocateTAAHistory()
        {
            UseTestTemporalUpscaler();

            var taaHistory = RenderAndGetTAAHistory(ScalingMode.Upscaling);

            Assert.AreEqual(TestTemporalUpscaler.k_Name, activeUpscalerName);
            Assert.IsNull(taaHistory.GetAccumulationTexture(), "A temporal upscaler replaces TAA, so TAA history should not be allocated.");
        }

        // Guards the test above: the same camera setup without an upscaler does allocate TAA history, so a missing texture
        // is caused by the upscaler and not by TAA being unavailable.
        [Test]
        public void TemporalAntiAliasing_AllocatesTAAHistory()
        {
            m_CameraData.antialiasing = AntialiasingMode.TemporalAntiAliasing;

            var taaHistory = RenderAndGetTAAHistory(ScalingMode.None);

            Assert.IsEmpty(activeUpscalerName);
            Assert.IsNotNull(taaHistory.GetAccumulationTexture(), "TAA should allocate an accumulation texture.");
        }

        [Test]
        public void TemporalUpscaler_ResetsHistory_WhenResumingAfterFrameWithoutPostProcessing()
        {
            UseTestTemporalUpscaler();
            UsePipeline(ScalingMode.Upscaling);

            m_Camera.Render();
            m_Camera.Render();
            m_CameraData.renderPostProcessing = false;
            m_Camera.Render();
            m_CameraData.renderPostProcessing = true;
            m_Camera.Render();
            m_Camera.Render();

            CollectionAssert.AreEqual(new[] { true, false, true, false }, TestTemporalUpscaler.s_ResetHistoryPerFrame);
        }

        [Test]
        public void TemporalUpscaler_ResetsHistory_WhenColorFormatChanges()
        {
            UseTestTemporalUpscaler();
            UsePipeline(ScalingMode.Upscaling);

            m_Camera.Render();
            m_Camera.Render();
            m_TargetTexture.Release();
            m_TargetTexture.graphicsFormat = GraphicsFormat.R16G16B16A16_SFloat;
            m_TargetTexture.Create();
            m_Camera.Render();
            m_Camera.Render();

            CollectionAssert.AreEqual(new[] { true, false, true, false }, TestTemporalUpscaler.s_ResetHistoryPerFrame);
        }

        // Upscaler contexts are cached per camera and upscaler, so switching back resumes a context with stale history.
        [Test]
        public void TemporalUpscaler_ResetsHistory_WhenActiveUpscalerChanges()
        {
            UpscalerRegistry.Register<OtherTestTemporalUpscaler>(OtherTestTemporalUpscaler.k_Id, OtherTestTemporalUpscaler.k_Name);
            m_OtherTestUpscalerRegistered = true;
            UseTestTemporalUpscaler();
            UsePipeline(ScalingMode.Upscaling);

            m_Camera.Render();
            m_Camera.Render();
            Assert.IsTrue(currentPipeline.SetUpscaler(OtherTestTemporalUpscaler.k_Id));
            m_Camera.Render();
            m_Camera.Render();
            Assert.IsTrue(currentPipeline.SetUpscaler(TestTemporalUpscaler.k_Id));
            m_Camera.Render();
            m_Camera.Render();

            CollectionAssert.AreEqual(new[] { true, false, true, false, true, false }, TestTemporalUpscaler.s_ResetHistoryPerFrame);
        }
    }
}
