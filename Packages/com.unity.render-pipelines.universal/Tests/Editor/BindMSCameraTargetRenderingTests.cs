using NUnit.Framework;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal.Tests
{
    // UUM-166267: a camera rendering into an MSAA target texture with bindTextureMS drew nothing on Direct3D.
    class BindMSCameraTargetRenderingTests
    {
        const int k_Size = 64;
        const int k_MSAASamples = 4;
        const int k_TestLayer = 31;
        const float k_ColorTolerance = 0.02f;
        static readonly Color k_ClearColor = Color.red;
        static readonly Color k_CubeColor = Color.green;

        RenderPipelineAsset m_PreviousQualityPipeline;
        bool m_PipelineOverridden;
        UniversalRenderPipelineAsset m_PipelineAsset;
        UniversalRendererData m_RendererData;
        GameObject m_CameraGO;
        Camera m_Camera;
        GameObject m_Cube;
        Material m_CubeMaterial;
        Material m_ReadSampleZeroMaterial;
        RenderTexture m_Target;
        RenderTexture m_Readback;
        Texture2D m_ReadbackCPU;
        readonly ActiveTargetProbePass m_ProbePass = new();

        [SetUp]
        public void SetUp()
        {
            if (SystemInfo.supportsMultisampledTextures == 0)
                Assert.Ignore("Multisampled textures are not supported on this device.");

            var readShader = Shader.Find("Hidden/Test/ReadMSAASampleZero");
            Assert.That(readShader, Is.Not.Null);
            if (!readShader.isSupported)
                Assert.Ignore("Reading a Texture2DMS is not supported on this graphics API.");
            m_ReadSampleZeroMaterial = new Material(readShader);

            // Pin every asset setting that would push the camera through an intermediate texture, so that
            // camera MSAA alone selects between the direct and the intermediate path.
            m_PreviousQualityPipeline = QualitySettings.renderPipeline;
            m_RendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
            m_RendererData.renderingMode = RenderingMode.Forward;
            m_PipelineAsset = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            m_PipelineAsset.m_RendererDataList[0] = m_RendererData;
            m_PipelineAsset.msaaSampleCount = k_MSAASamples;
            m_PipelineAsset.supportsHDR = false;
            m_PipelineAsset.supportsCameraOpaqueTexture = false;
            m_PipelineAsset.supportsCameraDepthTexture = false;
            m_PipelineAsset.renderScale = 1.0f;
            QualitySettings.renderPipeline = m_PipelineAsset;
            m_PipelineOverridden = true;

            m_CameraGO = new GameObject("BindMSTargetTestCamera") { hideFlags = HideFlags.HideAndDontSave };
            m_CameraGO.transform.position = new Vector3(0f, 0f, -5f);
            m_Camera = m_CameraGO.AddComponent<Camera>();
            m_Camera.orthographic = true;
            m_Camera.orthographicSize = 1f;
            m_Camera.clearFlags = CameraClearFlags.SolidColor;
            m_Camera.backgroundColor = k_ClearColor;
            m_Camera.cullingMask = 1 << k_TestLayer;
            m_Camera.allowHDR = false;
            m_Camera.allowDynamicResolution = false;
            var additionalCameraData = m_CameraGO.AddComponent<UniversalAdditionalCameraData>();
            additionalCameraData.SetRenderer(0);
            additionalCameraData.renderPostProcessing = false;

            m_CubeMaterial = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            m_CubeMaterial.SetColor("_BaseColor", k_CubeColor);
            m_Cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            m_Cube.hideFlags = HideFlags.HideAndDontSave;
            m_Cube.layer = k_TestLayer;
            m_Cube.GetComponent<MeshRenderer>().sharedMaterial = m_CubeMaterial;

            m_Readback = new RenderTexture(k_Size, k_Size, 0, RenderTextureFormat.ARGB32);
            m_ReadbackCPU = new Texture2D(k_Size, k_Size, TextureFormat.RGBA32, false);

            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        }

        [TearDown]
        public void TearDown()
        {
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;

            if (m_PipelineOverridden)
            {
                QualitySettings.renderPipeline = m_PreviousQualityPipeline;
                m_PipelineOverridden = false;
            }

            if (m_Camera != null)
                m_Camera.targetTexture = null;
            DestroyRenderTexture(ref m_Target);
            DestroyRenderTexture(ref m_Readback);

            Object.DestroyImmediate(m_ReadbackCPU);
            Object.DestroyImmediate(m_Cube);
            Object.DestroyImmediate(m_CubeMaterial);
            Object.DestroyImmediate(m_CameraGO);
            Object.DestroyImmediate(m_ReadSampleZeroMaterial);
            Object.DestroyImmediate(m_PipelineAsset);
            Object.DestroyImmediate(m_RendererData);
            m_ProbePass.activeTargetIsBackBuffer = null;
        }

        // Camera MSAA on: URP renders into an intermediate texture and blits it into the target.
        // Camera MSAA off: URP renders directly into the multisampled target.
        [Test]
        public void Render_IntoMSAATarget_TargetHoldsClearColorAndGeometry([Values] bool bindTextureMS, [Values] bool cameraAllowsMSAA)
        {
            var desc = new RenderTextureDescriptor(k_Size, k_Size, RenderTextureFormat.ARGB32, 24)
            {
                msaaSamples = k_MSAASamples,
                bindMS = bindTextureMS,
            };
            if (SystemInfo.GetRenderTextureSupportedMSAASampleCount(desc) <= 1)
                Assert.Ignore("MSAA render textures are not supported on this device.");
            m_Target = new RenderTexture(desc);
            m_Target.Create();
            m_Camera.targetTexture = m_Target;
            m_Camera.allowMSAA = cameraAllowsMSAA;

            m_Camera.Render();

            Assert.That(m_ProbePass.activeTargetIsBackBuffer, Is.EqualTo(!cameraAllowsMSAA),
                "Test precondition failed: the camera did not render through the expected path.");

            ReadBackTarget(bindTextureMS);
            AssertPixel(k_ClearColor, 1, 1, "corner (clear color)");
            AssertPixel(k_CubeColor, k_Size / 2, k_Size / 2, "center (cube)");
        }

        void OnBeginCameraRendering(ScriptableRenderContext context, Camera camera)
        {
            if (camera == m_Camera)
                camera.GetUniversalAdditionalCameraData().scriptableRenderer.EnqueuePass(m_ProbePass);
        }

        void ReadBackTarget(bool bindTextureMS)
        {
            if (bindTextureMS)
            {
                m_ReadSampleZeroMaterial.SetTexture("_Source", m_Target);
                var cmd = new CommandBuffer { name = "Read MSAA Sample Zero" };
                cmd.SetRenderTarget(m_Readback);
                cmd.DrawProcedural(Matrix4x4.identity, m_ReadSampleZeroMaterial, 0, MeshTopology.Triangles, 3);
                Graphics.ExecuteCommandBuffer(cmd);
                cmd.Release();
            }
            else
            {
                Graphics.Blit(m_Target, m_Readback);
            }

            var previousActive = RenderTexture.active;
            RenderTexture.active = m_Readback;
            m_ReadbackCPU.ReadPixels(new Rect(0, 0, k_Size, k_Size), 0, 0);
            RenderTexture.active = previousActive;
        }

        void AssertPixel(Color expected, int x, int y, string location)
        {
            Color actual = m_ReadbackCPU.GetPixel(x, y);
            bool matches = Mathf.Abs(actual.r - expected.r) <= k_ColorTolerance &&
                Mathf.Abs(actual.g - expected.g) <= k_ColorTolerance &&
                Mathf.Abs(actual.b - expected.b) <= k_ColorTolerance;
            Assert.That(matches, Is.True, $"Pixel at the {location} is {actual}, expected {expected}.");
        }

        static void DestroyRenderTexture(ref RenderTexture rt)
        {
            if (rt == null)
                return;
            rt.Release();
            Object.DestroyImmediate(rt);
            rt = null;
        }

        class ActiveTargetProbePass : ScriptableRenderPass
        {
            public bool? activeTargetIsBackBuffer;

            public ActiveTargetProbePass()
            {
                renderPassEvent = RenderPassEvent.AfterRenderingOpaques;
            }

            public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
            {
                activeTargetIsBackBuffer = frameData.Get<UniversalResourceData>().isActiveTargetBackBuffer;
            }
        }
    }
}
