using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering.RenderGraphModule;

namespace UnityEngine.Rendering.Universal
{
    // Per-camera state shared by the geometry vignette passes
    internal class GeometryVignetteData : ContextItem
    {
        public bool drawOpaqueRing;
        public bool drawFalloffRing;
        public VignetteParams vignette;

        public override void Reset()
        {
            drawOpaqueRing = false;
            drawFalloffRing = false;
            vignette = default;
        }
    }

    /// <summary>
    /// Draws one of the geometry vignette rings at the near plane.
    /// The opaque ring is drawn before opaques (or the GBuffer) so the GPU skips the hidden periphery.
    /// The transparent ring draws the falloff after transparents, with or without post-processing.
    /// Both declare the same attachments as the neighbouring main pass so they merge into it.
    /// </summary>
    internal class GeometryVignettePass : ScriptableRenderPass
    {
        // Must match SEGMENT_COUNT in VignetteGeometry.shader
        const int k_SegmentCount = 64;
        const int k_VerticesPerSegment = 6;
        const int k_OpaqueShaderPass = 0;
        const int k_TransparentShaderPass = 1;
        const int k_OpaqueDeferredShaderPass = 2;

        static readonly int k_FlipSignId = Shader.PropertyToID("_VignetteGeometry_FlipSign");
        static readonly int k_FalloffFractionId = Shader.PropertyToID("_VignetteGeometry_FalloffFraction");

        // Owned by this pass only, so setting it at execute time can't affect the other ring
        readonly Material m_Material;
        readonly bool m_Transparent;

        public GeometryVignettePass(Material material, bool transparent)
        {
            m_Material = material;
            m_Transparent = transparent;
            profilingSampler = new ProfilingSampler(transparent ? "Geometry Vignette Transparent" : "Geometry Vignette Opaque");
            // BeforeRenderingGbuffer is recorded before the GBuffer pass in deferred, and before the opaque pass in forward.
            // Deferred or forward is only decided at record time, because the rendering mode can still fall back to forward after AddRenderPasses.
            renderPassEvent = transparent ? RenderPassEvent.AfterRenderingTransparents : RenderPassEvent.BeforeRenderingGbuffer;
        }

        class PassData
        {
            internal Material material;
            internal int shaderPass;
            internal VignetteParams vignette;
            internal XRPass xr;
            internal bool isActiveTargetBackBuffer;
            internal TextureHandle colorTarget;
        }

        static void ExecutePass(RasterCommandBuffer cmd, PassData data, bool yFlip)
        {
            if (data.xr.enabled && data.isActiveTargetBackBuffer)
                cmd.SetViewport(data.xr.GetViewport());

            data.vignette.Apply(data.material);
            data.material.SetFloat(k_FlipSignId, yFlip ? -1f : 1f);
            data.material.SetFloat(k_FalloffFractionId, GetFalloffFraction(data.vignette));

            cmd.DrawProcedural(Matrix4x4.identity, data.material, data.shaderPass, MeshTopology.Triangles, k_SegmentCount * k_VerticesPerSegment);
        }

        // The opaque pass records first and sets up the camera's state. The feature only enqueues the passes when the geometry vignette is active.
        static void Setup(RenderGraph renderGraph, ContextContainer frameData, GeometryVignetteData data)
        {
            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            var vignette = VolumeManager.instance.stack.GetComponent<Vignette>();
            RenderTargetInfo colorInfo = renderGraph.GetRenderTargetInfo(resourceData.activeColorTexture);

            data.vignette.Setup(vignette, colorInfo.width, colorInfo.height, cameraData.xr, VignetteMode.Geometry, vignette.mode.value);

            // The rings paint the color rather than tint the scene, so convert it like a material color to match the swatch
            if (QualitySettings.activeColorSpace == ColorSpace.Linear)
            {
                Color linearColor = vignette.color.value.linear;
                data.vignette.vignetteParams1 = new Vector4(linearColor.r, linearColor.g, linearColor.b, data.vignette.vignetteParams1.w);
            }

            // Each ring is culled separately: the band can be on screen while the opaque edge is not
            data.drawOpaqueRing = CoversScreenArea(data.vignette, 1f);
            data.drawFalloffRing = CoversScreenArea(data.vignette, 1f - GetFalloffFraction(data.vignette));
        }

        // Fraction of the ellipse covered by the falloff
        static float GetFalloffFraction(in VignetteParams vignette)
        {
            return Mathf.Clamp01(vignette.vignetteParams2.w * 0.2f);
        }

        // True when some pixel of the render target lies outside the ellipse scaled by ellipseScale (1 is the f == 0 ellipse).
        // The target's corners are mapped to the outer view's UV, like the shaders do, so this also holds for the Quad View inner pass.
        static bool CoversScreenArea(in VignetteParams vignette, float ellipseScale)
        {
            float intensity = vignette.vignetteParams2.z;
            float roundness = vignette.vignetteParams1.w;
            if (intensity <= 0f)
                return false;

#if ENABLE_VR && ENABLE_XR_MODULE
            if (vignette.hasXRCenter)
            {
                Vector4 center = vignette.vignetteXRCenter;
                Vector4 uvScales = vignette.quadViewUvScales;
                Vector4 uvOffsets = vignette.quadViewUvOffsets;
                return IsAnyCornerOutsideEllipse(new Vector2(center.x, center.y), intensity, roundness, ellipseScale,
                        new Vector2(uvScales.x, uvScales.y), new Vector2(uvOffsets.x, uvOffsets.y)) ||
                    IsAnyCornerOutsideEllipse(new Vector2(center.z, center.w), intensity, roundness, ellipseScale,
                        new Vector2(uvScales.z, uvScales.w), new Vector2(uvOffsets.z, uvOffsets.w));
            }
#endif
            return IsAnyCornerOutsideEllipse(vignette.vignetteParams2, intensity, roundness, ellipseScale, Vector2.one, Vector2.zero);
        }

        // Matches ComputeVignetteFactor in Common.hlsl: the factor is 0 outside this ellipse
        static bool IsAnyCornerOutsideEllipse(Vector2 center, float intensity, float roundness, float ellipseScale, Vector2 uvScale, Vector2 uvOffset)
        {
            float scaleX = intensity * roundness;
            float scaleY = intensity;
            for (int i = 0; i < 4; ++i)
            {
                float dx = ((i & 1) * uvScale.x + uvOffset.x - center.x) * scaleX;
                float dy = ((i >> 1) * uvScale.y + uvOffset.y - center.y) * scaleY;
                if (dx * dx + dy * dy > ellipseScale * ellipseScale)
                    return true;
            }
            return false;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            if (m_Material == null)
                return;

            GeometryVignetteData data;
            if (m_Transparent)
            {
                if (!frameData.Contains<GeometryVignetteData>())
                    return;
                data = frameData.Get<GeometryVignetteData>();
                if (!data.drawFalloffRing)
                    return;
            }
            else
            {
                data = frameData.GetOrCreate<GeometryVignetteData>();
                Setup(renderGraph, frameData, data);
                if (!data.drawOpaqueRing)
                    return;
            }

            UniversalCameraData cameraData = frameData.Get<UniversalCameraData>();
            UniversalResourceData resourceData = frameData.Get<UniversalResourceData>();
            using var builder = renderGraph.AddRasterRenderPass<PassData>(passName, out var passData, profilingSampler);

            // Same attachments as the following GBuffer or forward opaque pass so both merge into one subpass
            bool deferred = !m_Transparent && cameraData.renderer is UniversalRenderer { usesDeferredLighting: true };
            if (deferred)
            {
                var gBuffer = resourceData.gBuffer;
                for (int i = 0; i < gBuffer.Length; i++)
                    builder.SetRenderAttachment(gBuffer[i], i, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
            }
            else if (m_Transparent)
            {
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
            }
            else
            {
                builder.SetRenderAttachment(resourceData.activeColorTexture, 0, AccessFlags.Write);
                if (cameraData.renderer is UniversalRenderer { opaquePassWritesRenderingLayers: true })
                    builder.SetRenderAttachment(resourceData.renderingLayersTexture, 1, AccessFlags.Write);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
            }

            if (cameraData.xr.enabled)
            {
                bool passSupportsFoveation = cameraData.xrUniversal.canFoveateIntermediatePasses || resourceData.isActiveTargetBackBuffer;
                builder.EnableFoveatedRasterization(cameraData.xr.supportsFoveatedRendering && passSupportsFoveation);
                // GBufferPass doesn't declare multiview render regions, and they are incompatible with the Quad View inner pass
                if (!deferred && !cameraData.xr.isQuadViewInnerPass)
                    builder.SetExtendedFeatureFlags(ExtendedFeatureFlags.MultiviewRenderRegionsCompatible);
            }

            passData.material = m_Material;
            passData.shaderPass = m_Transparent ? k_TransparentShaderPass : deferred ? k_OpaqueDeferredShaderPass : k_OpaqueShaderPass;
            passData.vignette = data.vignette;
            passData.xr = cameraData.xr;
            passData.isActiveTargetBackBuffer = resourceData.isActiveTargetBackBuffer;
            passData.colorTarget = resourceData.activeColorTexture;

            builder.SetRenderFunc(static (PassData data, RasterGraphContext context) =>
                ExecutePass(context.cmd, data, RenderingUtils.IsHandleYFlipped(context, in data.colorTarget)));
        }
    }
}
