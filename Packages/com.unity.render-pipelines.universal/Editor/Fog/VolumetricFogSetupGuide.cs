#if VOLUMETRIC_FOG

using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace UnityEditor.Rendering.Universal
{
    static class VolumetricFogSetupGuide
    {
        internal enum Inspector
        {
            FogVolume,
            FogOverride,
            Light,
        }

        static class Styles
        {
            public static readonly string requiresUniversalRenderer = L10n.Tr("Volumetric fog needs a Universal Renderer. The active URP Asset's default renderer isn't one, so volumetric fog doesn't render.");
            public static readonly string missingRendererFeature = L10n.Tr("Volumetric fog doesn't render because the current renderer has no Volumetric Fog Renderer Feature.");
            public static readonly string rendererFeatureDisabled = L10n.Tr("Volumetric fog doesn't render because the Volumetric Fog Renderer Feature is disabled on the current renderer.");
            public static readonly string fogDisabledInProfile = L10n.Tr("Volumetric fog doesn't render because the Fog override in Volume Profile '{0}' doesn't enable it.");
            public static readonly string fogNotEnabled = L10n.Tr("Volumetric fog doesn't render because no Volume enables it.");
            public static readonly string densityZeroSuffix = L10n.Tr(" Enabling it sets the global density to 0, so only Fog Volumes add fog.");
            public static readonly string enable = L10n.Tr("Enable");
            public static readonly string enableInSceneVolume = L10n.Tr("Enable in Global Volume");
            public static readonly string addGlobalVolume = L10n.Tr("Add Global Volume");
            public static readonly string globalVolumeName = "Global Volume";
            public static readonly string undoName = L10n.Tr("Enable Volumetric Fog");
        }

        static readonly List<VolumeProfile> s_Profiles = new List<VolumeProfile>();

        internal static void DrawNextStep(Inspector inspector, Scene scene = default)
        {
            var asset = UniversalRenderPipeline.asset;
            if (asset == null)
                return;

            {
                if (!asset.TryGetRendererData(asset.m_DefaultRendererIndex, out var rendererData))
                    return;

                if (rendererData is not UniversalRendererData)
                {
                    EditorGUILayout.HelpBox(Styles.requiresUniversalRenderer, MessageType.Info);
                    return;
                }

                if (!rendererData.TryGetRendererFeature(out VolumetricFogRendererFeature feature))
                {
                    EditorUtils.FeatureHelpBox(Styles.missingRendererFeature, MessageType.Warning);
                    return;
                }

                if (!feature.isActive)
                {
                    EditorUtils.FeatureHelpBox(Styles.rendererFeatureDisabled, MessageType.Warning);
                    return;
                }
            }

            if (inspector == Inspector.FogOverride)
                return;

            bool fogEnabled = false;
            FogVolumeComponent disablingFog = null;
            VolumeProfile disablingProfile = null;
            int disablingIndex = -1;
            Volume sceneVolume = null;
            int sceneProfileIndex = -1;
            {
                s_Profiles.Clear();
                if (GraphicsSettings.TryGetRenderPipelineSettings<URPDefaultVolumeProfileSettings>(out var defaultProfileSettings) &&
                    defaultProfileSettings.volumeProfile != null)
                    s_Profiles.Add(defaultProfileSettings.volumeProfile);

                if (asset.volumeProfile != null)
                    s_Profiles.Add(asset.volumeProfile);

                int baseProfileCount = s_Profiles.Count;
                foreach (var volume in VolumeManager.instance.GetVolumes(~0))
                {
                    if (!volume.isGlobal || volume.weight <= 0.0f)
                        continue;

                    var profile = volume.HasInstantiatedProfile() ? volume.profile : volume.sharedProfile;
                    if (profile != null)
                        s_Profiles.Add(profile);

                    if (volume.gameObject.scene == scene)
                    {
                        sceneVolume = volume;
                        sceneProfileIndex = s_Profiles.Count - 1;
                    }
                }

                if (sceneVolume == null)
                    sceneProfileIndex = baseProfileCount - 1;

                for (int i = 0; i < s_Profiles.Count; ++i)
                {
                    if (!s_Profiles[i].TryGet(out FogVolumeComponent fog) || !fog.active || !fog.volumetricFogEnabled.overrideState)
                        continue;

                    fogEnabled = fog.volumetricFogEnabled.value;
                    disablingFog = fogEnabled ? null : fog;
                    disablingProfile = s_Profiles[i];
                    disablingIndex = i;
                }
            }

            if (fogEnabled)
                return;

            static void EnableFog(FogVolumeComponent fog)
            {
                Undo.RecordObject(fog, Styles.undoName);
                fog.active = true;
                fog.volumetricFogEnabled.Override(true);
                EditorUtility.SetDirty(fog);
            }

            bool canFixInScene = scene.IsValid() && !EditorSceneManager.IsPreviewScene(scene);
            if (disablingFog != null && (!canFixInScene || disablingIndex > sceneProfileIndex))
            {
                CoreEditorUtils.DrawFixMeBox(
                    string.Format(Styles.fogDisabledInProfile, disablingProfile.name),
                    MessageType.Warning,
                    Styles.enable,
                    () =>
                    {
                        EnableFog(disablingFog);
                        GUIUtility.ExitGUI();
                    });
                return;
            }

            if (!canFixInScene)
            {
                EditorGUILayout.HelpBox(Styles.fogNotEnabled, MessageType.Warning);
                return;
            }

            var sceneProfile = sceneVolume != null ? sceneVolume.sharedProfile : null;
            bool clearGlobalDensity = inspector == Inspector.FogVolume && (sceneProfile == null || !sceneProfile.Has<FogVolumeComponent>());
            CoreEditorUtils.DrawFixMeBox(
                clearGlobalDensity ? Styles.fogNotEnabled + Styles.densityZeroSuffix : Styles.fogNotEnabled,
                MessageType.Warning,
                sceneVolume != null ? Styles.enableInSceneVolume : Styles.addGlobalVolume,
                () =>
                {
                    var volume = sceneVolume;
                    if (volume == null)
                    {
                        var gameObject = new GameObject(Styles.globalVolumeName);
                        SceneManager.MoveGameObjectToScene(gameObject, scene);
                        volume = gameObject.AddComponent<Volume>();
                        volume.isGlobal = true;
                        Undo.RegisterCreatedObjectUndo(gameObject, Styles.undoName);
                    }

                    var profile = volume.sharedProfile;
                    if (profile == null)
                    {
                        profile = VolumeProfileFactory.CreateVolumeProfile(scene, volume.name + " Profile");
                        Undo.RecordObject(volume, Styles.undoName);
                        volume.sharedProfile = profile;
                        EditorUtility.SetDirty(volume);
                    }

                    if (!profile.TryGet(out FogVolumeComponent fog))
                    {
                        Undo.RecordObject(profile, Styles.undoName);
                        fog = profile.Add<FogVolumeComponent>();
                        if (clearGlobalDensity)
                            fog.volumetricFogDensity.Override(0.0f);
                        AssetDatabase.AddObjectToAsset(fog, profile);
                        Undo.RegisterCreatedObjectUndo(fog, Styles.undoName);
                        EditorUtility.SetDirty(profile);
                    }

                    EnableFog(fog);
                    GUIUtility.ExitGUI();
                });
        }
    }
}

#endif
