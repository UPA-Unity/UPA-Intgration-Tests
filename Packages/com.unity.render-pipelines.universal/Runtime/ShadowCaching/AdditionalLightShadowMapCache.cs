#if URP_SHADOW_CACHING
using System;
using System.Collections.Generic;
using Unity.Collections;
using UnityEngine.Experimental.Rendering;

namespace UnityEngine.Rendering.Universal
{
    internal struct AdditionalLightShadowMapCacheStats
    {
        public int culledSlices;
        public int liveSlices;
        public int renderedToCacheSlices;
        public int reusedSlices;
        public int drawnSlices;
        public int downsampledSlices;
        public int atlasRenderTargetBinds;
    }

    internal struct AdditionalLightShadowMapCacheSliceRecord
    {
        public EntityId lightId;
        public int perLightSliceIndex;
        public ShadowMapCacheSliceAction action;
        public RectInt tile;
    }

    internal struct AdditionalLightShadowMapCacheDebugLight
    {
        public EntityId lightId;
        public ShadowMapCacheSliceAction action;
        public ShadowMapCacheLiveReason liveReason;
        public int renderedFrame;
        public double renderedTime;
        public int resolution;
        public int sliceCount;
    }

    internal sealed class AdditionalLightShadowMapCacheView
    {
        ShadowMapCacheSliceAction[] m_ActionByVisibleLight = Array.Empty<ShadowMapCacheSliceAction>();
        ShadowMapCacheEntry[] m_EntryByVisibleLight = Array.Empty<ShadowMapCacheEntry>();
        bool[] m_DrawsDynamicCastersLiveByVisibleLight = Array.Empty<bool>();
        bool[] m_CachesStaticCastersOnlyByVisibleLight = Array.Empty<bool>();
        ShadowMapCacheLiveReason[] m_LiveReasonByVisibleLight = Array.Empty<ShadowMapCacheLiveReason>();
        int[] m_CacheFreeResolutionByVisibleLight = Array.Empty<int>();
        readonly List<AdditionalLightShadowMapCacheSliceRecord> m_Slices = new();
        AdditionalLightShadowMapCacheStats m_Stats;

        internal readonly List<AdditionalLightsShadowAtlasLayout.ShadowResolutionRequest> cachedShadowResolutionRequests = new();
        internal readonly List<RectInt> freeBlocks = new();

        public AdditionalLightShadowMapCache cache { get; private set; }
        public AdditionalLightShadowMapCacheStats stats => m_Stats;
        public IReadOnlyList<AdditionalLightShadowMapCacheSliceRecord> slices => m_Slices;
        public bool isOwner { get; private set; }
        public bool usesCacheAtlas { get; private set; }
        public int frameIndex { get; private set; }
        public ShadowMapCacheView viewInput { get; private set; }

        public ShadowMapCacheSliceAction GetAction(int visibleLightIndex)
        {
            return visibleLightIndex >= 0 && visibleLightIndex < m_ActionByVisibleLight.Length
                ? m_ActionByVisibleLight[visibleLightIndex]
                : ShadowMapCacheSliceAction.RenderLive;
        }

        public ShadowMapCacheEntry GetEntry(int visibleLightIndex)
        {
            return visibleLightIndex >= 0 && visibleLightIndex < m_EntryByVisibleLight.Length
                ? m_EntryByVisibleLight[visibleLightIndex]
                : null;
        }

        public ShadowMapCacheLiveReason GetLiveReason(int visibleLightIndex)
        {
            return visibleLightIndex >= 0 && visibleLightIndex < m_LiveReasonByVisibleLight.Length
                ? m_LiveReasonByVisibleLight[visibleLightIndex]
                : ShadowMapCacheLiveReason.NotCached;
        }

        public bool DrawsDynamicCastersLive(int visibleLightIndex)
        {
            return visibleLightIndex >= 0 && visibleLightIndex < m_DrawsDynamicCastersLiveByVisibleLight.Length
                && m_DrawsDynamicCastersLiveByVisibleLight[visibleLightIndex];
        }

        public bool CachesStaticCastersOnly(int visibleLightIndex)
        {
            return visibleLightIndex >= 0 && visibleLightIndex < m_CachesStaticCastersOnlyByVisibleLight.Length
                && m_CachesStaticCastersOnlyByVisibleLight[visibleLightIndex];
        }

        public int GetCacheFreeResolution(int visibleLightIndex)
        {
            return visibleLightIndex >= 0 && visibleLightIndex < m_CacheFreeResolutionByVisibleLight.Length
                ? m_CacheFreeResolutionByVisibleLight[visibleLightIndex]
                : 0;
        }

        public bool UsesCachedTile(int visibleLightIndex) => GetAction(visibleLightIndex) != ShadowMapCacheSliceAction.RenderLive && !DrawsDynamicCastersLive(visibleLightIndex);

        public int GetPointLightSliceResolution(int visibleLightIndex, int liveResolution)
        {
            return GetAction(visibleLightIndex) == ShadowMapCacheSliceAction.RenderLive ? liveResolution : GetEntry(visibleLightIndex).GetTile(0).width;
        }

        internal void Begin(AdditionalLightShadowMapCache owner, int visibleLightCount, in ShadowMapCacheView view, int frame)
        {
            cache = owner;
            isOwner = ShadowMapCacheResolver.IsOwner(view);
            frameIndex = frame;
            viewInput = view;
            usesCacheAtlas = false;
            m_Stats = default;
            m_Slices.Clear();
            cachedShadowResolutionRequests.Clear();
            freeBlocks.Clear();

            if (m_ActionByVisibleLight.Length < visibleLightCount)
            {
                m_ActionByVisibleLight = new ShadowMapCacheSliceAction[visibleLightCount];
                m_EntryByVisibleLight = new ShadowMapCacheEntry[visibleLightCount];
                m_DrawsDynamicCastersLiveByVisibleLight = new bool[visibleLightCount];
                m_CachesStaticCastersOnlyByVisibleLight = new bool[visibleLightCount];
                m_LiveReasonByVisibleLight = new ShadowMapCacheLiveReason[visibleLightCount];
                m_CacheFreeResolutionByVisibleLight = new int[visibleLightCount];
            }

            Array.Clear(m_ActionByVisibleLight, 0, m_ActionByVisibleLight.Length);
            Array.Clear(m_EntryByVisibleLight, 0, m_EntryByVisibleLight.Length);
            Array.Clear(m_DrawsDynamicCastersLiveByVisibleLight, 0, m_DrawsDynamicCastersLiveByVisibleLight.Length);
            Array.Clear(m_CachesStaticCastersOnlyByVisibleLight, 0, m_CachesStaticCastersOnlyByVisibleLight.Length);
            Array.Fill(m_LiveReasonByVisibleLight, ShadowMapCacheLiveReason.NotCached);
            Array.Clear(m_CacheFreeResolutionByVisibleLight, 0, m_CacheFreeResolutionByVisibleLight.Length);
        }

        internal void SetCacheFreeResolution(int visibleLightIndex, int resolution)
        {
            m_CacheFreeResolutionByVisibleLight[visibleLightIndex] = resolution;
        }

        internal void Set(int visibleLightIndex, ShadowMapCacheSliceAction action, ShadowMapCacheEntry entry, bool cachesDynamicShadows, ShadowMapCacheLiveReason liveReason)
        {
            m_ActionByVisibleLight[visibleLightIndex] = action;
            m_LiveReasonByVisibleLight[visibleLightIndex] = liveReason;
            m_EntryByVisibleLight[visibleLightIndex] = action == ShadowMapCacheSliceAction.RenderLive ? null : entry;
            m_DrawsDynamicCastersLiveByVisibleLight[visibleLightIndex] = action != ShadowMapCacheSliceAction.RenderLive && !cachesDynamicShadows;
            m_CachesStaticCastersOnlyByVisibleLight[visibleLightIndex] = action != ShadowMapCacheSliceAction.RenderLive && !cachesDynamicShadows;
            usesCacheAtlas |= action != ShadowMapCacheSliceAction.RenderLive;
        }

        internal void RenderLive(int visibleLightIndex)
        {
            m_ActionByVisibleLight[visibleLightIndex] = ShadowMapCacheSliceAction.RenderLive;
            m_EntryByVisibleLight[visibleLightIndex] = null;
            m_DrawsDynamicCastersLiveByVisibleLight[visibleLightIndex] = false;
            m_CachesStaticCastersOnlyByVisibleLight[visibleLightIndex] = false;
        }

        internal void UseCachedTileOnly(int visibleLightIndex)
        {
            m_DrawsDynamicCastersLiveByVisibleLight[visibleLightIndex] = false;
        }

        internal void SetLiveReason(int visibleLightIndex, ShadowMapCacheLiveReason liveReason)
        {
            m_LiveReasonByVisibleLight[visibleLightIndex] = liveReason;
        }

        internal void RecordSlice(EntityId lightId, int perLightSliceIndex, ShadowMapCacheSliceAction action, RectInt tile)
        {
            m_Slices.Add(new AdditionalLightShadowMapCacheSliceRecord
            {
                lightId = lightId,
                perLightSliceIndex = perLightSliceIndex,
                action = action,
                tile = tile,
            });

            switch (action)
            {
                case ShadowMapCacheSliceAction.RenderLive: ++m_Stats.liveSlices; break;
                case ShadowMapCacheSliceAction.RenderToCache: ++m_Stats.renderedToCacheSlices; break;
                case ShadowMapCacheSliceAction.Reuse: ++m_Stats.reusedSlices; break;
            }
        }

        internal void RecordCulledSlices(int count)
        {
            m_Stats.culledSlices += count;
        }

        internal void RecordDrawnSlice()
        {
            ++m_Stats.drawnSlices;
        }

        internal void RecordDownsampledSlices(int count)
        {
            m_Stats.downsampledSlices += count;
        }

        internal void RecordAtlasRenderTargetBind()
        {
            ++m_Stats.atlasRenderTargetBinds;
        }
    }

    internal sealed class AdditionalLightShadowMapCache : IDisposable
    {
        const string k_AtlasName = "_AdditionalLightsShadowMapCacheAtlas";
        internal const int k_MinBlockSize = 16;
        internal const int k_ContentViewLostAfterFrames = 60;
        internal const string k_UnmatchedBeginFrameMessage = "AdditionalLightShadowMapCache.BeginFrame cannot start a new frame while the previous frame is open. Call EndFrame once for each BeginFrame call.";
        internal const string k_UnmatchedEndFrameMessage = "AdditionalLightShadowMapCache.EndFrame was called without a matching BeginFrame.";
        internal const string k_DisposedInsideFrameMessage = "Do not dispose AdditionalLightShadowMapCache while a frame is open. Call EndFrame once for each BeginFrame call.";

        readonly ShadowMapCache m_State = new();
        readonly ShadowMapCacheAtlas m_Atlas = new();
        const int k_MinLightInputCapacity = 4;
        ShadowMapCacheLight[] m_LightInputs = Array.Empty<ShadowMapCacheLight>();
        int m_LightInputCount;
        readonly List<Light> m_InputLights = new();
        readonly List<Light> m_LightsWithViewFrustumCasterCullingSuspended = new();
        readonly HashSet<EntityId> m_LightsWaitingForCasterCulling = new();
        readonly Dictionary<EntityId, ShadowMapCacheView> m_ContentViews = new();
        readonly Dictionary<EntityId, int> m_LastResolvedFrameByView = new();
        readonly List<EntityId> m_DestroyedViews = new();
        readonly List<ShadowMapCacheLightDecision> m_Decisions = new();
        readonly AdditionalLightShadowMapCacheView m_View = new();
        readonly List<AdditionalLightShadowMapCacheDebugLight> m_OwnerViewLights = new();
        readonly Dictionary<EntityId, double> m_RenderedTimeByLight = new();
        readonly Dictionary<EntityId, int> m_RenderedFrameByLight = new();
        readonly Dictionary<EntityId, int> m_CacheFreeScaleByLight = new();
        long m_OwnerViewLiveTexels;
        int m_LastScreenOwnerFrame = int.MinValue;
        bool m_ViewDescribesOwner;
        Material m_DownsampleMaterial;
        readonly List<EntityId> m_RemovedLights = new();
        readonly IReadOnlyList<UniversalAdditionalLightData> m_Lights;
        int m_FrameIndex;
        double m_FrameTime;
        int m_FrameDepth;

        public AdditionalLightShadowMapCache(IReadOnlyList<UniversalAdditionalLightData> lights)
        {
            m_Lights = lights;
        }

        internal bool isFrameOpen => m_FrameDepth > 0;
        internal bool isDisposed { get; private set; }
        internal ShadowMapCache state => m_State;
        internal ShadowMapCacheAtlas atlas => m_Atlas;
        internal Material downsampleMaterial => m_DownsampleMaterial;
        internal IReadOnlyList<ShadowMapCacheLightDecision> decisions => m_Decisions;
        internal AdditionalLightShadowMapCacheView lastView => m_View;
        internal int trackedViewCount => m_LastResolvedFrameByView.Count;
        internal IReadOnlyList<AdditionalLightShadowMapCacheDebugLight> ownerViewLights => m_OwnerViewLights;
        internal int renderedTimeLightCount => m_RenderedTimeByLight.Count;
        internal int ownerViewFrameIndex { get; private set; }
        internal AdditionalLightShadowMapCacheStats ownerViewStats { get; private set; }
        internal double ownerViewTime { get; private set; }
        internal Func<double> clock { get; set; } = () => Time.realtimeSinceStartupAsDouble;

        internal static GraphicsFormat GetAtlasDepthStencilFormat(DepthBits depthBits) => ShadowUtils.GetShadowmapDepthStencilFormat(depthBits, false);

        public void BeginFrame(int frameIndex, UniversalRenderPipelineAsset asset)
        {
            Debug.Assert(m_FrameDepth == 0 || frameIndex == m_FrameIndex, k_UnmatchedBeginFrameMessage);
            if (m_FrameDepth == 0)
                Plan(frameIndex, asset);
            ++m_FrameDepth;
        }

        public void EndFrame()
        {
            Debug.Assert(m_FrameDepth > 0, k_UnmatchedEndFrameMessage);
            if (m_FrameDepth == 0)
                return;
            if (--m_FrameDepth == 0)
                RestoreViewFrustumCasterCulling();
        }

        void Plan(int frameIndex, UniversalRenderPipelineAsset asset)
        {
            m_FrameIndex = frameIndex;
            m_FrameTime = clock();
            m_LightInputCount = 0;
            m_InputLights.Clear();
            PruneDestroyedViews();

            if (asset != null && asset.supportsAdditionalLightShadows)
            {
                bool canDownsample = CanDownsample();
                for (int i = 0; i < m_Lights.Count; ++i)
                {
                    int cacheFreeScale = CacheFreeScaleOf(m_Lights[i]);
                    if (cacheFreeScale == 0)
                        continue;
                    if (TryBuildLightInput(m_Lights[i], asset, out ShadowMapCacheLight input, cacheFreeScale))
                    {
                        input.downsamplesWhenShrinking = canDownsample;
                        if (m_LightInputCount == m_LightInputs.Length)
                            Array.Resize(ref m_LightInputs, Math.Max(k_MinLightInputCapacity, m_LightInputs.Length * 2));
                        m_LightInputs[m_LightInputCount++] = input;
                        m_InputLights.Add(m_Lights[i].light);
                    }
                }
            }

            if (m_LightInputCount == 0)
            {
                if (m_State.entryCount > 0)
                    ShadowMapCacheManager.Update(new ShadowMapCacheFrame { frameIndex = frameIndex, atlasSize = m_State.atlasSize, atlasGeneration = m_State.atlasGeneration }, ReadOnlySpan<ShadowMapCacheLight>.Empty, m_State, m_Decisions);
                ForgetRenderedTimesOfRemovedEntries();
                ForgetCacheFreeScalesOfRemovedLights();
                m_Decisions.Clear();
                m_Atlas.Release();
                return;
            }

            int atlasSize = GetAtlasSize(asset);
            FilterMode filterMode = ShadowUtils.m_ForceShadowPointSampling ? FilterMode.Point : FilterMode.Bilinear;
            m_Atlas.EnsureAllocated(atlasSize, GetAtlasDepthStencilFormat(asset.additionalLightsShadowmapDepthBits), filterMode, k_AtlasName);

            var frame = new ShadowMapCacheFrame
            {
                frameIndex = frameIndex,
                atlasSize = atlasSize,
                atlasGeneration = m_Atlas.generation,
                budgetTexels = Math.Max(0, (long)atlasSize * atlasSize - m_OwnerViewLiveTexels),
                minBlockSize = k_MinBlockSize,
            };
            ShadowMapCacheManager.Update(frame, new ReadOnlySpan<ShadowMapCacheLight>(m_LightInputs, 0, m_LightInputCount), m_State, m_Decisions);
            WidenTheFacesOfShrinkingPointLights(asset);
            ForgetRenderedTimesOfRemovedEntries();
            ForgetCacheFreeScalesOfRemovedLights();
            SuspendViewFrustumCasterCullingOfLightsToRender();
        }

        void WidenTheFacesOfShrinkingPointLights(UniversalRenderPipelineAsset asset)
        {
            GraphicsSettings.TryGetRenderPipelineSettings<URPShadowBiasSettings>(out var shadowBiasSettings);
            ShadowNormalBiasMode normalBiasMode = ShadowUtils.GetConfiguredNormalBiasMode(shadowBiasSettings);
            foreach (ShadowMapCacheEntry entry in m_State.entries)
            {
                if (!entry.downsamplePending || entry.sliceCount != ShadowUtils.GetPunctualLightShadowSlicesCount(LightType.Point))
                    continue;
                if (Resources.EntityIdToObject(entry.lightId) is not Light light || !light.TryGetComponent(out UniversalAdditionalLightData lightData))
                    continue;

                float normalBias = UniversalRenderPipeline.GetAdditionalLightShadowBias(light, lightData, asset).y;
                float fovBias = ShadowUtils.GetPointLightShadowFrustumFovBias(light, entry.resolution, normalBias, normalBiasMode, asset.supportsSoftShadows, asset.additionalLightsSoftShadowKernelRadiusPercent, asset);
                float cotangent = 1.0f / Mathf.Tan(0.5f * Mathf.Deg2Rad * (90.0f + fovBias));
                for (int i = 0; i < entry.sliceCount; ++i)
                {
                    ShadowMapCacheSlice slice = entry.downsampleSourceSlices[i];
                    slice.projectionMatrix.m00 = cotangent;
                    slice.projectionMatrix.m11 = cotangent;
                    slice.shadowMapTransform = ShadowUtils.GetShadowTransform(slice.projectionMatrix, slice.viewMatrix);
                    entry.slices[i] = slice;
                }
            }
        }

        internal static float GetSlopeScaleDepthBias(EntityId lightId, int shadowResolution, ShadowDepthBiasMode depthBiasMode, UniversalRenderPipelineAsset asset)
        {
            if (asset == null || Resources.EntityIdToObject(lightId) is not Light light || !light.TryGetComponent(out UniversalAdditionalLightData lightData))
                return 0.0f;

            if (depthBiasMode != ShadowDepthBiasMode.SlopeScale)
                return ShadowUtils.GetSlopeScaleDepthBias(0.0f, depthBiasMode, 1.0f);

            float normalizedSlopeScale = UniversalRenderPipeline.GetAdditionalLightShadowBias(light, lightData, asset).x;
            float softShadowKernelRadius = ShadowUtils.GetSoftShadowBiasKernelRadius(light, asset.supportsSoftShadows, asset.additionalLightsSoftShadowKernelRadiusPercent, shadowResolution, asset);
            return ShadowUtils.GetSlopeScaleDepthBias(normalizedSlopeScale, depthBiasMode, softShadowKernelRadius);
        }

        bool CanDownsample()
        {
            if (m_DownsampleMaterial == null && GraphicsSettings.TryGetRenderPipelineSettings<ShadowMapCacheRuntimeResources>(out var resources)
                && resources.downsamplePS != null && resources.downsamplePS.isSupported)
                m_DownsampleMaterial = CoreUtils.CreateEngineMaterial(resources.downsamplePS);
            return m_DownsampleMaterial != null;
        }

        int CacheFreeScaleOf(UniversalAdditionalLightData lightData)
        {
            Light light = lightData != null ? lightData.light : null;
            return light != null && m_CacheFreeScaleByLight.TryGetValue(light.GetEntityId(), out int scale) ? scale : 1;
        }

        void RestoreViewFrustumCasterCulling()
        {
            foreach (Light light in m_LightsWithViewFrustumCasterCullingSuspended)
            {
                if (light != null)
                    light.useViewFrustumForShadowCasterCull = true;
            }
            m_LightsWithViewFrustumCasterCullingSuspended.Clear();
        }

        void SuspendViewFrustumCasterCullingOfLightsToRender()
        {
            m_ContentViews.Clear();
            foreach (Light light in m_InputLights)
            {
                if (!m_State.TryGetEntry(light.GetEntityId(), out ShadowMapCacheEntry entry) || entry == null || !entry.hasSlot || entry.lightVolumeChangedInLastUpdate)
                    continue;
                if (entry.contentValid && !entry.refreshRequested && entry.staleSliceMask == 0 && !ContentViewMustRenderAgain(entry) && !m_LightsWaitingForCasterCulling.Contains(light.GetEntityId()))
                    continue;
                if (!light.useViewFrustumForShadowCasterCull)
                    continue;

                light.useViewFrustumForShadowCasterCull = false;
                m_LightsWithViewFrustumCasterCullingSuspended.Add(light);
            }
            m_LightsWaitingForCasterCulling.Clear();
        }

        bool ContentViewMustRenderAgain(ShadowMapCacheEntry entry)
        {
            if (!m_ContentViews.TryGetValue(entry.contentViewId, out ShadowMapCacheView view))
            {
                if (IsContentViewLost(entry.contentViewId, out Camera camera))
                {
                    m_LastResolvedFrameByView.Remove(entry.contentViewId);
                    m_State.InvalidateContentRenderedBy(entry.contentViewId);
                    return true;
                }
                view = new ShadowMapCacheView
                {
                    viewId = entry.contentViewId,
                    cullingMask = camera.cullingMask,
                };
                m_ContentViews.Add(entry.contentViewId, view);
            }
            return ShadowMapCacheResolver.MustRenderToCache(view, entry);
        }

        void PruneDestroyedViews()
        {
            m_DestroyedViews.Clear();
            foreach (KeyValuePair<EntityId, int> view in m_LastResolvedFrameByView)
            {
                if (Resources.EntityIdToObject(view.Key) == null)
                    m_DestroyedViews.Add(view.Key);
            }
            foreach (EntityId viewId in m_DestroyedViews)
            {
                m_LastResolvedFrameByView.Remove(viewId);
            }
        }

        bool IsContentViewLost(EntityId viewId, out Camera camera)
        {
            camera = Resources.EntityIdToObject(viewId) as Camera;
            if (camera == null)
                return true;
            return m_LastResolvedFrameByView.TryGetValue(viewId, out int lastResolvedFrame) && m_FrameIndex - lastResolvedFrame > k_ContentViewLostAfterFrames;
        }

        public AdditionalLightShadowMapCacheView ResolveCamera(UniversalCameraData cameraData, UniversalLightData lightData, UniversalShadowData shadowData)
        {
            if (m_ViewDescribesOwner)
                ownerViewStats = m_View.stats;
            ShadowMapCacheView viewInput = BuildViewInput(cameraData, shadowData, m_Atlas);
            NativeArray<VisibleLight> visibleLights = lightData.visibleLights;
            m_View.Begin(this, visibleLights.Length, viewInput, m_FrameIndex);
            if (ShadowMapCacheResolver.IsOwner(viewInput))
                m_LastResolvedFrameByView[viewInput.viewId] = m_FrameIndex;
            bool sizesTiles = ClaimsTileSizing(viewInput);
            m_ViewDescribesOwner = sizesTiles;

            bool usesCachedTiles = m_State.entryCount != 0 && m_Atlas.isAllocated;
            bool resizesDroppedLights = sizesTiles && m_CacheFreeScaleByLight.Count != 0;
            if ((usesCachedTiles || resizesDroppedLights) && shadowData.supportsAdditionalLightShadows)
            {
                RecordCacheFreeResolutions(cameraData, lightData, shadowData);
                ResolveLights(viewInput, lightData, shadowData, sizesTiles);
                if (sizesTiles)
                    m_OwnerViewLiveTexels = LiveTexelsOf(lightData);
            }

            if (sizesTiles)
                RecordOwnerViewLights(lightData);

            return m_View;
        }

        bool ClaimsTileSizing(in ShadowMapCacheView viewInput)
        {
            if (!ShadowMapCacheResolver.IsOwner(viewInput))
                return false;
            if (!viewInput.rendersToTexture)
                m_LastScreenOwnerFrame = m_FrameIndex;
            return !viewInput.rendersToTexture || m_FrameIndex > m_LastScreenOwnerFrame + 1;
        }

        void RecordCacheFreeResolutions(UniversalCameraData cameraData, UniversalLightData lightData, UniversalShadowData shadowData)
        {
            shadowData.additionalLightShadowMapCacheView = null;
            var cacheFreeLayout = new AdditionalLightsShadowAtlasLayout(lightData, shadowData, cameraData);
            for (int visibleLightIndex = 0; visibleLightIndex < lightData.visibleLights.Length; ++visibleLightIndex)
            {
                if (cacheFreeLayout.HasSpaceForLight(visibleLightIndex))
                    m_View.SetCacheFreeResolution(visibleLightIndex, cacheFreeLayout.GetSliceShadowResolutionRequest(visibleLightIndex, 0).allocatedResolution);
            }
        }

        long LiveTexelsOf(UniversalLightData lightData)
        {
            long texels = 0;
            NativeArray<VisibleLight> visibleLights = lightData.visibleLights;
            for (int visibleLightIndex = 0; visibleLightIndex < visibleLights.Length; ++visibleLightIndex)
            {
                int resolution = m_View.GetCacheFreeResolution(visibleLightIndex);
                if (resolution == 0)
                    continue;
                Light light = visibleLights[visibleLightIndex].light;
                bool cachesEveryCaster = m_State.TryGetEntry(light.GetEntityId(), out _) && (!light.TryGetComponent(out UniversalAdditionalLightData additionalLightData) || additionalLightData.cacheDynamicShadows);
                if (!cachesEveryCaster)
                    texels += (long)resolution * resolution * ShadowUtils.GetPunctualLightShadowSlicesCount(visibleLights[visibleLightIndex].lightType);
            }
            return texels;
        }

        void ResolveLights(in ShadowMapCacheView viewInput, UniversalLightData lightData, UniversalShadowData shadowData, bool sizesTiles)
        {
            NativeArray<VisibleLight> visibleLights = lightData.visibleLights;
            for (int visibleLightIndex = 0; visibleLightIndex < visibleLights.Length; ++visibleLightIndex)
            {
                if (visibleLightIndex == lightData.mainLightIndex)
                    continue;

                Light light = visibleLights[visibleLightIndex].light;
                if (light == null)
                    continue;

                EntityId lightId = light.GetEntityId();
                m_State.TryGetEntry(lightId, out ShadowMapCacheEntry entry);
                int cacheFreeResolution = m_View.GetCacheFreeResolution(visibleLightIndex);
                if (sizesTiles && (entry != null || m_CacheFreeScaleByLight.ContainsKey(lightId)))
                    m_CacheFreeScaleByLight[lightId] = cacheFreeResolution > 0 ? Math.Max(1, shadowData.resolution[visibleLightIndex] / cacheFreeResolution) : 0;
                if (entry == null)
                    continue;
                entry.lastVisibleFrame = m_FrameIndex;
                if (entry.hasSlot && (cacheFreeResolution == 0 || entry.resolution != GetCachedResolution(cacheFreeResolution, entry.sliceCount, shadowData.additionalLightsShadowmapWidth)))
                {
                    m_View.SetLiveReason(visibleLightIndex, ShadowMapCacheLiveReason.ResolutionDiffers);
                    continue;
                }

                if (entry.lightVolumeHash != ComputeLightVolumeHash(light))
                {
                    m_View.SetLiveReason(visibleLightIndex, ShadowMapCacheLiveReason.LightChanged);
                    continue;
                }

                ShadowMapCacheSliceAction action = ShadowMapCacheResolver.Resolve(viewInput, entry);
                ShadowMapCacheLiveReason liveReason = action == ShadowMapCacheSliceAction.RenderLive ? ShadowMapCacheResolver.GetLiveReason(viewInput, entry) : ShadowMapCacheLiveReason.None;
                if (action == ShadowMapCacheSliceAction.RenderToCache && light.useViewFrustumForShadowCasterCull)
                {
                    action = ShadowMapCacheSliceAction.RenderLive;
                    liveReason = ShadowMapCacheLiveReason.CullingPending;
                    m_LightsWaitingForCasterCulling.Add(light.GetEntityId());
                }
                bool cachesDynamicShadows = !light.TryGetComponent(out UniversalAdditionalLightData additionalLightData) || additionalLightData.cacheDynamicShadows;
                m_View.Set(visibleLightIndex, action, entry, cachesDynamicShadows, liveReason);
            }
        }

        void RecordOwnerViewLights(UniversalLightData lightData)
        {
            m_OwnerViewLights.Clear();
            ownerViewFrameIndex = m_FrameIndex;
            ownerViewTime = m_FrameTime;
            NativeArray<VisibleLight> visibleLights = lightData.visibleLights;
            for (int visibleLightIndex = 0; visibleLightIndex < visibleLights.Length; ++visibleLightIndex)
            {
                if (visibleLightIndex == lightData.mainLightIndex)
                    continue;

                Light light = visibleLights[visibleLightIndex].light;
                if (light == null || light.shadows == LightShadows.None)
                    continue;

                EntityId lightId = light.GetEntityId();
                m_State.TryGetEntry(lightId, out ShadowMapCacheEntry entry);
                m_RenderedTimeByLight.TryGetValue(lightId, out double renderedTime);
                m_OwnerViewLights.Add(new AdditionalLightShadowMapCacheDebugLight
                {
                    lightId = lightId,
                    action = m_View.GetAction(visibleLightIndex),
                    liveReason = m_View.GetLiveReason(visibleLightIndex),
                    renderedFrame = m_RenderedFrameByLight.TryGetValue(lightId, out int renderedFrame) ? renderedFrame : -1,
                    renderedTime = renderedTime,
                    resolution = entry?.resolution ?? 0,
                    sliceCount = entry?.sliceCount ?? 0,
                });
            }
        }

        internal void Commit(EntityId lightId, in ShadowMapCacheView view, ReadOnlySpan<ShadowMapCacheSlice> slices)
        {
            bool commits = m_Atlas.generation == m_State.atlasGeneration
                && m_State.TryGetEntry(lightId, out ShadowMapCacheEntry entry)
                && entry.hasSlot
                && slices.Length == entry.sliceCount;
            m_State.Commit(lightId, slices, view, m_Atlas.generation);
            if (!commits)
                return;
            m_RenderedFrameByLight[lightId] = m_FrameIndex;
            m_RenderedTimeByLight[lightId] = m_FrameTime;
            if (ownerViewFrameIndex == m_FrameIndex)
                RecordOwnerViewRender(lightId);
        }

        void RecordOwnerViewRender(EntityId lightId)
        {
            for (int i = 0; i < m_OwnerViewLights.Count; ++i)
            {
                AdditionalLightShadowMapCacheDebugLight light = m_OwnerViewLights[i];
                if (light.lightId != lightId)
                    continue;
                light.renderedFrame = m_FrameIndex;
                light.renderedTime = m_FrameTime;
                m_OwnerViewLights[i] = light;
                return;
            }
        }

        void ForgetRenderedTimesOfRemovedEntries()
        {
            foreach (EntityId lightId in m_RenderedTimeByLight.Keys)
            {
                if (!m_State.TryGetEntry(lightId, out _))
                    m_RemovedLights.Add(lightId);
            }
            foreach (EntityId lightId in m_RemovedLights)
            {
                m_RenderedTimeByLight.Remove(lightId);
                m_RenderedFrameByLight.Remove(lightId);
            }
            m_RemovedLights.Clear();
        }

        void ForgetCacheFreeScalesOfRemovedLights()
        {
            foreach (KeyValuePair<EntityId, int> scale in m_CacheFreeScaleByLight)
            {
                if (Resources.EntityIdToObject(scale.Key) == null || (scale.Value != 0 && !m_State.TryGetEntry(scale.Key, out _)))
                    m_RemovedLights.Add(scale.Key);
            }
            foreach (EntityId lightId in m_RemovedLights)
                m_CacheFreeScaleByLight.Remove(lightId);
            m_RemovedLights.Clear();
        }

        internal static ShadowMapCacheView BuildViewInput(UniversalCameraData cameraData, UniversalShadowData shadowData, ShadowMapCacheAtlas atlas)
        {
            bool stencil = (cameraData.renderer as UniversalRenderer)?.shadowmapStencil ?? false;
            bool quadViewOverlayCamera = shadowData.shadowMapCachingEnabled && cameraData.xrUniversal != null && cameraData.xrUniversal.stackCameraIndex > 0;
            bool atlasCompatible = atlas.isAllocated
                && !quadViewOverlayCamera
                && shadowData.additionalLightsShadowmapWidth == atlas.size
                && ShadowUtils.GetShadowmapDepthStencilFormat(shadowData.additionalLightsShadowmapDepthBits, stencil) == atlas.depthStencilFormat;

            return ShadowMapCacheInputs.BuildView(cameraData, atlasCompatible);
        }

        internal static bool TryBuildLightInput(UniversalAdditionalLightData lightData, UniversalRenderPipelineAsset asset, out ShadowMapCacheLight input, int cacheFreeScale = 1)
        {
            input = default;
            if (lightData == null || !lightData.usesCachedShadows)
                return false;

            Light light = lightData.light;
            if (!ShadowMapCacheInputs.CastsRealtimeShadows(light))
                return false;

            LightType lightType = light.type;
            if (lightType != LightType.Spot && lightType != LightType.Point)
                return false;

            int sliceCount = ShadowUtils.GetPunctualLightShadowSlicesCount(lightType);
            int requestedResolution = UniversalRenderPipeline.GetAdditionalLightShadowResolution(light, lightData, asset);
            input = new ShadowMapCacheLight
            {
                lightId = light.GetEntityId(),
                sliceCount = sliceCount,
                resolution = GetCachedResolution(requestedResolution / cacheFreeScale, sliceCount, GetAtlasSize(asset)),
                lightVolumeHash = ComputeLightVolumeHash(light),
                shadowSettingsHash = ShadowMapCacheInputs.ComputeShadowSettingsHash(light, lightData, asset, asset.supportsSoftShadows),
                requestCount = lightData.shadowRenderingRequestCount,
                cullingMask = light.cullingMask,
                boundsRequests = lightType == LightType.Point ? lightData.shadowBoundsRequests : null,
            };
            return true;
        }

        internal static int GetAtlasSize(UniversalRenderPipelineAsset asset)
        {
            return Math.Min(asset.additionalLightsShadowmapResolution, PlatformAutoDetect.maxSupportedShadowAtlasResolution);
        }

        internal static int GetCachedResolution(int requestedResolution, int sliceCount, int atlasSize)
        {
            int powerOfTwoResolution = Mathf.Max(requestedResolution, 1);
            if (!Mathf.IsPowerOfTwo(powerOfTwoResolution))
                powerOfTwoResolution = Mathf.NextPowerOfTwo(powerOfTwoResolution) / 2;
            return ShadowMapCacheAtlasAllocator.GetResolutionWithinBudget(powerOfTwoResolution, sliceCount, (long)atlasSize * atlasSize, k_MinBlockSize);
        }

        internal static Hash128 ComputeLightVolumeHash(Light light)
        {
            Transform transform = light.transform;
            Vector3 position = transform.position;
            var hash = new Hash128();
            hash.Append((int)light.type);
            hash.Append(ref position);
            if (light.type == LightType.Spot)
            {
                Quaternion rotation = transform.rotation;
                hash.Append(ref rotation);
                hash.Append(light.spotAngle);
            }
            hash.Append(light.range);
            hash.Append(light.shadowNearPlane);
            return hash;
        }

        public void Dispose()
        {
            Debug.Assert(m_FrameDepth == 0, k_DisposedInsideFrameMessage);
            RestoreViewFrustumCasterCulling();
            CoreUtils.Destroy(m_DownsampleMaterial);
            m_DownsampleMaterial = null;
            m_Atlas.Dispose();
            isDisposed = true;
        }
    }
}
#endif
