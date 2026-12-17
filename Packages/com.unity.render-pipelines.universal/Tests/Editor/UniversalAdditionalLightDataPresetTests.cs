using NUnit.Framework;
using UnityEditor.Presets;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace UnityEditor.Rendering.Universal.Tests
{
    [TestFixture]
    class UniversalAdditionalLightDataPresetTests
    {
        const string k_PresetPath = "Assets/UniversalAdditionalLightDataPresetTests.preset";
        const float k_PresetAngularDiameter = 2.5f;

        PresetType m_PresetType;
        DefaultPreset[] m_PreviousDefaultPresets;
        GameObject m_LightObject;

        [SetUp]
        public void SetUp()
        {
            var source = new GameObject("Preset Source").AddComponent<UniversalAdditionalLightData>();
            source.softShadowQuality = SoftShadowQuality.High;
            source.softShadowAngularDiameter = k_PresetAngularDiameter;
            var preset = new Preset(source);
            Object.DestroyImmediate(source.gameObject);
            AssetDatabase.CreateAsset(preset, k_PresetPath);

            m_PresetType = preset.GetPresetType();
            m_PreviousDefaultPresets = Preset.GetDefaultPresetsForType(m_PresetType);
            Preset.SetDefaultPresetsForType(m_PresetType, new[] { new DefaultPreset(string.Empty, preset) });

            m_LightObject = ObjectFactory.CreateGameObject("Light", typeof(Light));
        }

        [TearDown]
        public void TearDown()
        {
            if (m_LightObject != null)
                Object.DestroyImmediate(m_LightObject);
            Preset.SetDefaultPresetsForType(m_PresetType, m_PreviousDefaultPresets);
            AssetDatabase.DeleteAsset(k_PresetPath);
            Undo.ClearAll();
        }

        [Test]
        public void SerializedLight_AddsAdditionalLightDataWithDefaultPreset()
        {
            Assert.IsFalse(m_LightObject.TryGetComponent<UniversalAdditionalLightData>(out _), "The Light should start without additional data.");

            var serializedObject = new SerializedObject(m_LightObject.GetComponent<Light>());
            var serializedLight = new UniversalRenderPipelineSerializedLight(serializedObject, new LightEditor.Settings(serializedObject));

            Assert.AreEqual(SoftShadowQuality.High, serializedLight.additionalLightData.softShadowQuality);
            Assert.AreEqual(k_PresetAngularDiameter, serializedLight.additionalLightData.softShadowAngularDiameter);
        }

        [Test]
        public void SerializedLight_AddingAdditionalLightData_CanBeUndone()
        {
            Undo.IncrementCurrentGroup();
            var serializedObject = new SerializedObject(m_LightObject.GetComponent<Light>());
            new UniversalRenderPipelineSerializedLight(serializedObject, new LightEditor.Settings(serializedObject));
            Assert.IsTrue(m_LightObject.TryGetComponent<UniversalAdditionalLightData>(out _));

            Undo.PerformUndo();

            Assert.IsFalse(m_LightObject.TryGetComponent<UniversalAdditionalLightData>(out _));
        }
    }
}
