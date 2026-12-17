using System;
using System.Runtime.InteropServices;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using Dirty = UnityEngine.Rendering.Universal.GlobalShaderVariablesOnly3DDirty;

namespace UnityEngine.Rendering.Universal
{
    // One bit per push performed by SetGlobals, see GlobalShaderVariablesBaseDirty.
    // Warning! Add a bit here, an accessor in GlobalShaderVariablesUploader and a line in SetGlobals() for every new field.
    [Flags]
    internal enum GlobalShaderVariablesOnly3DDirty : uint
    {
        None = 0u,

        // Main Light
        _MainLightWorldToLight = 1u << 0,
        _MainLightPosition = 1u << 1,
        _MainLightColor = 1u << 2,
        _MainLightOcclusionProbes = 1u << 3,
        _MainLightLayerMask = 1u << 4,

        // Forward+ Parameters
        _FPParams0 = 1u << 5,
        _FPParams1 = 1u << 6,
        _FPParams2 = 1u << 7,

        // Main Light Shadows. The five cascade matrices share one bit: they go out as a single SetGlobalMatrixArray, so
        // there is nothing to gain from tracking them apart.
        _MainLightWorldToShadow = 1u << 8,
        _CascadeShadowSplitSpheres0 = 1u << 9,
        _CascadeShadowSplitSpheres1 = 1u << 10,
        _CascadeShadowSplitSpheres2 = 1u << 11,
        _CascadeShadowSplitSpheres3 = 1u << 12,
        _CascadeShadowSplitSphereRadii = 1u << 13,
        _MainLightShadowOffset0 = 1u << 14,
        _MainLightShadowOffset1 = 1u << 15,
        _MainLightShadowmapSize = 1u << 16,

        // Additional Lights Shadows
        _AdditionalShadowOffset0 = 1u << 17,
        _AdditionalShadowOffset1 = 1u << 18,
        _AdditionalShadowmapSize = 1u << 19,

        // Misc
        _MainLightCookieTextureFormat = 1u << 20,
        _AdditionalLightsCookieAtlasTextureFormat = 1u << 21,
        _RenderingLayerMaxInt = 1u << 22,
        _EnableProbeVolumes = 1u << 23,

        // Additional Lights
        _AdditionalLightsCount = 1u << 24,

        // Motion Vectors. The Stereo variants stay loose uniforms, see GlobalShaderVariables.hlsl.
        _NonJitteredViewProjMatrix = 1u << 25,
        _PrevViewProjMatrix = 1u << 26,

        // Main Light Shadows, PCSS. Each cascade array goes out as a single push.
        _MainLightPCSSParams0 = 1u << 27,
        _MainLightPCSSParams1 = 1u << 28,
        _MainLightPCSSAtlas = 1u << 29,
        _MainLightPCSSScalars = 1u << 30,

        // Adaptive Probe Volumes, one bit for the ten members.
        _ProbeVolumes = 1u << 31,

        // Every bit is used: the next variable needs a wider type.
        All = uint.MaxValue,
    }
}

namespace UnityEngine.Experimental.Rendering
{
    /// <summary>
    /// The main light world to shadow matrices, one per cascade plus a trailing no-op matrix for indices past the last cascade.
    /// </summary>
    /// <remarks>
    /// Shaders read the five matrices as the `_MainLightWorldToShadow` array. To change them from a render graph pass, use the
    /// <see cref="IGlobalShaderVariablesOnly3DUploader._MainLightWorldToShadow"/> property of the object that
    /// <see cref="UniversalGlobalShaderData.Get"/> or <see cref="UniversalGlobalShaderData.GetGlobal"/> returns. This is a
    /// struct, so read the property, change the copy, and assign it back.
    /// </remarks>
    /// <example>
    /// <para>This sample code draws the objects of a layer with the main light shadows of the first shadow cascade
    /// only. The other cascades get the values that the shaders read beyond the last cascade: a matrix that has no
    /// effect, and an empty percentage-closer soft shadows (PCSS) atlas tile.</para>
    ///
    /// <code source="../../DocCodeSamples.Tests/GlobalShaderVariablesSamples.cs" region="shadow-structs"/>
    /// </example>
    /// <seealso cref="IGlobalShaderVariablesOnly3DUploader._MainLightWorldToShadow"/>
    /// <seealso cref="MainLightShadowCascadeVectors"/>
    [StructLayout(LayoutKind.Sequential)]
    public struct MainLightShadowMatrices
    {
        /// <summary>The number of matrices, MAX_SHADOW_CASCADES + 1 as declared in GlobalShaderVariables.hlsl.</summary>
        public const int count = 5;

        /// <summary>The matrix of the first shadow cascade.</summary>
        public Matrix4x4 cascade0;

        /// <summary>The matrix of the second shadow cascade.</summary>
        public Matrix4x4 cascade1;

        /// <summary>The matrix of the third shadow cascade.</summary>
        public Matrix4x4 cascade2;

        /// <summary>The matrix of the fourth shadow cascade.</summary>
        public Matrix4x4 cascade3;

        /// <summary>
        /// The trailing no-op matrix for indices past the last cascade (ComputeCascadeIndex returns MAX_SHADOW_CASCADES
        /// there), so shaders need no branch.
        /// </summary>
        public Matrix4x4 cascade4;

        /// <summary>
        /// Pushes the matrices as a single global matrix array, without copying them to a scratch array first.
        /// </summary>
        /// <param name="cmd">The command buffer used to set the global.</param>
        /// <param name="nameID">The shader property id of the array.</param>
        internal readonly unsafe void SetGlobal(IBaseCommandBuffer cmd, int nameID)
        {
            fixed (Matrix4x4* matrices = &cascade0)
                cmd.SetGlobalMatrixArray(nameID, new ReadOnlySpan<Matrix4x4>(matrices, count));
        }

        /// <summary>The matrix of the cascade at the given index.</summary>
        /// <param name="index">The cascade index, between 0 and <see cref="count"/> - 1.</param>
        /// <exception cref="IndexOutOfRangeException">Thrown if <paramref name="index"/> is out of range.</exception>
        public Matrix4x4 this[int index]
        {
            readonly get => index switch
            {
                0 => cascade0,
                1 => cascade1,
                2 => cascade2,
                3 => cascade3,
                4 => cascade4,
                _ => throw new IndexOutOfRangeException($"index {index} is out of range, it must be between 0 and {count - 1}."),
            };
            set
            {
                switch (index)
                {
                    case 0: cascade0 = value; break;
                    case 1: cascade1 = value; break;
                    case 2: cascade2 = value; break;
                    case 3: cascade3 = value; break;
                    case 4: cascade4 = value; break;
                    default: throw new IndexOutOfRangeException($"index {index} is out of range, it must be between 0 and {count - 1}.");
                }
            }
        }
    }

    /// <summary>
    /// One vector per main light shadow cascade, plus a trailing slot for the index past the last cascade.
    /// </summary>
    /// <remarks>
    /// URP uses this struct for the main light PCSS shadow parameters:
    /// <see cref="IGlobalShaderVariablesOnly3DUploader._MainLightPCSSParams0"/>,
    /// <see cref="IGlobalShaderVariablesOnly3DUploader._MainLightPCSSParams1"/>, and
    /// <see cref="IGlobalShaderVariablesOnly3DUploader._MainLightPCSSAtlas"/>. Only _MainLightPCSSAtlas is writable: this is
    /// a struct, so read the property, change the copy, and assign it back. URP fills the other two.
    /// </remarks>
    /// <example>
    /// <para>This sample code draws the objects of a layer with the main light shadows of the first shadow cascade
    /// only. The other cascades get the values that the shaders read beyond the last cascade: a matrix that has no
    /// effect, and an empty percentage-closer soft shadows (PCSS) atlas tile.</para>
    ///
    /// <code source="../../DocCodeSamples.Tests/GlobalShaderVariablesSamples.cs" region="shadow-structs"/>
    /// </example>
    /// <seealso cref="MainLightShadowMatrices"/>
    [StructLayout(LayoutKind.Sequential)]
    public struct MainLightShadowCascadeVectors
    {
        /// <summary>The number of vectors, MAX_SHADOW_CASCADES + 1 as declared in GlobalShaderVariables.hlsl.</summary>
        public const int count = 5;

        /// <summary>The vector of the first shadow cascade.</summary>
        public Vector4 cascade0;

        /// <summary>The vector of the second shadow cascade.</summary>
        public Vector4 cascade1;

        /// <summary>The vector of the third shadow cascade.</summary>
        public Vector4 cascade2;

        /// <summary>The vector of the fourth shadow cascade.</summary>
        public Vector4 cascade3;

        /// <summary>The trailing slot, which shaders use past the last cascade.</summary>
        public Vector4 cascade4;

        /// <summary>
        /// Pushes the vectors as a single global vector array.
        /// </summary>
        /// <param name="cmd">The command buffer used to set the global.</param>
        /// <param name="nameID">The shader property id of the array.</param>
        /// <param name="scratch">A scratch array of <see cref="count"/> elements the values are copied through.</param>
        internal readonly void SetGlobal(IBaseCommandBuffer cmd, int nameID, Vector4[] scratch)
        {
            scratch[0] = cascade0;
            scratch[1] = cascade1;
            scratch[2] = cascade2;
            scratch[3] = cascade3;
            scratch[4] = cascade4;
            cmd.SetGlobalVectorArray(nameID, scratch);
        }

        /// <summary>The vector of the cascade at the given index.</summary>
        /// <param name="index">The cascade index, between 0 and <see cref="count"/> - 1.</param>
        /// <exception cref="IndexOutOfRangeException">Thrown if <paramref name="index"/> is out of range.</exception>
        public Vector4 this[int index]
        {
            readonly get => index switch
            {
                0 => cascade0,
                1 => cascade1,
                2 => cascade2,
                3 => cascade3,
                4 => cascade4,
                _ => throw new IndexOutOfRangeException($"index {index} is out of range, it must be between 0 and {count - 1}."),
            };
            set
            {
                switch (index)
                {
                    case 0: cascade0 = value; break;
                    case 1: cascade1 = value; break;
                    case 2: cascade2 = value; break;
                    case 3: cascade3 = value; break;
                    case 4: cascade4 = value; break;
                    default: throw new IndexOutOfRangeException($"index {index} is out of range, it must be between 0 and {count - 1}.");
                }
            }
        }
    }
}

namespace UnityEngine.Rendering.Universal
{
    // Global shader variables only URP 3D declares and fills, see GlobalShaderVariables for the declaration guidelines.
    [StructLayout(LayoutKind.Sequential)]
    internal struct GlobalShaderVariablesOnly3D
    {
        // Up to the main light shadow matrices, the members lit fragment shaders read, see guideline 5 in
        // GlobalShaderVariables. They continue the ones closing GlobalShaderVariablesBase.

        // Main Light
        public Vector4 _MainLightPosition; // Forward + Deferred Light
        public Vector4 _MainLightColor; // Forward + Deferred Light (half precision in shader)
        public Vector4 _MainLightOcclusionProbes; // Forward Light (half precision in shader)

        // The scalars lit shaders read, in a single 16 byte row next to the main light, see guideline 5 in
        // GlobalShaderVariables.
        public uint _MainLightLayerMask; // Forward + Deferred Light
        public uint _RenderingLayerMaxInt; // Unity.hlsl
        public uint _EnableProbeVolumes; // Forward Light
        public float _MainLightCookieTextureFormat; // LightCookieInput.hlsl

        // Forward+ Parameters
        public Vector4 _FPParams0; // Input.hlsl + USE_CLUSTER_LIGHT_LOOP
        public Vector4 _FPParams1; // Input.hlsl + USE_CLUSTER_LIGHT_LOOP
        public Vector4 _FPParams2; // Input.hlsl + USE_CLUSTER_LIGHT_LOOP

        // Additional Lights. The arrays themselves are in the AdditionalLights CBuffer.
        public Vector4 _AdditionalLightsCount; // Input.hlsl (half precision in shader), x holds the count

        // Main Light Shadows
        public Vector4 _CascadeShadowSplitSpheres0; // Shadows.hlsl
        public Vector4 _CascadeShadowSplitSpheres1; // Shadows.hlsl
        public Vector4 _CascadeShadowSplitSpheres2; // Shadows.hlsl
        public Vector4 _CascadeShadowSplitSpheres3; // Shadows.hlsl
        public Vector4 _CascadeShadowSplitSphereRadii; // Shadows.hlsl
        public Vector4 _MainLightShadowOffset0; // Shadows.hlsl
        public Vector4 _MainLightShadowOffset1; // Shadows.hlsl
        public Vector4 _MainLightShadowmapSize; // Shadows.hlsl

        // Main Light Shadows, PCSS
        public MainLightShadowCascadeVectors _MainLightPCSSParams0; // Shadows.hlsl
        public MainLightShadowCascadeVectors _MainLightPCSSParams1; // Shadows.hlsl
        public MainLightShadowCascadeVectors _MainLightPCSSAtlas; // Shadows.hlsl
        public Vector4 _MainLightPCSSScalars; // Shadows.hlsl

        // Additional Lights Shadows
        public Vector4 _AdditionalShadowOffset0; // Shadows.hlsl
        public Vector4 _AdditionalShadowOffset1; // Shadows.hlsl
        public Vector4 _AdditionalShadowmapSize; // Shadows.hlsl

        // Main Light Shadows matrices. The rows before them add up to a multiple of 64 bytes, so each cascade matrix fills
        // one cache line, see guideline 5 in GlobalShaderVariables.
        public MainLightShadowMatrices _MainLightWorldToShadow; // GlobalShaderVariables.hlsl

        // Adaptive Probe Volumes, filled by UpdateProbeVolumes.
        internal GlobalShaderVariablesProbeVolumes _ProbeVolumes; // ProbeVolume.hlsl
        public Vector4 _URPPadding5; // Keeps the next matrices on 64 byte lines.
        public Vector4 _URPPadding6;

        // Main Light cookie
        public Matrix4x4 _MainLightWorldToLight; // LightCookieInput.hlsl

        // Motion Vectors. In XR single pass the shader macros redirect every read to the Stereo arrays, which stay
        // loose uniforms, so these two are only consumed outside XR. See UnityInput.hlsl.
        public Matrix4x4 _NonJitteredViewProjMatrix; // UnityInput.hlsl
        public Matrix4x4 _PrevViewProjMatrix; // UnityInput.hlsl

        // Kept last on purpose: these scalars share a single 16 byte row, so the next 3D scalars we add can consume the
        // remaining padding slots instead of needing padding of their own.
        public float _AdditionalLightsCookieAtlasTextureFormat; // LightCookieInput.hlsl
        public uint _URPPadding2;
        public uint _URPPadding3;
        public uint _URPPadding4;

        // _ScaleBiasRt is not here on purpose: DrawObjectsPass and RenderingUtils.SetScaleBiasRt derive it from the
        // render target of the pass, so it stays per-pass state until those call sites are converted.
    }

    // Core's ShaderVariablesProbeVolumes, member for member: ProbeVolumesBridge copies it in.
    [StructLayout(LayoutKind.Sequential)]
    internal struct GlobalShaderVariablesProbeVolumes
    {
        public Vector4 _Offset_LayerCount;
        public Vector4 _MinLoadedCellInEntries_IndirectionEntryDim;
        public Vector4 _MaxLoadedCellInEntries_RcpIndirectionEntryDim;
        public Vector4 _PoolDim_MinBrickSize;
        public Vector4 _RcpPoolDim_XY;
        public Vector4 _MinEntryPos_Noise;
        public Vector4 _EntryCount_X_XY_LeakReduction;
        public Vector4 _Biases_NormalizationClamp;
        public Vector4 _FrameIndex_Weights;
        public Vector4 _ProbeVolumeLayerMask;
    }

    internal static class GlobalShaderVariablesOnly3DExtensions
    {
        // SetGlobalVectorArray takes no span
        static readonly Vector4[] s_CascadeVectorScratch = new Vector4[MainLightShadowCascadeVectors.count];

        /// <summary>
        /// Sets the URP 3D shader variables flagged in <paramref name="dirty"/> as global uniforms using the provided
        /// CommandBuffer. This is a fallback when persistent constant buffer mode is disabled.
        /// Extension with `in` receiver so callers can invoke it without copying the struct.
        /// </summary>
        internal static void SetGlobals(this in GlobalShaderVariablesOnly3D vars, IBaseCommandBuffer cmd, Dirty dirty)
        {
            if (dirty == Dirty.None)
                return;

            // Main Light
            if ((dirty & Dirty._MainLightWorldToLight) != 0) cmd.SetGlobalMatrix(PropertyId.mainLightWorldToLight, vars._MainLightWorldToLight);
            if ((dirty & Dirty._MainLightPosition) != 0) cmd.SetGlobalVector(PropertyId.mainLightPosition, vars._MainLightPosition);
            if ((dirty & Dirty._MainLightColor) != 0) cmd.SetGlobalVector(PropertyId.mainLightColor, vars._MainLightColor);
            if ((dirty & Dirty._MainLightOcclusionProbes) != 0) cmd.SetGlobalVector(PropertyId.mainLightOcclusionProbes, vars._MainLightOcclusionProbes);
            if ((dirty & Dirty._MainLightLayerMask) != 0) cmd.SetGlobalInt(PropertyId.mainLightLayerMask, (int)vars._MainLightLayerMask);

            // Forward+ Parameters
            if ((dirty & Dirty._FPParams0) != 0) cmd.SetGlobalVector(PropertyId.fpParams0, vars._FPParams0);
            if ((dirty & Dirty._FPParams1) != 0) cmd.SetGlobalVector(PropertyId.fpParams1, vars._FPParams1);
            if ((dirty & Dirty._FPParams2) != 0) cmd.SetGlobalVector(PropertyId.fpParams2, vars._FPParams2);

            // Motion Vectors
            if ((dirty & Dirty._NonJitteredViewProjMatrix) != 0) cmd.SetGlobalMatrix(ShaderPropertyId.viewProjectionNoJitter, vars._NonJitteredViewProjMatrix);
            if ((dirty & Dirty._PrevViewProjMatrix) != 0) cmd.SetGlobalMatrix(ShaderPropertyId.previousViewProjectionNoJitter, vars._PrevViewProjMatrix);

            // Additional Lights
            if ((dirty & Dirty._AdditionalLightsCount) != 0) cmd.SetGlobalVector(PropertyId.additionalLightsCount, vars._AdditionalLightsCount);

            // Main Light Shadows
            if ((dirty & Dirty._MainLightWorldToShadow) != 0) vars._MainLightWorldToShadow.SetGlobal(cmd, PropertyId.mainLightWorldToShadow);
            if ((dirty & Dirty._CascadeShadowSplitSpheres0) != 0) cmd.SetGlobalVector(PropertyId.cascadeShadowSplitSpheres0, vars._CascadeShadowSplitSpheres0);
            if ((dirty & Dirty._CascadeShadowSplitSpheres1) != 0) cmd.SetGlobalVector(PropertyId.cascadeShadowSplitSpheres1, vars._CascadeShadowSplitSpheres1);
            if ((dirty & Dirty._CascadeShadowSplitSpheres2) != 0) cmd.SetGlobalVector(PropertyId.cascadeShadowSplitSpheres2, vars._CascadeShadowSplitSpheres2);
            if ((dirty & Dirty._CascadeShadowSplitSpheres3) != 0) cmd.SetGlobalVector(PropertyId.cascadeShadowSplitSpheres3, vars._CascadeShadowSplitSpheres3);
            if ((dirty & Dirty._CascadeShadowSplitSphereRadii) != 0) cmd.SetGlobalVector(PropertyId.cascadeShadowSplitSphereRadii, vars._CascadeShadowSplitSphereRadii);
            if ((dirty & Dirty._MainLightShadowOffset0) != 0) cmd.SetGlobalVector(PropertyId.mainLightShadowOffset0, vars._MainLightShadowOffset0);
            if ((dirty & Dirty._MainLightShadowOffset1) != 0) cmd.SetGlobalVector(PropertyId.mainLightShadowOffset1, vars._MainLightShadowOffset1);
            if ((dirty & Dirty._MainLightShadowmapSize) != 0) cmd.SetGlobalVector(PropertyId.mainLightShadowmapSize, vars._MainLightShadowmapSize);

            // Main Light Shadows, PCSS
            if ((dirty & Dirty._MainLightPCSSParams0) != 0) vars._MainLightPCSSParams0.SetGlobal(cmd, PropertyId.mainLightPCSSParams0, s_CascadeVectorScratch);
            if ((dirty & Dirty._MainLightPCSSParams1) != 0) vars._MainLightPCSSParams1.SetGlobal(cmd, PropertyId.mainLightPCSSParams1, s_CascadeVectorScratch);
            if ((dirty & Dirty._MainLightPCSSAtlas) != 0) vars._MainLightPCSSAtlas.SetGlobal(cmd, PropertyId.mainLightPCSSAtlas, s_CascadeVectorScratch);
            if ((dirty & Dirty._MainLightPCSSScalars) != 0) cmd.SetGlobalVector(PropertyId.mainLightPCSSScalars, vars._MainLightPCSSScalars);

            // Additional Lights Shadows
            if ((dirty & Dirty._AdditionalShadowOffset0) != 0) cmd.SetGlobalVector(PropertyId.additionalShadowOffset0, vars._AdditionalShadowOffset0);
            if ((dirty & Dirty._AdditionalShadowOffset1) != 0) cmd.SetGlobalVector(PropertyId.additionalShadowOffset1, vars._AdditionalShadowOffset1);
            if ((dirty & Dirty._AdditionalShadowmapSize) != 0) cmd.SetGlobalVector(PropertyId.additionalShadowmapSize, vars._AdditionalShadowmapSize);

            // Misc
            if ((dirty & Dirty._MainLightCookieTextureFormat) != 0) cmd.SetGlobalFloat(PropertyId.mainLightCookieTextureFormat, vars._MainLightCookieTextureFormat);
            if ((dirty & Dirty._AdditionalLightsCookieAtlasTextureFormat) != 0) cmd.SetGlobalFloat(PropertyId.additionalLightsCookieAtlasTextureFormat, vars._AdditionalLightsCookieAtlasTextureFormat);
            if ((dirty & Dirty._RenderingLayerMaxInt) != 0) cmd.SetGlobalInt(ShaderPropertyId.renderingLayerMaxInt, (int)vars._RenderingLayerMaxInt);
            if ((dirty & Dirty._EnableProbeVolumes) != 0) cmd.SetGlobalInt(PropertyId.enableProbeVolumes, (int)vars._EnableProbeVolumes);

            // Adaptive Probe Volumes
            if ((dirty & Dirty._ProbeVolumes) != 0)
            {
                ref readonly var apv = ref vars._ProbeVolumes;
                cmd.SetGlobalVector(PropertyId.offsetLayerCount, apv._Offset_LayerCount);
                cmd.SetGlobalVector(PropertyId.minLoadedCellInEntriesIndirectionEntryDim, apv._MinLoadedCellInEntries_IndirectionEntryDim);
                cmd.SetGlobalVector(PropertyId.maxLoadedCellInEntriesRcpIndirectionEntryDim, apv._MaxLoadedCellInEntries_RcpIndirectionEntryDim);
                cmd.SetGlobalVector(PropertyId.poolDimMinBrickSize, apv._PoolDim_MinBrickSize);
                cmd.SetGlobalVector(PropertyId.rcpPoolDimXY, apv._RcpPoolDim_XY);
                cmd.SetGlobalVector(PropertyId.minEntryPosNoise, apv._MinEntryPos_Noise);
                cmd.SetGlobalVector(PropertyId.entryCountXXYLeakReduction, apv._EntryCount_X_XY_LeakReduction);
                cmd.SetGlobalVector(PropertyId.biasesNormalizationClamp, apv._Biases_NormalizationClamp);
                cmd.SetGlobalVector(PropertyId.frameIndexWeights, apv._FrameIndex_Weights);
                cmd.SetGlobalVector(PropertyId.probeVolumeLayerMask, apv._ProbeVolumeLayerMask);
            }
        }

        // Private on purpose: a raw SetGlobal with one of these ids would bypass the staging dirty flags, and in
        // persistent constant buffer mode the next push would overwrite it anyway. Values reach the shader through
        // the GlobalShaderVariablesUploader accessors and nothing else.
        private static class PropertyId
        {
            // Main Light
            public static readonly int mainLightWorldToLight = Shader.PropertyToID("_MainLightWorldToLight");
            public static readonly int mainLightPosition = Shader.PropertyToID("_MainLightPosition");
            public static readonly int mainLightColor = Shader.PropertyToID("_MainLightColor");
            public static readonly int mainLightOcclusionProbes = Shader.PropertyToID("_MainLightOcclusionProbes");
            public static readonly int mainLightLayerMask = Shader.PropertyToID("_MainLightLayerMask");

            // Forward+
            public static readonly int fpParams0 = Shader.PropertyToID("_FPParams0");
            public static readonly int fpParams1 = Shader.PropertyToID("_FPParams1");
            public static readonly int fpParams2 = Shader.PropertyToID("_FPParams2");

            // Main Light Shadows
            public static readonly int mainLightWorldToShadow = Shader.PropertyToID("_MainLightWorldToShadow");
            public static readonly int cascadeShadowSplitSpheres0 = Shader.PropertyToID("_CascadeShadowSplitSpheres0");
            public static readonly int cascadeShadowSplitSpheres1 = Shader.PropertyToID("_CascadeShadowSplitSpheres1");
            public static readonly int cascadeShadowSplitSpheres2 = Shader.PropertyToID("_CascadeShadowSplitSpheres2");
            public static readonly int cascadeShadowSplitSpheres3 = Shader.PropertyToID("_CascadeShadowSplitSpheres3");
            public static readonly int cascadeShadowSplitSphereRadii = Shader.PropertyToID("_CascadeShadowSplitSphereRadii");
            public static readonly int mainLightShadowOffset0 = Shader.PropertyToID("_MainLightShadowOffset0");
            public static readonly int mainLightShadowOffset1 = Shader.PropertyToID("_MainLightShadowOffset1");
            public static readonly int mainLightShadowmapSize = Shader.PropertyToID("_MainLightShadowmapSize");
            public static readonly int mainLightPCSSParams0 = Shader.PropertyToID("_MainLightPCSSParams0");
            public static readonly int mainLightPCSSParams1 = Shader.PropertyToID("_MainLightPCSSParams1");
            public static readonly int mainLightPCSSAtlas = Shader.PropertyToID("_MainLightPCSSAtlas");
            public static readonly int mainLightPCSSScalars = Shader.PropertyToID("_MainLightPCSSScalars");

            // Additional Lights
            public static readonly int additionalLightsCount = Shader.PropertyToID("_AdditionalLightsCount");

            // Additional Lights Shadows
            public static readonly int additionalShadowOffset0 = Shader.PropertyToID("_AdditionalShadowOffset0");
            public static readonly int additionalShadowOffset1 = Shader.PropertyToID("_AdditionalShadowOffset1");
            public static readonly int additionalShadowmapSize = Shader.PropertyToID("_AdditionalShadowmapSize");

            // Misc
            public static readonly int mainLightCookieTextureFormat = Shader.PropertyToID("_MainLightCookieTextureFormat");
            public static readonly int additionalLightsCookieAtlasTextureFormat = Shader.PropertyToID("_AdditionalLightsCookieAtlasTextureFormat");
            public static readonly int enableProbeVolumes = Shader.PropertyToID("_EnableProbeVolumes");

            // Adaptive Probe Volumes
            public static readonly int offsetLayerCount = Shader.PropertyToID("_Offset_LayerCount");
            public static readonly int minLoadedCellInEntriesIndirectionEntryDim = Shader.PropertyToID("_MinLoadedCellInEntries_IndirectionEntryDim");
            public static readonly int maxLoadedCellInEntriesRcpIndirectionEntryDim = Shader.PropertyToID("_MaxLoadedCellInEntries_RcpIndirectionEntryDim");
            public static readonly int poolDimMinBrickSize = Shader.PropertyToID("_PoolDim_MinBrickSize");
            public static readonly int rcpPoolDimXY = Shader.PropertyToID("_RcpPoolDim_XY");
            public static readonly int minEntryPosNoise = Shader.PropertyToID("_MinEntryPos_Noise");
            public static readonly int entryCountXXYLeakReduction = Shader.PropertyToID("_EntryCount_X_XY_LeakReduction");
            public static readonly int biasesNormalizationClamp = Shader.PropertyToID("_Biases_NormalizationClamp");
            public static readonly int frameIndexWeights = Shader.PropertyToID("_FrameIndex_Weights");
            public static readonly int probeVolumeLayerMask = Shader.PropertyToID("_ProbeVolumeLayerMask");
        }
    }
}
