using System;
using System.Text.RegularExpressions;
using NUnit.Framework;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace UnityEngine.Rendering.Tests
{
    [ExecuteAlways]
    class NestedRenderOnWillRenderObject : MonoBehaviour
    {
        internal Camera nestedCamera;
        internal bool armed;

        void OnWillRenderObject()
        {
            if (!armed)
                return;

            armed = false;
            nestedCamera.Render();
        }
    }

    [TestFixture(typeof(UniversalRendererData))]
    [TestFixture(typeof(Renderer2DData))]
    class OverlayCameraSetupExceptionTests
    {
        readonly Type m_RendererDataType;
        ScriptableRendererData m_RendererData;
        UniversalRenderPipelineAsset m_PipelineAsset;
        RenderPipelineAsset m_PreviousQualityPipeline;
        bool m_PipelineOverridden;
        GameObject m_BaseGO;
        GameObject m_OverlayGO;
        Camera m_BaseCamera;
        Camera m_OverlayCamera;
        RenderTexture m_Target;
        GameObject m_NestedGO;
        GameObject m_VisibleGO;
        RenderTexture m_NestedTarget;
        NestedRenderOnWillRenderObject m_NestedRenderer;
        bool m_ArmNestedRender;
        bool m_Throw;
        int m_OverlayEndCount;

        public OverlayCameraSetupExceptionTests(Type rendererDataType)
        {
            m_RendererDataType = rendererDataType;
        }

        [SetUp]
        public void SetUp()
        {
            m_PreviousQualityPipeline = QualitySettings.renderPipeline;

            m_RendererData = (ScriptableRendererData)ScriptableObject.CreateInstance(m_RendererDataType);
            m_PipelineAsset = UniversalRenderPipelineAsset.Create(m_RendererData);
            QualitySettings.renderPipeline = m_PipelineAsset;
            m_PipelineOverridden = true;

            m_Target = new RenderTexture(64, 64, 24) { hideFlags = HideFlags.HideAndDontSave };
            m_Target.Create();

            m_BaseGO = new GameObject("BaseCamera") { hideFlags = HideFlags.HideAndDontSave };
            m_BaseCamera = m_BaseGO.AddComponent<Camera>();
            m_BaseCamera.targetTexture = m_Target;

            m_OverlayGO = new GameObject("OverlayCamera") { hideFlags = HideFlags.HideAndDontSave };
            m_OverlayCamera = m_OverlayGO.AddComponent<Camera>();
            m_OverlayCamera.GetUniversalAdditionalCameraData().renderType = CameraRenderType.Overlay;

            m_BaseCamera.GetUniversalAdditionalCameraData().cameraStack.Add(m_OverlayCamera);

            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
        }

        [TearDown]
        public void TearDown()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;

            if (m_PipelineOverridden && m_PipelineAsset != null)
                m_PipelineAsset.scriptableRenderer?.frameData.Dispose();

            if (m_PipelineOverridden)
            {
                QualitySettings.renderPipeline = m_PreviousQualityPipeline;
                m_PipelineOverridden = false;
            }

            if (m_BaseCamera != null)
                m_BaseCamera.targetTexture = null;
            if (m_BaseGO != null)
                UnityEngine.Object.DestroyImmediate(m_BaseGO);
            if (m_OverlayGO != null)
                UnityEngine.Object.DestroyImmediate(m_OverlayGO);
            if (m_VisibleGO != null)
                UnityEngine.Object.DestroyImmediate(m_VisibleGO);
            if (m_NestedGO != null)
            {
                m_NestedGO.GetComponent<Camera>().targetTexture = null;
                UnityEngine.Object.DestroyImmediate(m_NestedGO);
            }
            if (m_NestedTarget != null)
            {
                m_NestedTarget.Release();
                UnityEngine.Object.DestroyImmediate(m_NestedTarget);
            }
            if (m_Target != null)
            {
                m_Target.Release();
                UnityEngine.Object.DestroyImmediate(m_Target);
            }
            if (m_PipelineAsset != null)
                UnityEngine.Object.DestroyImmediate(m_PipelineAsset);
            if (m_RendererData != null)
                UnityEngine.Object.DestroyImmediate(m_RendererData);
        }

        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (m_Throw && camera == m_OverlayCamera)
                throw new InvalidOperationException("Exception thrown by the test in beginCameraRendering.");

            if (m_NestedRenderer != null && camera == m_BaseCamera)
            {
                m_NestedRenderer.armed = m_ArmNestedRender;
                m_ArmNestedRender = false;
            }
        }

        void OnEndCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == m_OverlayCamera)
                ++m_OverlayEndCount;
        }

        // UUM-159282
        [Test]
        public void ExceptionInOverlayBeginCameraRendering_DoesNotBreakLaterFrames()
        {
            m_Throw = true;

            LogAssert.Expect(LogType.Exception, new Regex("Exception thrown by the test in beginCameraRendering"));
            m_BaseCamera.Render();

            Assert.IsFalse(m_PipelineAsset.scriptableRenderer.frameData.Contains<UniversalCameraData>(),
                "Camera data should not be left in the renderer's frame data after the exception.");

            m_Throw = false;
            m_OverlayEndCount = 0;
            for (int i = 0; i < 2; ++i)
            {
                m_BaseCamera.Render();
                Assert.IsFalse(m_PipelineAsset.scriptableRenderer.frameData.Contains<UniversalCameraData>(),
                    $"Camera data left in frame data after frame {i + 1}.");
            }

            LogAssert.NoUnexpectedReceived();
            Assert.AreEqual(2, m_OverlayEndCount, "The overlay camera should finish rendering on every later frame.");
        }

        [Test]
        public void NestedRenderWithSameRendererFails_DoesNotBreakOuterCamera()
        {
            m_NestedTarget = new RenderTexture(64, 64, 24) { hideFlags = HideFlags.HideAndDontSave };
            m_NestedTarget.Create();
            m_NestedGO = new GameObject("NestedCamera") { hideFlags = HideFlags.HideAndDontSave };
            var nestedCamera = m_NestedGO.AddComponent<Camera>();
            nestedCamera.targetTexture = m_NestedTarget;

            m_VisibleGO = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m_VisibleGO.hideFlags = HideFlags.HideAndDontSave;
            m_VisibleGO.transform.position = new Vector3(0, 0, 5);
            m_NestedRenderer = m_VisibleGO.AddComponent<NestedRenderOnWillRenderObject>();
            m_NestedRenderer.nestedCamera = nestedCamera;

            m_ArmNestedRender = true;
            m_OverlayEndCount = 0;
            LogAssert.Expect(LogType.Exception, new Regex("UniversalCameraData has already been created"));
            m_BaseCamera.Render();

            Assert.IsFalse(m_NestedRenderer.armed, "The nested render should have been attempted while the base camera was culling.");
            Assert.AreEqual(1, m_OverlayEndCount, "The outer camera stack should finish rendering when the nested render fails.");
            Assert.IsFalse(m_PipelineAsset.scriptableRenderer.frameData.Contains<UniversalCameraData>(),
                "Camera data should not be left in the renderer's frame data.");

            m_BaseCamera.Render();
            LogAssert.NoUnexpectedReceived();
            Assert.AreEqual(2, m_OverlayEndCount, "The overlay camera should finish rendering on the next frame.");
        }
    }
}
