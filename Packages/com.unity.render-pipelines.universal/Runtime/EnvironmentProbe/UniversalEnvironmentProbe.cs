#if DYNAMIC_AMBIENT_PROBE
using System;
using Unity.Scripting.LifecycleManagement;

namespace UnityEngine.Rendering.Universal
{
    /// <summary>
    /// Controls how the Universal Render Pipeline updates its environment probes: the diffuse ambient
    /// probe and the specular default reflection it generates from the environment. One setting drives
    /// both probes.
    /// </summary>
    public static partial class UniversalEnvironmentProbe
    {
        /// <summary>
        /// When the environment probes capture and convolve the environment.
        /// </summary>
        public enum UpdateMode
        {
            /// <summary>
            /// Update whenever the environment changes. Frames without changes do no probe work.
            /// </summary>
            OnChanged,

            /// <summary>
            /// Update only when <see cref="RequestUpdate"/> is called. Between requests the probes keep
            /// their content, whatever the environment does. A custom <see cref="RenderSettings.ambientProbe"/>
            /// or <see cref="customReflection"/> is still applied.
            /// </summary>
            OnDemand,

            /// <summary>
            /// Like <see cref="OnChanged"/>, but each capture renders <see cref="timeSlicedFacesPerFrame"/>
            /// cubemap faces per frame. The probes update once all six faces are rendered, so an environment
            /// that changes every frame still updates every six faces.
            /// </summary>
            TimeSliced
        }

        [AutoStaticsCleanup]
        static int s_TimeSlicedFacesPerFrame = 1;
        [AutoStaticsCleanup]
        static int s_ReflectionResolution;

        /// <summary>
        /// When the environment probes update. The default is <see cref="UpdateMode.OnChanged"/>.
        /// </summary>
        [AutoStaticsCleanup]
        public static UpdateMode updateMode { get; set; } = UpdateMode.OnChanged;

        /// <summary>
        /// Cubemap faces rendered per frame in <see cref="UpdateMode.TimeSliced"/> mode, from 1 to 6.
        /// </summary>
        public static int timeSlicedFacesPerFrame
        {
            get => s_TimeSlicedFacesPerFrame;
            set => s_TimeSlicedFacesPerFrame = Mathf.Clamp(value, 1, 6);
        }

        /// <summary>
        /// A cubemap to use as the default reflection instead of the captured environment. Its mipmaps must
        /// already hold a specular convolution, like an imported reflection cubemap; it is used as-is.
        /// Set to null to return to the captured environment.
        /// </summary>
        [AutoStaticsCleanup]
        public static Texture customReflection { get; set; }

        /// <summary>
        /// Face size of the default reflection capture, a power of two of at least 64. 0 uses <see cref="RenderSettings.defaultReflectionResolution"/>.
        /// </summary>
        public static int reflectionResolution
        {
            get => s_ReflectionResolution;
            set => s_ReflectionResolution = value <= 0 ? 0 : Mathf.Max(GGXCubemapConvolution.MinSourceResolution, Mathf.NextPowerOfTwo(value));
        }

        /// <summary>
        /// Requests a full update of the environment probes on the next rendered frame. In
        /// <see cref="UpdateMode.OnDemand"/> mode this is the only way the probes update. In the other modes
        /// it forces a full re-capture, for environment changes the probes cannot detect.
        /// </summary>
        public static void RequestUpdate() => pendingUpdateRequest = true;

        [AutoStaticsCleanup]
        internal static bool pendingUpdateRequest { get; set; }
    }
}
#endif
