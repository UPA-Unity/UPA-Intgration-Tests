using System.Runtime.CompilerServices;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering.Universal
{
    // Shared by the Uber, On-Tile and geometry vignette passes so they all evaluate the same vignette
    internal struct VignetteParams
    {
        public Vector4 vignetteParams1;
        public Vector4 vignetteParams2;
#if ENABLE_VR && ENABLE_XR_MODULE
        public Vector4 vignetteXRCenter;
        public Vector4 quadViewUvScales;
        public Vector4 quadViewUvOffsets;
        public bool hasXRCenter;
#endif

        static class ShaderConstants
        {
            public static readonly int _Vignette_Params1 = Shader.PropertyToID("_Vignette_Params1");
            public static readonly int _Vignette_Params2 = Shader.PropertyToID("_Vignette_Params2");
            public static readonly int _Vignette_ParamsXR = Shader.PropertyToID("_Vignette_ParamsXR");
            public static readonly int _Quad_View_Uv_Remap_scalesXR = Shader.PropertyToID("_Quad_View_Uv_Remap_scalesXR");
            public static readonly int _Quad_View_Uv_Remap_offsetsXR = Shader.PropertyToID("_Quad_View_Uv_Remap_offsetsXR");
        }

        // Zero intensity when the calling pass doesn't implement the camera's active mode
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Setup(Vignette vignette, int width, int height, XRPass xrPass, VignetteMode passMode, VignetteMode activeMode)
        {
            CalcVignetteParams(vignette, width, height, xrPass, out vignetteParams1, out vignetteParams2);
            if (passMode != activeMode)
                vignetteParams2.z = 0f;
#if ENABLE_VR && ENABLE_XR_MODULE
            hasXRCenter = xrPass != null && xrPass.enabled && xrPass.singlePassEnabled;
            if (hasXRCenter)
            {
                quadViewUvScales = xrPass.uvScales;
                quadViewUvOffsets = xrPass.uvOffsets;
                vignetteXRCenter = CalcVignetteXRCenter(xrPass, vignetteParams2);
            }
#endif
        }

#if ENABLE_VR && ENABLE_XR_MODULE
        static Vector4 CalcVignetteXRCenter(XRPass xrPass, Vector2 center)
        {
            var xrLayout = XRSystem.currentLayout;

            // Second pass (inner views): Reuse the cached peripheral vignette center
            // This ensures vignette is calculated in the outer UV space after remapping
            if (xrPass.isQuadViewInnerPass && xrLayout != null)
                return xrLayout.quadView.cachedPeripheralVignetteCenter;

            // First pass (peripheral/outer views): Calculate and cache the vignette center
            Vector4 xrCenter = xrPass.ApplyXRViewCenterOffset(center);
            if (xrLayout != null)
                xrLayout.quadView.cachedPeripheralVignetteCenter = xrCenter;
            return xrCenter;
        }
#endif

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Apply(Material material)
        {
            material.SetVector(ShaderConstants._Vignette_Params1, vignetteParams1);
            material.SetVector(ShaderConstants._Vignette_Params2, vignetteParams2);

#if ENABLE_VR && ENABLE_XR_MODULE
            if (hasXRCenter)
            {
                material.SetVector(ShaderConstants._Vignette_ParamsXR, vignetteXRCenter);
                material.SetVector(ShaderConstants._Quad_View_Uv_Remap_scalesXR, quadViewUvScales);
                material.SetVector(ShaderConstants._Quad_View_Uv_Remap_offsetsXR, quadViewUvOffsets);
            }
#endif
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void CalcVignetteParams(Vignette vignette, int width, int height, XRPass xrPass, out Vector4 vignetteParams1, out Vector4 vignetteParams2)
        {
            var color = vignette.color.value;
            var center = vignette.center.value;
            var aspectRatio = width / (float)height;

#if ENABLE_VR && ENABLE_XR_MODULE
            if (xrPass != null && xrPass.enabled && !xrPass.singlePassEnabled)
            {
                // In multi-pass mode we need to modify the eye center with the values from .xy of the corrected
                // center since the version of the shader that is not single-pass will use the value in _Vignette_Params2
                center = xrPass.ApplyXRViewCenterOffset(center);
            }
            if (xrPass != null && xrPass.isQuadViewInnerPass)
            {
                // In quad view we need to also apply the aspect ratio correction to the vignette as the UV remapping will cause it to be stretched/squashed if not corrected
                aspectRatio *= xrPass.uvScales.y / xrPass.uvScales.x;
            }
#endif

            vignetteParams1 = new Vector4(
                color.r, color.g, color.b,
                vignette.rounded.value ? aspectRatio : 1f
            );
            vignetteParams2 = new Vector4(
                center.x, center.y,
                vignette.intensity.value * 3f,
                vignette.smoothness.value * 5f
            );
        }
    }
}
