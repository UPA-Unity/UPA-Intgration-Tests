#if DYNAMIC_AMBIENT_PROBE
using UnityEditor.Rendering.Universal;
using UnityEngine.Rendering;

namespace UnityEditor.Rendering
{
    class GGXCubemapConvolutionResourcesStripper : IRenderPipelineGraphicsSettingsStripper<GGXCubemapConvolutionResources>
    {
        public bool active => URPBuildData.instance.buildingPlayerForUniversalRenderPipeline;

        public bool CanRemoveSettings(GGXCubemapConvolutionResources settings) => false;
    }
}
#endif
