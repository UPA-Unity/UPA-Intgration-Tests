#if UNITY_EDITOR
using UnityEditor;
using UnityEngine.InputSystem.EnhancedTouch;

namespace UnityEngine.InputSystem.Editor
{
    internal static class TouchSimulationEditorInitializer
    {
        internal static void RegisterSettingsHandlers()
        {
            InputSystem.onSettingsChange += OnSettingsChanged;
            InputSystem.onBeforeUpdate += ReEnableAfterCodeReload;
        }

        private static void ReEnableAfterCodeReload()
        {
            OnSettingsChanged();
            InputSystem.onBeforeUpdate -= ReEnableAfterCodeReload;
        }

        private static void OnSettingsChanged()
        {
            if (InputEditorUserSettings.simulateTouch)
                TouchSimulation.Enable();
            else
                TouchSimulation.Disable();
        }
    }

    [CustomEditor(typeof(TouchSimulation))]
    internal class TouchSimulationEditor : UnityEditor.Editor
    {
        public void OnDisable()
        {
            new InputComponentEditorAnalytic(InputSystemComponent.TouchSimulation).Send();
        }
    }
}
#endif // UNITY_EDITOR
