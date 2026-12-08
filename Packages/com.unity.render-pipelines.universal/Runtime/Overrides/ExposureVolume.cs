using System;

namespace UnityEngine.Rendering.Universal
{
    /// <summary>
    /// A volume component that holds settings for the Exposure.
    /// </summary>
    [Serializable, VolumeComponentMenu("Exposure")]
    [SupportedOnRenderPipeline(typeof(UniversalRenderPipelineAsset))]
    [DisplayInfo(name = "Exposure")]
    public sealed class ExposureVolume : VolumeComponent, ISerializationCallbackReceiver
    {
        /// <summary>
        /// Specifies the method that determines how to expose the frame.
        /// </summary>
        /// <seealso cref="ExposureVolume.mode"/>
        public enum Mode
        {
            /// <summary>
            /// Allows you to manually set the Scene exposure.
            /// </summary>
            /// <seealso cref="ExposureVolume.fixedExposure"/>
            Fixed,
        }
        /// <summary>
        /// Specifies the method that determines how to expose the frame.
        /// </summary>
        /// <seealso cref="Mode"/>
        [Tooltip("Specifies the method that is used to process exposure.")]
        public EnumParameter<Mode> mode = new(Mode.Fixed);
        // Largest EV where both 2^EV and 2^-EV are finite, normal floats
        internal const float k_MinFixedExposure = -126f;
        internal const float k_MaxFixedExposure = 126f;

        /// <summary>
        /// An exposure value for Cameras in this Volume, in EV units, clamped to the range [-126, 126].
        /// This parameter is used only when <see cref="Mode.Fixed"/> is set.
        /// </summary>
        [Tooltip("An exposure value for Cameras in this Volume, in EV units.")]
        public FloatParameter fixedExposure = new(0f);

        // Off-by-pi migration.
        // Off-by-pi darkens by 1/PI, so we need a 2^(-EV) = PI brightening => EV = -log2(PI).
        internal static readonly float k_OffByPiCompensationEV = -Mathf.Log(Mathf.PI, 2f); // aprox -1.6515

        enum Version
        {
            Initial = 0,
            OffByPi = 1,

            Count
        }

        [SerializeField] Version m_Version = Version.Count;
        // This piece of code is needed because some objects could have been created before existence of Version enum
        /// <summary>OnBeforeSerialize needed to handle migration before the versioning system was in place.</summary>
        void ISerializationCallbackReceiver.OnBeforeSerialize()
        {
            if (m_Version == Version.Count) // serializing a newly created object
                m_Version = Version.Count - 1; // mark as up to date
        }

        /// <summary>OnAfterDeserialize needed to handle migration before the versioning system was in place.</summary>
        void ISerializationCallbackReceiver.OnAfterDeserialize()
        {
            if (m_Version == Version.Count) // deserializing and object without version
                m_Version = Version.Initial; // reset to run the migration

            if (m_Version < Version.OffByPi)
            {
                fixedExposure.value += k_OffByPiCompensationEV;
                m_Version = Version.OffByPi;
            }
        }

        internal float GetClampedFixedExposure()
        {
            return Mathf.Clamp(fixedExposure.value, k_MinFixedExposure, k_MaxFixedExposure);
        }
    }
}
