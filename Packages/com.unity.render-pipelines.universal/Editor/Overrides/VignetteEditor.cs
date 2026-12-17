using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal
{
    [CustomEditor(typeof(Vignette))]
    sealed class VignetteEditor : VolumeComponentEditor
    {
        SerializedDataParameter m_Mode;

        public override void OnEnable()
        {
            base.OnEnable();
            var o = new PropertyFetcher<Vignette>(serializedObject);
            m_Mode = Unpack(o.Find(x => x.mode));
        }

        public override void OnInspectorGUI()
        {
            if (m_Mode.overrideState.boolValue && (VignetteMode)m_Mode.value.intValue == VignetteMode.Geometry && !IsGeometryVignetteFeatureAdded())
                EditorUtils.FeatureHelpBox("Geometry mode requires the Geometry Vignette Renderer Feature. Cameras whose renderer doesn't have it use Screen Space mode.", MessageType.Warning);

            base.OnInspectorGUI();
        }

        static bool IsGeometryVignetteFeatureAdded()
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null)
                return false;

            foreach (var rendererData in asset.rendererDataList)
            {
                if (rendererData != null && rendererData.TryGetRendererFeature(out GeometryVignetteFeature feature) && feature.isActive)
                    return true;
            }
            return false;
        }
    }
}
