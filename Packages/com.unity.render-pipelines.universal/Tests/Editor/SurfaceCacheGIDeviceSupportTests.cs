using NUnit.Framework;
using UnityEngine.Rendering.Universal;
using UnityEngine.TestTools;

namespace UnityEngine.Rendering.Tests
{
    class SurfaceCacheGIDeviceSupportTests
    {
        [SetUp]
        public void SetUp()
        {
            if (GraphicsSettings.currentRenderPipeline is not UniversalRenderPipelineAsset)
                Assert.Ignore("Surface Cache GI is a URP renderer feature; URP is not the current pipeline.");

            // The Surface Cache compute shaders are not compiled for these APIs (#pragma only_renderers)
            var deviceType = SystemInfo.graphicsDeviceType;
            if (deviceType is GraphicsDeviceType.OpenGLCore or GraphicsDeviceType.OpenGLES3 or GraphicsDeviceType.WebGPU or GraphicsDeviceType.Null)
                Assert.Ignore($"The Surface Cache GI shaders are not compiled for {deviceType}.");

            SurfaceCacheGIRendererFeature.ClearShaderSupportCache();
        }

        [TearDown]
        public void TearDown()
        {
            SurfaceCacheGIRendererFeature.ClearShaderSupportCache();
        }

        [Test]
        public void AreShadersSupportedOnCurrentDevice_WhenShadersAreCompiledForTheGraphicsAPI_ReturnsTrueWithoutLogging()
        {
            bool supported = SurfaceCacheGIRendererFeature.AreShadersSupportedOnCurrentDevice();

            LogAssert.NoUnexpectedReceived();
            Assert.IsTrue(supported);
        }
    }
}
