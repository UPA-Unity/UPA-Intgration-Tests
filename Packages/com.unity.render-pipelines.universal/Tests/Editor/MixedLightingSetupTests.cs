using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.Rendering.Universal.Internal;

namespace UnityEditor.Rendering.Universal.Tests
{
    // The build strips the mixed lighting variants for scenes without baked lighting data, so URP must not request them.
    class MixedLightingSetupTests
    {
        Texture2D m_Lightmap;

        [SetUp]
        public void SetUp()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            m_Lightmap = new Texture2D(4, 4);
        }

        [TearDown]
        public void TearDown()
        {
            LightmapSettings.lightmaps = new LightmapData[0];
            Object.DestroyImmediate(m_Lightmap);
        }

        void LoadLightmap()
        {
            LightmapSettings.lightmaps = new[] { new LightmapData { lightmapColor = m_Lightmap } };
        }

        [Test]
        public void HasBakedLightmapsOrLightProbes_FollowsLoadedLightmaps()
        {
            Assert.IsFalse(LightmapSettings.hasBakedLightmapsOrLightProbes);

            LoadLightmap();
            Assert.IsTrue(LightmapSettings.hasBakedLightmapsOrLightProbes);

            LightmapSettings.lightmaps = new LightmapData[0];
            Assert.IsFalse(LightmapSettings.hasBakedLightmapsOrLightProbes);
        }

        [TestCase(MixedLightingSetup.ShadowMask)]
        [TestCase(MixedLightingSetup.Subtractive)]
        public void RequireBakedLightingData_KeepsMode_WhenSceneHasBakedLightingData(MixedLightingSetup setup)
        {
            LoadLightmap();

            Assert.AreEqual(setup, MixedLightingUtils.RequireBakedLightingData(setup));
        }

        [TestCase(MixedLightingSetup.ShadowMask)]
        [TestCase(MixedLightingSetup.Subtractive)]
        public void RequireBakedLightingData_ReturnsNone_WhenSceneHasNoBakedLightingData(MixedLightingSetup setup)
        {
            Assert.IsFalse(MixedLightingUtils.HasBakedLightingData());
            Assert.AreEqual(MixedLightingSetup.None, MixedLightingUtils.RequireBakedLightingData(setup));
        }
    }
}
