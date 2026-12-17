using System;

namespace UnityEngine.Rendering
{
    internal sealed class GGXReflectionProbeConvolver : IDisposable
    {
        private readonly GGXCubemapConvolution m_Filter;

        public GGXReflectionProbeConvolver(GGXCubemapConvolution filter)
        {
            m_Filter = filter;
            ScriptableReflectionProbeConvolution.convolveFunction = Convolve;
        }

        public void Dispose()
        {
            ScriptableReflectionProbeConvolution.convolveFunction = null;
        }

        bool Convolve(RenderTexture target, RenderTexture scratch, ScriptableReflectionProbeConvolution.Step step, int faceMask)
        {
            if (target.dimension != TextureDimension.Cube || scratch.dimension != TextureDimension.Cube
                || scratch.width != target.width || scratch.graphicsFormat != target.graphicsFormat
                || scratch.mipmapCount != target.mipmapCount || target.mipmapCount <= 1)
                return false;

            var cmd = CommandBufferPool.Get("Reflection Probe GGX Convolution");

            if (step != ScriptableReflectionProbeConvolution.Step.FilterMips)
            {
                m_Filter.RecordCopyFaces(cmd, target, scratch, faceMask);
                m_Filter.RecordSourceMips(cmd, scratch);
            }

            if (step != ScriptableReflectionProbeConvolution.Step.PrefilterSource)
            {
                int lastMip = Mathf.Min(GGXCubemapConvolution.RequiredMipCount - 1, target.mipmapCount - 1);
                m_Filter.RecordFilterMips(cmd, scratch, target, lastMip);
            }

            Graphics.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
            return true;
        }
    }
}
