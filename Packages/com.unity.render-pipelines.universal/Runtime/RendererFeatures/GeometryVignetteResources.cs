using System;

namespace UnityEngine.Rendering.Universal
{
    /// <summary>
    /// Class containing shader resources used by the Geometry Vignette renderer feature.
    /// </summary>
    [Serializable]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    [Categorization.CategoryInfo(Name = "R: Geometry Vignette Resources", Order = 1000), HideInInspector]
    class GeometryVignetteResources : IRenderPipelineResources
    {
        [SerializeField, HideInInspector]
        int m_Version = 0;

        /// <summary>Current version of the resource container. Used only for upgrading a project.</summary>
        public int version => m_Version;

        /// <summary>
        /// Indicates whether the resource is available in a player build.
        /// </summary>
        bool IRenderPipelineGraphicsSettings.isAvailableInPlayerBuild => true;

        [SerializeField]
        [ResourcePath("Shaders/PostProcessing/VignetteGeometry.shader")]
        Shader m_VignetteGeometryShader;

        /// <summary>
        /// Shader used to draw the geometry vignette rings.
        /// </summary>
        public Shader vignetteGeometryShader
        {
            get => m_VignetteGeometryShader;
            set => this.SetValueAndNotify(ref m_VignetteGeometryShader, value, nameof(m_VignetteGeometryShader));
        }
    }
}
