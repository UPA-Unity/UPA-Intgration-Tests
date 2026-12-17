// URPExposureSettings.UseExposure can only be set in the editor.
#if UNITY_EDITOR
using System.Linq;
using NUnit.Framework;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering.Universal.Tests
{
    // A player builds its volume stacks from the components of the default volume profile, so they have no Exposure
    // override when the build cannot add one to that profile, such as a profile in a read-only package.
    class CameraExposureStateTests
    {
        static readonly Color k_BackgroundColor = new Color(0.25f, 0.5f, 0.75f, 1f);
        const float k_Tolerance = 0.01f;

        URPExposureSettings m_ExposureSettings;
        bool m_UseExposure;
        RenderTexture m_Target;
        GameObject m_CameraObject;
        VolumeStack m_Stack;

        [SetUp]
        public void SetUp()
        {
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset)
                Assert.Ignore("The test requires URP.");
            if (!GraphicsSettings.TryGetRenderPipelineSettings(out m_ExposureSettings))
                Assert.Ignore("The project has no URP exposure settings.");

            m_UseExposure = m_ExposureSettings.UseExposure;
            m_ExposureSettings.UseExposure = false;

            m_Target = new RenderTexture(4, 4, 24, GraphicsFormat.R16G16B16A16_SFloat);

            m_CameraObject = new GameObject("Camera Without Exposure Volume");
            var camera = m_CameraObject.AddComponent<Camera>();
            camera.targetTexture = m_Target;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = k_BackgroundColor;
            camera.enabled = false;
            var additionalCameraData = m_CameraObject.AddComponent<UniversalAdditionalCameraData>();

            // A pipeline recreation disposes every volume stack, and one can be pending until the pipeline exists: the
            // first render then creates the pipeline, and the second one recreates it. Render twice so that this
            // happens before the stack below is created; the pipeline then stays for the rest of the test.
            camera.Render();
            camera.Render();

            // The camera renders with its own stack, which has every component of the pipeline but the Exposure override.
            additionalCameraData.volumeFrameworkUpdateMode = VolumeFrameworkUpdateMode.ViaScripting;
            m_Stack = VolumeManager.instance.CreateStack();
            m_Stack.Reload(VolumeManager.instance.baseComponentTypeArray.Where(type => type != typeof(ExposureVolume)).ToArray());
            additionalCameraData.volumeStack = m_Stack;
        }

        [TearDown]
        public void TearDown()
        {
            if (m_CameraObject != null)
            {
                // A render that throws while it sets up the camera leaves its camera data in the renderer, and every
                // later render with that renderer then throws too.
                m_CameraObject.GetComponent<UniversalAdditionalCameraData>().scriptableRenderer?.frameData.Dispose();
                Object.DestroyImmediate(m_CameraObject);
            }
            if (m_Stack != null)
                VolumeManager.instance.DestroyStack(m_Stack);
            VolumeManager.instance.ResetMainStack();
            if (m_Target != null)
                Object.DestroyImmediate(m_Target);
            if (m_ExposureSettings != null)
                m_ExposureSettings.UseExposure = m_UseExposure;
        }

        [Description("Without Use Exposure, a camera whose volume stack has no Exposure override renders, frame after frame.")]
        [Test]
        public void Render_UseExposureOffWithoutExposureVolume_RendersEveryFrame()
        {
            Assert.That(m_Stack.GetComponent<ExposureVolume>(), Is.Null);

            var camera = m_CameraObject.GetComponent<Camera>();
            var additionalCameraData = m_CameraObject.GetComponent<UniversalAdditionalCameraData>();
            var renderer = additionalCameraData.scriptableRenderer;
            Color expected = QualitySettings.activeColorSpace == ColorSpace.Linear ? k_BackgroundColor.linear : k_BackgroundColor;

            for (int frame = 0; frame < 2; frame++)
            {
                ClearTarget();
                camera.Render();

                // A recreated pipeline disposes the stack, and the camera then renders with a new one that has the
                // Exposure override.
                Assert.That(additionalCameraData.volumeStack, Is.SameAs(m_Stack), $"Frame {frame} did not render with the test's volume stack.");
                Assert.That(renderer.frameData.Contains<UniversalCameraData>(), Is.False, $"Frame {frame} left its camera data in the renderer.");
                Color rendered = ReadCenterPixel();
                Assert.That(rendered.r, Is.EqualTo(expected.r).Within(k_Tolerance), $"Red of frame {frame}");
                Assert.That(rendered.g, Is.EqualTo(expected.g).Within(k_Tolerance), $"Green of frame {frame}");
                Assert.That(rendered.b, Is.EqualTo(expected.b).Within(k_Tolerance), $"Blue of frame {frame}");
            }
        }

        void ClearTarget()
        {
            var previous = RenderTexture.active;
            RenderTexture.active = m_Target;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = previous;
        }

        Color ReadCenterPixel()
        {
            var previous = RenderTexture.active;
            RenderTexture.active = m_Target;
            var readback = new Texture2D(m_Target.width, m_Target.height, TextureFormat.RGBAHalf, false, true);
            readback.ReadPixels(new Rect(0, 0, m_Target.width, m_Target.height), 0, 0);
            readback.Apply();
            RenderTexture.active = previous;
            Color pixel = readback.GetPixel(m_Target.width / 2, m_Target.height / 2);
            Object.DestroyImmediate(readback);
            return pixel;
        }
    }
}
#endif
