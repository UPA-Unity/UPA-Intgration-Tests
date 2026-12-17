#if DYNAMIC_AMBIENT_PROBE
using System;
using System.Globalization;
using UnityEngine.Experimental.Rendering;
using NameAndTooltip = UnityEngine.Rendering.DebugUI.Widget.NameAndTooltip;

#if ENABLE_UIELEMENTS_MODULE && UNITY_ENABLE_CHECKS
using UnityEngine.UIElements;
#endif

namespace UnityEngine.Rendering.Universal
{
    internal enum EnvironmentProbeDebugInput
    {
        ReflectionCapture,
        AmbientCapture
    }

    internal enum EnvironmentProbeDebugSHSource
    {
        BeforeIntensity,
        AfterIntensity
    }

    [Serializable]
    internal class DebugDisplaySettingsEnvironmentProbe : IDebugDisplaySettingsData, ISerializedDebugDisplaySettings
    {
        public EnvironmentProbeDebugInput inputSource { get; set; } = EnvironmentProbeDebugInput.ReflectionCapture;
        public EnvironmentProbeDebugSHSource shSource { get; set; } = EnvironmentProbeDebugSHSource.BeforeIntensity;
        public float exposure { get; set; }
        public int previewFaceSize { get; set; } = 64;

        static UniversalEnvironmentProbeSystem probeSystem => UniversalRenderPipeline.s_EnvironmentProbeSystem;

        internal static Texture GetInputCubemap(EnvironmentProbeDebugInput source)
        {
            if (probeSystem == null)
                return null;
            return source == EnvironmentProbeDebugInput.ReflectionCapture ? probeSystem.ReflectionCaptureCubemap : probeSystem.EnvironmentCubemap;
        }

        internal static Texture GetFilteredReflection() => probeSystem?.FilteredReflection;

        internal static bool TryGetProbe(EnvironmentProbeDebugSHSource source, out SphericalHarmonicsL2 probe)
        {
            probe = default;
            if (probeSystem == null)
                return false;
            if (source == EnvironmentProbeDebugSHSource.BeforeIntensity)
                return probeSystem.TryGetConvolvedProbe(out probe);
            probe = RenderSettings.ambientProbe;
            return true;
        }

        internal static readonly string[] s_CoefficientNames = { "L00: DC", "L1-1: y", "L10: z", "L11: x", "L2-2: xy", "L2-1: yz", "L20: zz", "L21: xz", "L22: xx - yy" };
        internal static readonly int[][] s_CoefficientRows = { new[] { 0 }, new[] { 1, 2, 3 }, new[] { 4, 5, 6, 7, 8 } };

        internal static string FormatCoefficient(in SphericalHarmonicsL2 probe, int coefficient)
        {
            return string.Format(CultureInfo.InvariantCulture, "R {0:F3}\nG {1:F3}\nB {2:F3}",
                probe[0, coefficient], probe[1, coefficient], probe[2, coefficient]);
        }

        internal static void RecordCross(CommandBuffer cmd, Material crossMaterial, Texture cubemap, int mip, float exposureEV, RenderTexture target, MaterialPropertyBlock properties)
        {
            mip = Mathf.Min(mip, cubemap.mipmapCount - 1);
            properties.SetTexture(ShaderIDs._Cubemap, cubemap);
            properties.SetFloat(ShaderIDs._Mip, mip);
            properties.SetFloat(ShaderIDs._MipSize, Mathf.Max(1, cubemap.width >> mip));
            properties.SetFloat(ShaderIDs._Exposure, exposureEV);
            cmd.SetRenderTarget(target);
            CoreUtils.DrawFullScreen(cmd, crossMaterial, properties);
        }

        internal static RenderTexture CreateCrossTarget(int faceSize)
        {
            var target = new RenderTexture(4 * faceSize, 3 * faceSize, 0, GraphicsFormat.R8G8B8A8_SRGB)
            {
                name = "EnvironmentProbeDebugCross",
                filterMode = FilterMode.Point,
                hideFlags = HideFlags.HideAndDontSave
            };
            target.Create();
            return target;
        }

        static class ShaderIDs
        {
            public static readonly int _Cubemap = Shader.PropertyToID("_Cubemap");
            public static readonly int _Mip = Shader.PropertyToID("_Mip");
            public static readonly int _MipSize = Shader.PropertyToID("_MipSize");
            public static readonly int _Exposure = Shader.PropertyToID("_Exposure");
        }

        internal static class Strings
        {
            public static readonly NameAndTooltip Exposure = new() { name = "Exposure", tooltip = "Exposure in EV applied to the cubemap previews." };
            public static readonly NameAndTooltip FaceSize = new() { name = "Preview Face Size", tooltip = "Size in pixels of one cube face in the previews." };
            public static readonly NameAndTooltip InputSource = new() { name = "Source", tooltip = "Reflection Capture is the skybox capture the specular reflection is filtered from. Ambient Capture is the capture the diffuse ambient probe is convolved from (the ambient color or gradient in Color and Gradient ambient modes)." };
            public static readonly NameAndTooltip InputResolution = new() { name = "Resolution", tooltip = "Face size of the selected capture." };
            public static readonly NameAndTooltip SHSource = new() { name = "SH Source", tooltip = "Before Intensity is the convolved sky probe that URP writes into RenderSettings.ambientProbe. After Intensity is the probe shaders receive, scaled by Ambient Intensity." };
        }

        class CubemapPreview : DebugUI.Widget
        {
            public Func<Texture> getCubemap;
            public int mipCount = 1;
            public Func<float> getExposure;
            public Func<int> getFaceSize;
            public string emptyText;

#if ENABLE_UIELEMENTS_MODULE && UNITY_ENABLE_CHECKS
            protected override VisualElement Create()
            {
                var root = new VisualElement();
                var emptyLabel = new Label(emptyText);
                root.Add(emptyLabel);

                var row = new VisualElement();
                row.style.flexDirection = FlexDirection.Row;
                row.style.flexWrap = Wrap.Wrap;
                root.Add(row);

                var images = new Image[mipCount];
                var targets = new RenderTexture[mipCount];
                for (int mip = 0; mip < mipCount; ++mip)
                {
                    var cell = new VisualElement();
                    cell.style.marginRight = 4;
                    cell.style.marginBottom = 4;
                    if (mipCount > 1)
                        cell.Add(new Label($"Mip {mip}"));
                    images[mip] = new Image { scaleMode = ScaleMode.ScaleToFit };
                    cell.Add(images[mip]);
                    row.Add(cell);
                }

                Material crossMaterial = null;
                var properties = new MaterialPropertyBlock();

                void ReleaseTargets()
                {
                    for (int mip = 0; mip < mipCount; ++mip)
                    {
                        if (targets[mip] != null)
                        {
                            targets[mip].Release();
                            CoreUtils.Destroy(targets[mip]);
                            targets[mip] = null;
                        }
                        images[mip].image = null;
                    }
                }

                void Refresh()
                {
                    Texture cubemap = getCubemap();
                    var debugShaders = GraphicsSettings.GetRenderPipelineSettings<UniversalRenderPipelineDebugShaders>();
                    bool available = cubemap != null && cubemap.dimension == TextureDimension.Cube && debugShaders?.cubemapCrossDebugPS != null;
                    emptyLabel.style.display = available ? DisplayStyle.None : DisplayStyle.Flex;
                    row.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!available)
                        return;

                    if (crossMaterial == null)
                        crossMaterial = CoreUtils.CreateEngineMaterial(debugShaders.cubemapCrossDebugPS);

                    int faceSize = Mathf.Max(1, getFaceSize());
                    var cmd = CommandBufferPool.Get("Environment Probe Debug Preview");
                    for (int mip = 0; mip < mipCount; ++mip)
                    {
                        if (targets[mip] == null || targets[mip].height != 3 * faceSize)
                        {
                            if (targets[mip] != null)
                            {
                                targets[mip].Release();
                                CoreUtils.Destroy(targets[mip]);
                            }
                            targets[mip] = CreateCrossTarget(faceSize);
                            images[mip].image = targets[mip];
                            images[mip].style.width = 4 * faceSize;
                            images[mip].style.height = 3 * faceSize;
                        }
                        RecordCross(cmd, crossMaterial, cubemap, mip, getExposure(), targets[mip], properties);
                    }
                    Graphics.ExecuteCommandBuffer(cmd);
                    CommandBufferPool.Release(cmd);
                    for (int mip = 0; mip < mipCount; ++mip)
                        images[mip].MarkDirtyRepaint();
                }

                IVisualElementScheduledItem refresh = null;
                root.RegisterCallback<AttachToPanelEvent>(_ =>
                {
                    Refresh();
                    refresh = root.schedule.Execute(Refresh).Every(100);
                });
                root.RegisterCallback<DetachFromPanelEvent>(_ =>
                {
                    refresh?.Pause();
                    ReleaseTargets();
                    CoreUtils.Destroy(crossMaterial);
                    crossMaterial = null;
                });
                return root;
            }
#endif
        }

        class SphericalHarmonicsGrid : DebugUI.Widget
        {
            public Func<EnvironmentProbeDebugSHSource> getSource;

#if ENABLE_UIELEMENTS_MODULE && UNITY_ENABLE_CHECKS
            protected override VisualElement Create()
            {
                const float cellWidth = 96.0f;

                var root = new VisualElement();
                var emptyLabel = new Label("No convolved ambient probe yet.");
                root.Add(emptyLabel);

                var grid = new VisualElement();
                root.Add(grid);
                var valueLabels = new Label[s_CoefficientNames.Length];
                foreach (int[] coefficients in s_CoefficientRows)
                {
                    var row = new VisualElement();
                    row.style.flexDirection = FlexDirection.Row;
                    row.style.justifyContent = Justify.Center;
                    foreach (int coefficient in coefficients)
                    {
                        var cell = new VisualElement();
                        cell.style.width = cellWidth;
                        cell.style.marginBottom = 6;
                        var nameLabel = new Label(s_CoefficientNames[coefficient]);
                        nameLabel.style.unityFontStyleAndWeight = FontStyle.Bold;
                        cell.Add(nameLabel);
                        valueLabels[coefficient] = new Label();
                        cell.Add(valueLabels[coefficient]);
                        row.Add(cell);
                    }
                    grid.Add(row);
                }

                void Refresh()
                {
                    bool available = TryGetProbe(getSource(), out SphericalHarmonicsL2 probe);
                    emptyLabel.style.display = available ? DisplayStyle.None : DisplayStyle.Flex;
                    grid.style.display = available ? DisplayStyle.Flex : DisplayStyle.None;
                    if (!available)
                        return;
                    for (int coefficient = 0; coefficient < valueLabels.Length; ++coefficient)
                        valueLabels[coefficient].text = FormatCoefficient(probe, coefficient);
                }

                Refresh();
                root.schedule.Execute(Refresh).Every(100);
                return root;
            }
#endif
        }

        internal static class WidgetFactory
        {
            internal static DebugUI.Widget CreateExposure(DebugDisplaySettingsEnvironmentProbe data) => new DebugUI.FloatField
            {
                nameAndTooltip = Strings.Exposure,
                getter = () => data.exposure,
                setter = value => data.exposure = value,
                min = () => -10.0f,
                max = () => 10.0f,
                incStep = 0.5f,
                decimals = 1
            };

            internal static DebugUI.Widget CreateFaceSize(DebugDisplaySettingsEnvironmentProbe data) => new DebugUI.IntField
            {
                nameAndTooltip = Strings.FaceSize,
                getter = () => data.previewFaceSize,
                setter = value => data.previewFaceSize = value,
                min = () => 8,
                max = () => 256,
                incStep = 8,
                incStepMult = 32
            };

            internal static DebugUI.Widget CreateInputSource(DebugDisplaySettingsEnvironmentProbe data) => new DebugUI.EnumField
            {
                nameAndTooltip = Strings.InputSource,
                autoEnum = typeof(EnvironmentProbeDebugInput),
                getter = () => (int)data.inputSource,
                setter = value => data.inputSource = (EnvironmentProbeDebugInput)value,
                getIndex = () => (int)data.inputSource,
                setIndex = value => data.inputSource = (EnvironmentProbeDebugInput)value
            };

            internal static DebugUI.Widget CreateInputResolution(DebugDisplaySettingsEnvironmentProbe data) => new DebugUI.Value
            {
                nameAndTooltip = Strings.InputResolution,
                getter = () =>
                {
                    Texture cubemap = GetInputCubemap(data.inputSource);
                    if (cubemap == null)
                        return "-";
                    bool shared = data.inputSource == EnvironmentProbeDebugInput.ReflectionCapture && probeSystem.ReflectionSharesAmbientCapture;
                    return $"{cubemap.width} x {cubemap.width}, {cubemap.mipmapCount} mips{(shared ? " (shared with the ambient capture)" : "")}";
                }
            };

            internal static DebugUI.Widget CreateInputPreview(DebugDisplaySettingsEnvironmentProbe data) => new CubemapPreview
            {
                displayName = "Input Preview",
                getCubemap = () => GetInputCubemap(data.inputSource),
                mipCount = 1,
                getExposure = () => data.exposure,
                getFaceSize = () => data.previewFaceSize,
                emptyText = "No capture yet. Is URP the active pipeline?"
            };

            internal static DebugUI.Widget CreateSpecularPreview(DebugDisplaySettingsEnvironmentProbe data) => new CubemapPreview
            {
                displayName = "Specular Mips",
                getCubemap = GetFilteredReflection,
                mipCount = GGXCubemapConvolution.RequiredMipCount,
                getExposure = () => data.exposure,
                getFaceSize = () => data.previewFaceSize,
                emptyText = "Not filtered yet. The skybox is captured and filtered when it changes; a custom reflection skips filtering."
            };

            internal static DebugUI.Widget CreateSHSource(DebugDisplaySettingsEnvironmentProbe data) => new DebugUI.EnumField
            {
                nameAndTooltip = Strings.SHSource,
                autoEnum = typeof(EnvironmentProbeDebugSHSource),
                getter = () => (int)data.shSource,
                setter = value => data.shSource = (EnvironmentProbeDebugSHSource)value,
                getIndex = () => (int)data.shSource,
                setIndex = value => data.shSource = (EnvironmentProbeDebugSHSource)value
            };

            internal static DebugUI.Widget CreateSHGrid(DebugDisplaySettingsEnvironmentProbe data) => new SphericalHarmonicsGrid
            {
                displayName = "SH Coefficients",
                getSource = () => data.shSource
            };
        }

        [DisplayInfo(name = "Environment Probe", order = 5)]
        internal class SettingsPanel : DebugDisplaySettingsPanel<DebugDisplaySettingsEnvironmentProbe>
        {
            public SettingsPanel(DebugDisplaySettingsEnvironmentProbe data)
                : base(data)
            {
                AddWidget(new DebugUI.Foldout
                {
                    displayName = "Preview",
                    opened = true,
                    children = { WidgetFactory.CreateExposure(data), WidgetFactory.CreateFaceSize(data) }
                });
                AddWidget(new DebugUI.Foldout
                {
                    displayName = "Sky Input",
                    opened = true,
                    children = { WidgetFactory.CreateInputSource(data), WidgetFactory.CreateInputResolution(data), WidgetFactory.CreateInputPreview(data) }
                });
                AddWidget(new DebugUI.Foldout
                {
                    displayName = "Specular Environment",
                    opened = true,
                    children = { WidgetFactory.CreateSpecularPreview(data) }
                });
                AddWidget(new DebugUI.Foldout
                {
                    displayName = "Diffuse Ambient Probe",
                    opened = true,
                    children = { WidgetFactory.CreateSHSource(data), WidgetFactory.CreateSHGrid(data) }
                });
            }
        }

        #region IDebugDisplaySettingsData

        /// <inheritdoc/>
        public bool AreAnySettingsActive => false;

        /// <inheritdoc/>
        IDebugDisplaySettingsPanelDisposable IDebugDisplaySettingsData.CreatePanel()
        {
            return new SettingsPanel(this);
        }

        #endregion
    }
}
#endif
