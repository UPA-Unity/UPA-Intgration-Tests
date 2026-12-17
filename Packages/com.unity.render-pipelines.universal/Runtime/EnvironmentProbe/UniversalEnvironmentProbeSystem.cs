#if DYNAMIC_AMBIENT_PROBE
using System;
using UnityEngine.Experimental.Rendering;
using UnityEngine.SceneManagement;

namespace UnityEngine.Rendering.Universal
{
    internal class UniversalEnvironmentProbeSystem : IDisposable
    {
        private const int k_DefaultCaptureResolution = 32;
        private const int k_CaptureResolutionRequestLifetimeFrames = 2;

        private readonly CubemapRender _capture;
        private readonly DynamicAmbientProbe _probe;
        private int _lastConvolvedHash = Int32.MaxValue;
        private float _lastConvolvedIntensityMultiplier;
        private SphericalHarmonicsL2 _lastCustomProbe;
        private bool _customProbeUploaded;
        private SphericalHarmonicsL2 _latestCPUProbe;
        private bool _hasCPUProbe;
        private SphericalHarmonicsL2 _finalProbeWithIntensity;
        private bool _initialUpdatePending = true;
        private bool _hasRenderSettingsProbe;
        private Scene _renderSettingsProbeScene;
        private bool _completeReadbackNow;
        private int _requestedCaptureResolution;
        private int _captureResolutionRequestFrame = -k_CaptureResolutionRequestLifetimeFrames - 1;

        private readonly CubemapRender _reflectionCapture;
        private readonly GGXCubemapConvolution _reflectionFilter;
        private RenderTexture _filteredReflection;
        private int _lastFilteredHash = Int32.MaxValue;
        private CubemapRender _lastFilteredCapture;
        private bool _reflectionSharesAmbientCapture;
        private bool _ownsPublishedReflection;
        private Texture _publishedReflection;
        private float _publishedReflectionIntensity;

        public bool CompletesReadbackNow => _completeReadbackNow;

        public Texture EnvironmentCubemap => _capture.GetCubemap();
        public int EnvironmentContentHash => _capture.Hash;
        public float EnvironmentIntensityMultiplier { get; private set; } = 1.0f;
        public GraphicsBuffer AmbientProbeBuffer => _probe.PackedSHBuffer;
        public int AmbientProbeVersion => _probe.PackedSHBufferVersion;

        internal Texture ReflectionCaptureCubemap => (_reflectionSharesAmbientCapture ? _capture : _reflectionCapture).GetCubemap();
        internal bool ReflectionSharesAmbientCapture => _reflectionSharesAmbientCapture;
        internal RenderTexture FilteredReflection => _filteredReflection;

        internal bool TryGetConvolvedProbe(out SphericalHarmonicsL2 probe)
        {
            probe = _latestCPUProbe;
            return _hasCPUProbe;
        }

        internal enum AmbientSource
        {
            CustomProbe,
            Capture,
        }

        internal enum ReflectionSource
        {
            CustomOverride,
            RenderSettingsCustom,
            None,
            Skybox,
        }

        internal struct FrameState
        {
            public UniversalEnvironmentProbe.UpdateMode updateMode;
            public int timeSlicedFacesPerFrame;
            public bool updateRequested;
            public bool initialUpdatePending;
            public bool renderSettingsProbeInActiveScene;
            public bool renderSettingsProbeReplaced;
            public AmbientMode ambientMode;
            public bool hasSkybox;
            public bool hasCustomReflection;
            public DefaultReflectionMode defaultReflectionMode;
            public int reflectionResolution;
            public int defaultReflectionResolution;
            public int requestedCaptureResolution;
        }

        internal struct UpdatePlan
        {
            public bool invalidateCaptures;
            public bool updateAllowed;
            public int maxFacesPerCall;
            public AmbientSource ambientSource;
            public int ambientCaptureResolution;
            public bool completeReadbackOnConvolve;
            public ReflectionSource reflectionSource;
            public int reflectionCaptureResolution;
            public bool reflectionSharesAmbientCapture;
        }

        internal static UpdatePlan PlanUpdate(in FrameState state)
        {
            var plan = new UpdatePlan();
            plan.invalidateCaptures = state.updateRequested || state.renderSettingsProbeReplaced;
            plan.updateAllowed = state.updateMode != UniversalEnvironmentProbe.UpdateMode.OnDemand || state.initialUpdatePending || plan.invalidateCaptures;
            plan.maxFacesPerCall = state.updateMode == UniversalEnvironmentProbe.UpdateMode.TimeSliced ? state.timeSlicedFacesPerFrame : 6;
            plan.ambientSource = state.ambientMode == AmbientMode.Custom ? AmbientSource.CustomProbe : AmbientSource.Capture;
            plan.completeReadbackOnConvolve = !state.renderSettingsProbeInActiveScene || state.renderSettingsProbeReplaced;

            if (state.hasCustomReflection)
                plan.reflectionSource = ReflectionSource.CustomOverride;
            else if (state.defaultReflectionMode == DefaultReflectionMode.Custom)
                plan.reflectionSource = ReflectionSource.RenderSettingsCustom;
            else if (!state.hasSkybox)
                plan.reflectionSource = ReflectionSource.None;
            else
                plan.reflectionSource = ReflectionSource.Skybox;

            int reflectionResolution = state.reflectionResolution != 0 ? state.reflectionResolution : state.defaultReflectionResolution;
            plan.reflectionCaptureResolution = Mathf.Max(GGXCubemapConvolution.MinSourceResolution, reflectionResolution);

            bool skyboxAmbient = state.ambientMode == AmbientMode.Skybox;
            int sharedResolution = plan.reflectionSource == ReflectionSource.Skybox && skyboxAmbient ? plan.reflectionCaptureResolution : 0;
            plan.ambientCaptureResolution = Math.Max(Math.Max(k_DefaultCaptureResolution, sharedResolution), state.requestedCaptureResolution);
            plan.reflectionSharesAmbientCapture = skyboxAmbient && plan.reflectionCaptureResolution == plan.ambientCaptureResolution;
            return plan;
        }

        public UniversalEnvironmentProbeSystem(DynamicAmbientProbeResources ambientResources, GGXCubemapConvolution reflectionFilter)
        {
            _reflectionFilter = reflectionFilter;
            GraphicsFormat captureFormat = FilterableHDRFormat();
            _capture = new CubemapRender(ambientResources.skyBoxMesh, ambientResources.sixFaceSkyBoxMesh, ambientResources.solidColorShader, mipmappedCapture: true, captureFormat, reflectionFilter.RecordSourceMips);
            _probe = new DynamicAmbientProbe(
                ambientResources.convolutionShader,
                ambientResources.packedProbeCopyShader,
                DynamicAmbientProbe.GPUCopySupported(ambientResources.packedProbeCopyShader),
                captureFormat);

            _reflectionCapture = new CubemapRender(ambientResources.skyBoxMesh, ambientResources.sixFaceSkyBoxMesh, ambientResources.solidColorShader, mipmappedCapture: true, captureFormat, reflectionFilter.RecordSourceMips);
        }

        internal static GGXCubemapConvolution CreateReflectionFilter(GGXCubemapConvolutionResources resources)
        {
            ComputeShader lutComputeShader = resources.sampleDataComputeShader;
            bool useComputeLut = SystemInfo.supportsComputeShaders && lutComputeShader.IsSupported(lutComputeShader.FindKernel("ComputeGgxIblSampleData"));
            const CopyTextureSupport requiredCopySupport = CopyTextureSupport.Basic | CopyTextureSupport.DifferentTypes;
            bool useCopyTexture = (SystemInfo.copyTextureSupport & requiredCopySupport) == requiredCopySupport;
            return new GGXCubemapConvolution(lutComputeShader, resources.sampleDataShader, resources.convolveShader, useComputeLut, useCopyTexture);
        }

        static GraphicsFormat FilterableHDRFormat()
        {
            const GraphicsFormat format = GraphicsFormat.R16G16B16A16_SFloat;
            const GraphicsFormatUsage usage = GraphicsFormatUsage.Render | GraphicsFormatUsage.Linear;
            Debug.Assert(SystemInfo.IsFormatSupported(format, usage));
            return format;
        }

        public void RequestCaptureResolution(int resolution)
        {
            if (Time.frameCount - _captureResolutionRequestFrame > k_CaptureResolutionRequestLifetimeFrames)
                _requestedCaptureResolution = 0;
            _requestedCaptureResolution = Math.Max(_requestedCaptureResolution, resolution);
            _captureResolutionRequestFrame = Time.frameCount;
        }

        int LiveCaptureResolutionRequest()
        {
            bool requestLive = Time.frameCount - _captureResolutionRequestFrame <= k_CaptureResolutionRequestLifetimeFrames;
            return requestLive ? _requestedCaptureResolution : 0;
        }

        public void CompleteReadbackNow()
        {
            _probe.CompleteReadbackNow();
            _completeReadbackNow = false;
        }

        public bool UpdateRenderSettingsAmbientProbe()
        {
            if (_probe.TryConsumeCPUProbe(out SphericalHarmonicsL2 probe))
            {
                _latestCPUProbe = probe;
                _hasCPUProbe = true;
            }
            else if (!_hasCPUProbe || _renderSettingsProbeScene == SceneManager.GetActiveScene() || RenderSettings.ambientProbe == _finalProbeWithIntensity)
            {
                return false;
            }

            RenderSettings.ambientProbe = _latestCPUProbe;
            _finalProbeWithIntensity = RenderSettings.ambientProbe;
            _hasRenderSettingsProbe = true;
            _renderSettingsProbeScene = SceneManager.GetActiveScene();
            return true;
        }

        bool RenderSettingsProbeWasReplaced()
        {
            if (!_hasRenderSettingsProbe || _renderSettingsProbeScene != SceneManager.GetActiveScene()
                || RenderSettings.ambientMode != AmbientMode.Skybox || RenderSettings.skybox == null)
                return false;

            SphericalHarmonicsL2 expected = _latestCPUProbe * Mathf.GammaToLinearSpace(RenderSettings.ambientIntensity);
            SphericalHarmonicsL2 actual = RenderSettings.ambientProbe;
            for (int channel = 0; channel < 3; ++channel)
                for (int coefficient = 0; coefficient < 9; ++coefficient)
                {
                    float e = expected[channel, coefficient];
                    if (Mathf.Abs(e - actual[channel, coefficient]) > 1e-5f + 1e-4f * Mathf.Abs(e))
                        return true;
                }
            return false;
        }

        FrameState GatherFrameState()
        {
            return new FrameState
            {
                updateMode = UniversalEnvironmentProbe.updateMode,
                timeSlicedFacesPerFrame = UniversalEnvironmentProbe.timeSlicedFacesPerFrame,
                updateRequested = UniversalEnvironmentProbe.pendingUpdateRequest,
                initialUpdatePending = _initialUpdatePending,
                renderSettingsProbeInActiveScene = _hasRenderSettingsProbe && _renderSettingsProbeScene == SceneManager.GetActiveScene(),
                renderSettingsProbeReplaced = RenderSettingsProbeWasReplaced(),
                ambientMode = RenderSettings.ambientMode,
                hasSkybox = RenderSettings.skybox != null,
                hasCustomReflection = UniversalEnvironmentProbe.customReflection != null,
                defaultReflectionMode = RenderSettings.defaultReflectionMode,
                reflectionResolution = UniversalEnvironmentProbe.reflectionResolution,
                defaultReflectionResolution = RenderSettings.defaultReflectionResolution,
                requestedCaptureResolution = LiveCaptureResolutionRequest(),
            };
        }

        public void RecordUpdate(CommandBuffer cmd)
        {
            UpdatePlan plan = PlanUpdate(GatherFrameState());
            UniversalEnvironmentProbe.pendingUpdateRequest = false;
            _initialUpdatePending = false;
            _completeReadbackNow = false;

            if (plan.invalidateCaptures)
            {
                _capture.Invalidate();
                _reflectionCapture.Invalidate();
                // Invalidate does not change the hash of a Texture-mode or material-less capture.
                _lastConvolvedHash = Int32.MaxValue;
                _lastFilteredHash = Int32.MaxValue;
            }

            if (plan.ambientSource == AmbientSource.CustomProbe)
            {
                SphericalHarmonicsL2 customProbe = RenderSettings.ambientProbe;
                if (!_customProbeUploaded || _lastCustomProbe != customProbe)
                {
                    _lastCustomProbe = customProbe;
                    _customProbeUploaded = true;
                    _probe.SetPackedSHFromCPUProbe(customProbe);

                    _lastConvolvedHash = Int32.MaxValue;
                }

                _capture.SetMode(CubemapRender.Mode.Color);
                _capture.SetColor(Color.black);
                _capture.Update(cmd, null, plan.ambientCaptureResolution, out _);
                EnvironmentIntensityMultiplier = 1.0f;
            }
            else
            {
                _customProbeUploaded = false;
                if (plan.updateAllowed)
                {
                    float intensityMultiplier = ApplyAmbientSceneToCapture();
                    _capture.Update(cmd, RenderSettings.sun, plan.ambientCaptureResolution, plan.maxFacesPerCall, out _);

                    if (_capture.IsCaptureComplete && (_capture.Hash != _lastConvolvedHash || intensityMultiplier != _lastConvolvedIntensityMultiplier))
                    {
                        _lastConvolvedHash = _capture.Hash;
                        _lastConvolvedIntensityMultiplier = intensityMultiplier;
                        EnvironmentIntensityMultiplier = intensityMultiplier;
                        _probe.RecordUpdate(cmd, _capture.GetCubemap(), intensityMultiplier);
                        _hasCPUProbe = false;
                        _completeReadbackNow = plan.completeReadbackOnConvolve;
                    }
                }
            }

            RecordReflectionUpdate(cmd, plan);
        }

        void RecordReflectionUpdate(CommandBuffer cmd, in UpdatePlan plan)
        {
            switch (plan.reflectionSource)
            {
                case ReflectionSource.CustomOverride:
                    ReconcilePublishedReflection(UniversalEnvironmentProbe.customReflection);
                    return;

                case ReflectionSource.RenderSettingsCustom:
                    ReturnDefaultReflectionToEngine();
                    return;

                case ReflectionSource.None:
                    ReconcilePublishedReflection(null);
                    return;
            }

            if (plan.updateAllowed)
                RecordSkyboxReflectionFilter(cmd, RenderSettings.skybox, plan);

            if (_filteredReflection != null)
                ReconcilePublishedReflection(_filteredReflection);
        }

        void RecordSkyboxReflectionFilter(CommandBuffer cmd, Material skybox, in UpdatePlan plan)
        {
            _reflectionSharesAmbientCapture = plan.reflectionSharesAmbientCapture;
            CubemapRender capture = _reflectionSharesAmbientCapture ? _capture : _reflectionCapture;
            if (_reflectionSharesAmbientCapture)
            {
                _reflectionCapture.ReleaseCubemapIfExists();
            }
            else
            {
                _reflectionCapture.SetMode(CubemapRender.Mode.Material);
                _reflectionCapture.SetMaterial(skybox);
                _reflectionCapture.Update(cmd, RenderSettings.sun, plan.reflectionCaptureResolution, plan.maxFacesPerCall, out _);
            }

            bool filteredIsCurrent = _filteredReflection != null && _filteredReflection.IsCreated()
                && capture == _lastFilteredCapture && capture.Hash == _lastFilteredHash;
            if (capture.IsCaptureComplete && !filteredIsCurrent)
            {
                Texture captured = capture.GetCubemap();
                EnsureFilteredReflectionTarget(captured);
                _lastFilteredCapture = capture;
                _lastFilteredHash = capture.Hash;
                _reflectionFilter.RecordFilter(cmd, captured, _filteredReflection);
            }
        }

        void ReconcilePublishedReflection(Texture desired)
        {
            if (_ownsPublishedReflection
                && _publishedReflection == desired
                && _publishedReflectionIntensity == RenderSettings.reflectionIntensity)
                return;

            _ownsPublishedReflection = true;
            _publishedReflection = desired;
            _publishedReflectionIntensity = RenderSettings.reflectionIntensity;
            PipelineDefaultReflection.Publish(desired, _publishedReflectionIntensity);
        }

        void ReturnDefaultReflectionToEngine()
        {
            if (!_ownsPublishedReflection)
                return;
            _ownsPublishedReflection = false;
            _publishedReflection = null;
            PipelineDefaultReflection.ReturnToRenderSettings();
        }

        void EnsureFilteredReflectionTarget(Texture captured)
        {
            if (_filteredReflection != null && _filteredReflection.width == captured.width)
                return;

            ReleaseFilteredReflectionTarget();
            var target = new RenderTexture(new RenderTextureDescriptor
            {
                dimension = TextureDimension.Cube,
                width = captured.width,
                height = captured.width,
                depthBufferBits = 0,
                volumeDepth = 1,
                msaaSamples = 1,
                graphicsFormat = captured.graphicsFormat,
                useMipMap = true,
                autoGenerateMips = false,
                mipCount = GGXCubemapConvolution.RequiredMipCount
            });
            target.filterMode = FilterMode.Trilinear;
            // Opening a scene destroys non-DontSave objects even while the engine references them.
            target.hideFlags = HideFlags.HideAndDontSave;
            target.Create();
            target.name = "DefaultReflectionCubemap";
            _filteredReflection = target;
        }

        void ReleaseFilteredReflectionTarget()
        {
            if (_filteredReflection != null)
            {
                _filteredReflection.Release();
                CoreUtils.Destroy(_filteredReflection);
                _filteredReflection = null;
            }
        }

        float ApplyAmbientSceneToCapture()
        {
            switch (RenderSettings.ambientMode)
            {
                case AmbientMode.Skybox when RenderSettings.skybox == null:
                case AmbientMode.Flat:
                    _capture.SetMode(CubemapRender.Mode.Color);
                    _capture.SetColor(RenderSettings.ambientSkyColor.linear);
                    return 1.0f;

                case AmbientMode.Skybox:
                    _capture.SetMode(CubemapRender.Mode.Material);
                    _capture.SetMaterial(RenderSettings.skybox);
                    return Mathf.GammaToLinearSpace(RenderSettings.ambientIntensity);

                case AmbientMode.Trilight:
                    _capture.SetMode(CubemapRender.Mode.Color);
                    _capture.SetTrilightColors(RenderSettings.ambientSkyColor.linear, RenderSettings.ambientEquatorColor.linear, RenderSettings.ambientGroundColor.linear);
                    return 1.0f;

                default:
                    Debug.Assert(false, $"Unexpected ambient mode {RenderSettings.ambientMode}.");
                    _capture.SetMode(CubemapRender.Mode.Color);
                    _capture.SetColor(Color.black);
                    return 1.0f;
            }
        }

        public void Dispose()
        {
            ReturnDefaultReflectionToEngine();

            _capture.Dispose();
            _probe.Dispose();
            _reflectionCapture.Dispose();
            ReleaseFilteredReflectionTarget();
        }
    }
}
#endif
