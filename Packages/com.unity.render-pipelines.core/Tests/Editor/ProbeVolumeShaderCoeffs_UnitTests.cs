using NUnit.Framework;
using Unity.Collections;
using UnityEngine.Rendering;

namespace UnityEditor.Rendering.Tests
{
    [TestFixture]
    class ProbeVolumeShaderCoeffs_UnitTests
    {
        const byte kStaleByte = 0xFF;
        const int kProbeIndex = 1;

        static NativeArray<byte> CreateStaleTexture()
        {
            var texture = new NativeArray<byte>(3 * 4, Allocator.Temp, NativeArrayOptions.UninitializedMemory);
            for (int i = 0; i < texture.Length; i++)
                texture[i] = kStaleByte;
            return texture;
        }

        // Bakes write into reused buffers, so any byte left unwritten makes identical bakes produce different cell files.
        [Test]
        public void WriteToShaderCoeffsL2_WhenTargetHoldsStaleBytes_OverwritesEveryByteOfTheProbe()
        {
            var sh = new SphericalHarmonicsL2();
            for (int rgb = 0; rgb < 3; rgb++)
                for (int c = 0; c < 9; c++)
                    sh[rgb, c] = 0.25f;
            var textures = new[] { CreateStaleTexture(), CreateStaleTexture(), CreateStaleTexture(), CreateStaleTexture() };
            int offset = kProbeIndex * 4;

            try
            {
                AdaptiveProbeVolumes.WriteToShaderCoeffsL2(sh, textures[0], textures[1], textures[2], textures[3], offset);

                for (int t = 0; t < textures.Length; t++)
                    for (int i = 0; i < 4; i++)
                        Assert.AreNotEqual(kStaleByte, textures[t][offset + i], $"L2_{t} byte {i}");
                Assert.AreEqual(0, textures[3][offset + 3], "L2_3 alpha");
                Assert.AreEqual(kStaleByte, textures[3][offset - 1], "previous probe");
                Assert.AreEqual(kStaleByte, textures[3][offset + 4], "next probe");
            }
            finally
            {
                foreach (var texture in textures)
                    texture.Dispose();
            }
        }
    }
}
