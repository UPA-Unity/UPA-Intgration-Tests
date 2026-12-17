using System;

namespace UnityEngine.Rendering
{
    [Serializable]
    [SupportedOnRenderPipeline]
    [Categorization.CategoryInfo(Name = "R: GGX Cubemap Convolution", Order = 1000), HideInInspector]
    sealed class GGXCubemapConvolutionResources : IRenderPipelineResources
    {
        [SerializeField, HideInInspector]
        int m_Version = 1;

        int IRenderPipelineGraphicsSettings.version => m_Version;

        [SerializeField, ResourcePath("Runtime/Lighting/GGXConvolution/ComputeGgxIblSampleData.compute")]
        ComputeShader m_SampleDataComputeShader;

        [SerializeField, ResourcePath("Runtime/Lighting/GGXConvolution/GGXIblSampleData.shader")]
        Shader m_SampleDataShader;

        [SerializeField, ResourcePath("Runtime/Lighting/GGXConvolution/GGXConvolve.shader")]
        Shader m_ConvolveShader;

        public ComputeShader sampleDataComputeShader
        {
            get => m_SampleDataComputeShader;
            set => this.SetValueAndNotify(ref m_SampleDataComputeShader, value, nameof(m_SampleDataComputeShader));
        }

        public Shader sampleDataShader
        {
            get => m_SampleDataShader;
            set => this.SetValueAndNotify(ref m_SampleDataShader, value, nameof(m_SampleDataShader));
        }

        public Shader convolveShader
        {
            get => m_ConvolveShader;
            set => this.SetValueAndNotify(ref m_ConvolveShader, value, nameof(m_ConvolveShader));
        }
    }
}
