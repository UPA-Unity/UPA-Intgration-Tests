using System;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering
{
    internal class GGXCubemapConvolution : IDisposable
    {
        public const int RequiredMipCount = 7;
        public const int MinSourceResolution = 1 << (RequiredMipCount - 1);

        private const int k_CubemapFaceCount = 6;
        private const int k_AllFacesMask = (1 << k_CubemapFaceCount) - 1;
        private const int k_LutSampleCount = 89;
        private const int k_LutMipCount = RequiredMipCount - 1;
        private const int k_FilterPass = 0;
        private const int k_CopyFacePass = 1;
        private const int k_DownsamplePass = 2;
        private const int k_BlitDownsampledFacePass = 3;

        private static readonly int s_GgxIblSamplesId = Shader.PropertyToID("_GgxIblSamples");
        private static readonly int s_MainTexId = Shader.PropertyToID("_MainTex");
        private static readonly int s_InvOmegaPId = Shader.PropertyToID("_InvOmegaP");
        private static readonly int s_LevelId = Shader.PropertyToID("_Level");
        private static readonly int s_PixelCoordToViewDirWSId = Shader.PropertyToID("_PixelCoordToViewDirWS");
        private static readonly int s_OutputResultId = Shader.PropertyToID("outputResult");
        private static readonly int s_ScratchId = Shader.PropertyToID("_GGXConvolveScratch");
        private static readonly int s_SourceLevelId = Shader.PropertyToID("_SourceLevel");
        private static readonly int s_DownsampledFaceId = Shader.PropertyToID("_GGXDownsampledFace");
        private static readonly Matrix4x4 s_FlipZ = Matrix4x4.Scale(new Vector3(1.0f, 1.0f, -1.0f));

        private readonly ComputeShader m_LutComputeShader;
        private readonly int m_LutKernel;
        private readonly Material m_LutMaterial;
        private readonly bool m_UseCopyTexture;
        private readonly Material m_ConvolveMaterial;
        private readonly MaterialPropertyBlock m_ConvolveProperties = new MaterialPropertyBlock();
        private readonly MaterialPropertyBlock m_DownsampleProperties = new MaterialPropertyBlock();
        private readonly Matrix4x4[] m_FaceRotations = new Matrix4x4[k_CubemapFaceCount];
        private RenderTexture m_Lut;

        public GGXCubemapConvolution(ComputeShader lutComputeShader, Shader lutShader, Shader convolveShader, bool useComputeLut, bool useCopyTexture)
        {
            if (useComputeLut)
            {
                m_LutComputeShader = lutComputeShader;
                m_LutKernel = lutComputeShader.FindKernel("ComputeGgxIblSampleData");
            }
            else
            {
                m_LutMaterial = CoreUtils.CreateEngineMaterial(lutShader);
            }
            m_UseCopyTexture = useCopyTexture;
            m_ConvolveMaterial = CoreUtils.CreateEngineMaterial(convolveShader);

            for (int faceIndex = 0; faceIndex < k_CubemapFaceCount; ++faceIndex)
            {
                Matrix4x4 lookAt = Matrix4x4.LookAt(Vector3.zero, CoreUtils.lookAtList[faceIndex], CoreUtils.upVectorList[faceIndex]);
                m_FaceRotations[faceIndex] = s_FlipZ * lookAt * s_FlipZ;
            }
        }

        public void Dispose()
        {
            CoreUtils.Destroy(m_ConvolveMaterial);
            CoreUtils.Destroy(m_LutMaterial);
            if (m_Lut != null)
            {
                m_Lut.Release();
                CoreUtils.Destroy(m_Lut);
                m_Lut = null;
            }
        }

        public void RecordFilter(CommandBuffer cmd, Texture source, RenderTexture target)
        {
            Debug.Assert(source.width >= MinSourceResolution,
                $"GGX convolution needs a source of at least {MinSourceResolution}x{MinSourceResolution} so {RequiredMipCount} mips exist.");
            Debug.Assert(target.mipmapCount >= RequiredMipCount);

            RecordCopyFaces(cmd, source, target, k_AllFacesMask);
            RecordFilterMips(cmd, source, target, RequiredMipCount - 1);
        }

        public void RecordSourceMips(CommandBuffer cmd, RenderTexture source)
        {
            Debug.Assert(source.dimension == TextureDimension.Cube && source.useMipMap && Mathf.IsPowerOfTwo(source.width));

            m_DownsampleProperties.SetTexture(s_MainTexId, source);
            for (int mip = 1; mip < source.mipmapCount; ++mip)
            {
                int faceSize = source.width >> mip;
                m_DownsampleProperties.SetFloat(s_SourceLevelId, mip - 1);
                cmd.GetTemporaryRT(s_ScratchId, faceSize, faceSize, 0, FilterMode.Point, source.graphicsFormat);
                for (int faceIndex = 0; faceIndex < k_CubemapFaceCount; ++faceIndex)
                {
                    m_DownsampleProperties.SetMatrix(s_PixelCoordToViewDirWSId, PixelCoordToViewDirMatrix(2 * faceSize, m_FaceRotations[faceIndex]));
                    cmd.SetRenderTarget(s_ScratchId);
                    CoreUtils.DrawFullScreen(cmd, m_ConvolveMaterial, m_DownsampleProperties, k_DownsamplePass);

                    if (m_UseCopyTexture)
                    {
                        cmd.CopyTexture(s_ScratchId, 0, 0, source, faceIndex, mip);
                    }
                    else
                    {
                        cmd.SetGlobalTexture(s_DownsampledFaceId, s_ScratchId);
                        cmd.SetRenderTarget(source, mip, (CubemapFace)faceIndex);
                        CoreUtils.DrawFullScreen(cmd, m_ConvolveMaterial, null, k_BlitDownsampledFacePass);
                    }
                }
                cmd.ReleaseTemporaryRT(s_ScratchId);
            }
        }

        public void RecordCopyFaces(CommandBuffer cmd, Texture source, RenderTexture target, int faceMask)
        {
            Debug.Assert(source.width == target.width && source.graphicsFormat == target.graphicsFormat);

            if (!m_UseCopyTexture)
                m_ConvolveProperties.SetTexture(s_MainTexId, source);

            for (int faceIndex = 0; faceIndex < k_CubemapFaceCount; ++faceIndex)
            {
                if ((faceMask & (1 << faceIndex)) == 0)
                    continue;

                if (m_UseCopyTexture)
                {
                    cmd.CopyTexture(source, faceIndex, 0, target, faceIndex, 0);
                }
                else
                {
                    m_ConvolveProperties.SetMatrix(s_PixelCoordToViewDirWSId, PixelCoordToViewDirMatrix(source.width, m_FaceRotations[faceIndex]));
                    cmd.SetRenderTarget(target, 0, (CubemapFace)faceIndex);
                    CoreUtils.DrawFullScreen(cmd, m_ConvolveMaterial, m_ConvolveProperties, k_CopyFacePass);
                }
            }
        }

        public void RecordFilterMips(CommandBuffer cmd, Texture source, RenderTexture target, int lastMip)
        {
            Debug.Assert(source.dimension == TextureDimension.Cube && target.dimension == TextureDimension.Cube);
            Debug.Assert(source.width == target.width && target.mipmapCount > lastMip);

            EnsureLut();

            float invTexelSolidAngle = k_CubemapFaceCount * source.width * source.width / (4.0f * Mathf.PI);

            m_ConvolveProperties.SetTexture(s_GgxIblSamplesId, m_Lut);
            m_ConvolveProperties.SetTexture(s_MainTexId, source);
            m_ConvolveProperties.SetFloat(s_InvOmegaPId, invTexelSolidAngle);

            for (int mip = 1; mip <= lastMip; ++mip)
            {
                int faceSize = source.width >> mip;
                m_ConvolveProperties.SetFloat(s_LevelId, mip);

                // Metal renders nothing into a non-zero cubemap mip.
                if (m_UseCopyTexture)
                    cmd.GetTemporaryRT(s_ScratchId, faceSize, faceSize, 0, FilterMode.Point, target.graphicsFormat);
                for (int faceIndex = 0; faceIndex < k_CubemapFaceCount; ++faceIndex)
                {
                    m_ConvolveProperties.SetMatrix(s_PixelCoordToViewDirWSId, PixelCoordToViewDirMatrix(faceSize, m_FaceRotations[faceIndex]));

                    if (m_UseCopyTexture)
                    {
                        cmd.SetRenderTarget(s_ScratchId);
                        CoreUtils.DrawFullScreen(cmd, m_ConvolveMaterial, m_ConvolveProperties, k_FilterPass);
                        cmd.CopyTexture(s_ScratchId, 0, 0, target, faceIndex, mip);
                    }
                    else
                    {
                        cmd.SetRenderTarget(target, mip, (CubemapFace)faceIndex);
                        CoreUtils.DrawFullScreen(cmd, m_ConvolveMaterial, m_ConvolveProperties, k_FilterPass);
                    }
                }
                if (m_UseCopyTexture)
                    cmd.ReleaseTemporaryRT(s_ScratchId);
            }
        }

        void EnsureLut()
        {
            if (m_Lut != null && m_Lut.IsCreated())
                return;

            m_Lut ??= new RenderTexture(k_LutSampleCount, k_LutMipCount, 0, GraphicsFormat.R16G16B16A16_SFloat)
            {
                useMipMap = false,
                autoGenerateMips = false,
                enableRandomWrite = m_LutComputeShader != null,
                filterMode = FilterMode.Point,
                name = "GGXIblSampleData",
                hideFlags = HideFlags.HideAndDontSave
            };
            m_Lut.Create();

            // Filled now rather than in the caller's command buffer, which might never execute.
            var cmd = CommandBufferPool.Get("GGX IBL Sample Data");
            if (m_LutComputeShader != null)
            {
                cmd.SetComputeTextureParam(m_LutComputeShader, m_LutKernel, s_OutputResultId, m_Lut);
                cmd.DispatchCompute(m_LutComputeShader, m_LutKernel, 1, 1, 1);
            }
            else
            {
                cmd.SetRenderTarget(m_Lut);
                CoreUtils.DrawFullScreen(cmd, m_LutMaterial);
            }
            Graphics.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        static Matrix4x4 PixelCoordToViewDirMatrix(int faceSize, Matrix4x4 faceRotation)
        {
            float invSize = 1.0f / faceSize;
            var viewSpaceRasterTransform = new Matrix4x4(
                new Vector4(-2.0f * invSize, 0.0f, 0.0f, 0.0f),
                new Vector4(0.0f, 2.0f * invSize, 0.0f, 0.0f),
                new Vector4(1.0f, -1.0f, -1.0f, 0.0f),
                new Vector4(0.0f, 0.0f, 0.0f, 1.0f));
            return viewSpaceRasterTransform.transpose * faceRotation;
        }
    }
}
