using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Unity.RenderPipelines.Core.Runtime.Shared
{
    internal static class ProbeVolumesBridge
    {
        internal static bool TryWriteShaderVariables(ProbeVolumesOptions options, int taaFrameIndex,
            bool supportRenderingLayers, Span<Vector4> destination)
            => ProbeReferenceVolume.instance.TryWriteShaderVariablesProbeVolumes(options, taaFrameIndex,
                supportRenderingLayers, destination);
    }
}
