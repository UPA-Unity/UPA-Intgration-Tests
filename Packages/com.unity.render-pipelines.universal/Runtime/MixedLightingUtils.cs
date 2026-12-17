namespace UnityEngine.Rendering.Universal.Internal
{
    // Selects the mixed lighting mode and shader keywords shared by the Forward and Deferred paths. The selection must
    // match the build-time stripping rule in BuildUsageTagGlobal::UsesShadowmaskLighting/UsesSubtractiveLighting, or
    // Players built with strict variant matching request variants that were stripped.
    internal static class MixedLightingUtils
    {
        internal struct Keywords
        {
            public bool lightmapShadowMixing;
            public bool shadowsShadowMask;
            public bool mixedLightingSubtractive;
        }

        // Folds one light into the setup of the camera. The first baked, shadow-casting Mixed light decides the mode.
        internal static MixedLightingSetup ResolveMixedLightingSetup(MixedLightingSetup current, LightBakingOutput bakingOutput, LightShadows shadows)
        {
            if (current != MixedLightingSetup.None || !bakingOutput.isBaked || bakingOutput.lightmapBakeType != LightmapBakeType.Mixed || shadows == LightShadows.None)
                return current;

            switch (bakingOutput.mixedLightingMode)
            {
                case MixedLightingMode.Subtractive:
                    return MixedLightingSetup.Subtractive;
                case MixedLightingMode.Shadowmask:
                    return MixedLightingSetup.ShadowMask;
                default:
                    return current;
            }
        }

        // The build keeps the mixed lighting variants only for scenes with baked lighting data. Call this once per camera,
        // after all lights are folded in, because the check calls into native code.
        internal static MixedLightingSetup RequireBakedLightingData(MixedLightingSetup setup)
        {
            return setup != MixedLightingSetup.None && HasBakedLightingData() ? setup : MixedLightingSetup.None;
        }

        internal static bool HasBakedLightingData()
        {
            return LightmapSettings.hasBakedLightmapsOrLightProbes || ProbeReferenceVolume.instance.DataHasBeenLoaded();
        }

        internal static Keywords GetMixedLightingKeywords(bool supportsMixedLighting, MixedLightingSetup setup, ShadowmaskMode shadowmaskMode)
        {
            bool isShadowMask = supportsMixedLighting && setup == MixedLightingSetup.ShadowMask;
            bool isShadowMaskAlways = isShadowMask && shadowmaskMode == ShadowmaskMode.Shadowmask;
            bool isSubtractive = supportsMixedLighting && setup == MixedLightingSetup.Subtractive;
            return new Keywords
            {
                lightmapShadowMixing = isSubtractive || isShadowMaskAlways,
                shadowsShadowMask = isShadowMask,
                mixedLightingSubtractive = isSubtractive,
            };
        }
    }
}
