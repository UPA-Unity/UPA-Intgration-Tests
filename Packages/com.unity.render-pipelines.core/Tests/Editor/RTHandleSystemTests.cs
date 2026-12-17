using System;
using NUnit.Framework;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering.Tests
{
    class RTHandleSystemTests
    {
        public enum ScaledAllocMethod
        {
            ScaleFactor,
            ScaleFactorWithAllocInfo,
            ScaleFunc,
            ScaleFuncWithAllocInfo,
        }

        const int k_Width = 100;
        const int k_Height = 50;

        RTHandleSystem m_System;

        [SetUp]
        public void SetUp()
        {
            m_System = new RTHandleSystem();
            m_System.Initialize(k_Width, k_Height);
        }

        [TearDown]
        public void TearDown()
        {
            m_System.Dispose();
        }

        static Vector2Int HalfSize(Vector2Int size)
        {
            return new Vector2Int(size.x / 2, size.y / 2);
        }

        RTHandle AllocHalfSize(ScaledAllocMethod method)
        {
            var info = new RTHandleAllocInfo("HalfSize") { format = GraphicsFormat.R8G8B8A8_UNorm };
            switch (method)
            {
                case ScaledAllocMethod.ScaleFactor:
                    return m_System.Alloc(Vector2.one * 0.5f, colorFormat: GraphicsFormat.R8G8B8A8_UNorm, name: "HalfSize");
                case ScaledAllocMethod.ScaleFactorWithAllocInfo:
                    return m_System.Alloc(Vector2.one * 0.5f, info);
                case ScaledAllocMethod.ScaleFunc:
                    return m_System.Alloc(HalfSize, colorFormat: GraphicsFormat.R8G8B8A8_UNorm, name: "HalfSize");
                case ScaledAllocMethod.ScaleFuncWithAllocInfo:
                    return m_System.Alloc(HalfSize, info);
                default:
                    throw new ArgumentOutOfRangeException(nameof(method));
            }
        }

        RTHandle AllocHalfSizeShadingRateImage(ScaledAllocMethod method)
        {
            var info = new RTHandleAllocInfo("HalfSizeShadingRate")
            {
                format = ShadingRateInfo.graphicsFormat,
                enableShadingRate = true,
                autoGenerateMips = false,
            };
            switch (method)
            {
                case ScaledAllocMethod.ScaleFactorWithAllocInfo:
                    return m_System.Alloc(Vector2.one * 0.5f, info);
                case ScaledAllocMethod.ScaleFuncWithAllocInfo:
                    return m_System.Alloc(HalfSize, info);
                default:
                    throw new ArgumentOutOfRangeException(nameof(method));
            }
        }

        static void AssertSizes(RTHandle rth, Vector2Int expectedReferenceSize, Vector2Int expectedTextureSize)
        {
            Assert.AreEqual(expectedReferenceSize, rth.referenceSize, "referenceSize");
            Assert.AreEqual(expectedTextureSize, rth.GetScaledSize(), "GetScaledSize()");
            Assert.AreEqual(expectedTextureSize, new Vector2Int(rth.rt.width, rth.rt.height), "texture size");
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledAlloc_ReferenceSizeIsSystemMaxSize([Values] ScaledAllocMethod method)
        {
            var rth = AllocHalfSize(method);

            AssertSizes(rth, new Vector2Int(k_Width, k_Height), new Vector2Int(k_Width / 2, k_Height / 2));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledAlloc_SmallerReferenceSize_KeepsSystemMaxSize([Values] ScaledAllocMethod method)
        {
            var rth = AllocHalfSize(method);

            m_System.SetReferenceSize(80, 40);

            AssertSizes(rth, new Vector2Int(k_Width, k_Height), new Vector2Int(k_Width / 2, k_Height / 2));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledAlloc_AfterSystemGrows_ReferenceSizeIsNewMaxSize([Values] ScaledAllocMethod method)
        {
            m_System.SetReferenceSize(120, 60);

            var rth = AllocHalfSize(method);

            AssertSizes(rth, new Vector2Int(120, 60), new Vector2Int(60, 30));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledAlloc_BeforeSystemGrows_FollowsNewMaxSize([Values] ScaledAllocMethod method)
        {
            var rth = AllocHalfSize(method);

            m_System.SetReferenceSize(120, 60);

            AssertSizes(rth, new Vector2Int(120, 60), new Vector2Int(60, 30));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledAlloc_ResetToSmallerSize_ReferenceSizeIsNewMaxSize([Values] ScaledAllocMethod method)
        {
            var rth = AllocHalfSize(method);

            m_System.ResetReferenceSize(80, 40);

            AssertSizes(rth, new Vector2Int(80, 40), new Vector2Int(40, 20));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledAlloc_ResizeOnDemand_ResizesWhenSwitchedBackToAuto([Values] ScaledAllocMethod method)
        {
            var rth = AllocHalfSize(method);
            m_System.SwitchResizeMode(rth, RTHandleSystem.ResizeMode.OnDemand);

            m_System.SetReferenceSize(120, 60);

            AssertSizes(rth, new Vector2Int(k_Width, k_Height), new Vector2Int(k_Width / 2, k_Height / 2));

            m_System.SwitchResizeMode(rth, RTHandleSystem.ResizeMode.Auto);

            AssertSizes(rth, new Vector2Int(120, 60), new Vector2Int(60, 30));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void ScaledShadingRateImage_ScaledSizeIsTileSize(
            [Values(ScaledAllocMethod.ScaleFactorWithAllocInfo, ScaledAllocMethod.ScaleFuncWithAllocInfo)] ScaledAllocMethod method)
        {
            if (!ShadingRateInfo.supportsPerImageTile)
                Assert.Ignore("Shading rate images are not supported by this device.");

            var rth = AllocHalfSizeShadingRateImage(method);

            AssertSizes(
                rth,
                new Vector2Int(k_Width, k_Height),
                ShadingRateImage.GetAllocTileSize(k_Width / 2, k_Height / 2));

            m_System.SetReferenceSize(120, 60);

            AssertSizes(rth, new Vector2Int(120, 60), ShadingRateImage.GetAllocTileSize(60, 30));
        }

        [Test, NUnit.Framework.Property("Jira", "UUM-163899")]
        public void FixedSizeAlloc_ReferenceSizeIsTextureSize()
        {
            var info = new RTHandleAllocInfo("FixedSize") { format = GraphicsFormat.R8G8B8A8_UNorm };
            var rth = m_System.Alloc(30, 20, info);

            try
            {
                m_System.SetReferenceSize(120, 60);

                AssertSizes(rth, new Vector2Int(30, 20), new Vector2Int(30, 20));
            }
            finally
            {
                // The system only releases auto-sized handles on Dispose
                m_System.Release(rth);
            }
        }
    }
}
