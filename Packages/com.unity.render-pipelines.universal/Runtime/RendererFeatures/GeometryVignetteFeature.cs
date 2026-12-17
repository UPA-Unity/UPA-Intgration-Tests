using System;
using UnityEngine.Rendering.Universal.Internal;

namespace UnityEngine.Rendering.Universal
{
    /// <summary>
    /// A Renderer Feature that draws the vignette as geometry when the Vignette Volume Override uses <see cref="VignetteMode.Geometry"/>.
    /// </summary>
    /// <remarks>
    /// The properties of the <see cref="Vignette"/> Volume Override control how the vignette looks.
    ///
    /// This Renderer Feature draws the vignette as two rings at the camera's near plane. URP draws an opaque ring before opaque objects, so the GPU doesn't render pixels at the edges of the screen that the vignette hides. This saves GPU time, especially on tile-based GPUs such as untethered XR devices. URP then draws a transparent ring after transparent objects to create the soft edge of the vignette.
    ///
    /// The Renderer Feature works whether post-processing is enabled or disabled on the camera. While it's active, URP skips the post-processing vignette.
    ///
    /// If a camera's renderer doesn't have this Renderer Feature, URP renders the vignette in <see cref="VignetteMode.ScreenSpace"/> mode instead, but only if post-processing is enabled on the camera.
    /// </remarks>
    [Serializable]
    [SupportedOnRenderer(typeof(UniversalRendererData))]
    [DisallowMultipleRendererFeature("Geometry Vignette")]
    public sealed class GeometryVignetteFeature : ScriptableRendererFeature
    {
        static readonly int k_StencilRefId = Shader.PropertyToID("_StencilRef");
        static readonly int k_StencilWriteMaskId = Shader.PropertyToID("_StencilWriteMask");

        Material m_OpaqueMaterial;
        Material m_TransparentMaterial;
        GeometryVignettePass m_OpaquePass;
        GeometryVignettePass m_TransparentPass;
        bool m_LoggedMissingShader;

        bool hasMaterials => m_OpaqueMaterial != null && m_TransparentMaterial != null;

        internal static VignetteMode GetActiveVignetteMode(Vignette vignette, ScriptableRenderer renderer)
        {
            bool geometry = vignette.mode.value == VignetteMode.Geometry && renderer != null && renderer.HasActiveRendererFeature<GeometryVignetteFeature>();
            return geometry ? VignetteMode.Geometry : VignetteMode.ScreenSpace;
        }

        /// <inheritdoc/>
        public override void Create()
        {
            if (!hasMaterials &&
                GraphicsSettings.TryGetRenderPipelineSettings<GeometryVignetteResources>(out var resources) &&
                resources.vignetteGeometryShader != null)
            {
                DestroyMaterials();
                m_OpaqueMaterial = CoreUtils.CreateEngineMaterial(resources.vignetteGeometryShader);
                m_TransparentMaterial = CoreUtils.CreateEngineMaterial(resources.vignetteGeometryShader);

                // Marks the deferred ring unlit, so deferred lighting skips it even when an overlay inherits lit stencil bits
                m_OpaqueMaterial.SetFloat(k_StencilRefId, (float)StencilUsage.MaterialUnlit);
                m_OpaqueMaterial.SetFloat(k_StencilWriteMaskId, (float)StencilUsage.MaterialMask);
            }

            m_OpaquePass = new GeometryVignettePass(m_OpaqueMaterial, false);
            m_TransparentPass = new GeometryVignettePass(m_TransparentMaterial, true);
        }

        /// <inheritdoc/>
        public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
        {
            var cameraData = renderingData.cameraData;
            if (cameraData.cameraType is CameraType.Preview or CameraType.Reflection)
                return;

            // Depth-only targets have no color attachment for the rings
            if (UniversalRenderer.IsOffscreenDepthTexture(ref renderingData.cameraData))
                return;

            // Like the post vignette, the Scene view only shows it when its Effects toggle is on
            if (cameraData.isSceneViewCamera && !cameraData.postProcessEnabled)
                return;

            var vignette = VolumeManager.instance.stack.GetComponent<Vignette>();
            if (vignette.mode.value != VignetteMode.Geometry || !vignette.IsActive())
                return;

            // Create() runs for inactive features too, whose resources are stripped from player builds, so only active features report it
            if (!hasMaterials)
            {
                if (!m_LoggedMissingShader)
                    Debug.LogError($"{nameof(GeometryVignetteFeature)} can't find its shader in {nameof(GeometryVignetteResources)}, so URP doesn't draw the geometry vignette.");
                m_LoggedMissingShader = true;
                return;
            }

            renderer.EnqueuePass(m_OpaquePass);
            renderer.EnqueuePass(m_TransparentPass);
        }

        /// <inheritdoc/>
        protected override void Dispose(bool disposing)
        {
            DestroyMaterials();
        }

        void DestroyMaterials()
        {
            CoreUtils.Destroy(m_OpaqueMaterial);
            CoreUtils.Destroy(m_TransparentMaterial);
            m_OpaqueMaterial = null;
            m_TransparentMaterial = null;
        }
    }
}
