#if UNITY_EDITOR
using Unity.Scripting.LifecycleManagement;
using UnityEditor;
using UnityEditor.Scripting.LifecycleManagement;
using UnityEngine.InputSystem.LowLevel;

namespace UnityEngine.InputSystem.Editor
{
    /// <summary>
    /// Connects the Input System to the Editor's code lifecycle: transitions between Edit mode and Play mode, and code
    /// reloads.
    /// </summary>
    /// <remarks>
    /// These callbacks are kept out of <see cref="InputSystemEditorInitializer"/> on purpose. Lifecycle methods are
    /// registered as soon as their assembly loads, by calling into the class that declares them, which runs that
    /// class's static constructor if it has one. Keeping them here means nothing touches
    /// <see cref="InputSystemEditorInitializer"/> before <see cref="OnCodeInitializing"/> initializes the Input System.
    ///
    /// <see cref="OnCodeInitializing"/> is the only <c>[OnCodeInitializing]</c> method in this assembly. Methods with
    /// the same lifecycle attribute run in no particular order within an assembly, so the Editor features that need
    /// setting up when code loads are called from it, in order, after the Input System is initialized. Assemblies
    /// that reference this one, such as the InputForUI plugin, run their <c>[OnCodeInitializing]</c> methods
    /// afterwards, and every assembly's run before any <c>[InitializeOnLoad]</c> static constructor. So user code
    /// that registers layouts from <c>[InitializeOnLoad]</c> finds the Input System initialized.
    /// </remarks>
    internal static partial class InputSystemEditorLifecycle
    {
        [OnCodeInitializing]
        private static void OnCodeInitializing()
        {
            // Runs when the Editor starts and after every code reload, once Unity has restored the serialized
            // InputSystemStateManager, so its saved state can be restored here.
            InputSystemEditorInitializer.InitializeInEditor();

            InputSystemPackageControl.SubscribePackageManagerEvent();
            InputSystemPluginControl.ScheduleCheckForExtension();
            TouchSimulationEditorInitializer.RegisterSettingsHandlers();
            HID.Editor.HIDSupportEditorInitializer.AddDeviceToolbarButton();
            #if UNITY_INPUT_SYSTEM_ENABLE_UI
            UI.Editor.InputSystemUIInputModuleEditor.OverrideInputModuleComponent();
            #endif
            AdvancedDropdownWindow.CloseOpenWindowsAfterCodeLoad();
        }

        // The play mode lifecycle callbacks run on more occasions than the EditorApplication play mode state event
        // did: around code reloads, and when the Editor starts or quits. InputSystemEditorInitializer.OnPlayModeChange
        // only handles actual round trips between Edit mode and Play mode, so the methods below filter out the other
        // occasions.
        //
        // [OnEnteringPlayMode] runs before the first scene loads, and [OnExitingPlayMode] after the scene is destroyed.
        // Play mode is set up in OnEnteringPlayMode, but the EnteredPlayMode and ExitingPlayMode changes are raised
        // after the first scene loads and from Application.quitting, which is where the event used to be raised.

        /// <summary>
        /// The state manager to track play mode transitions with, or <c>null</c> if they shouldn't be handled.
        /// </summary>
        /// <remarks>
        /// <see cref="InputSystem.s_Manager"/> is checked first because it is only set once
        /// <see cref="OnCodeInitializing"/> has initialized the Input System.
        ///
        /// Tests that install their own runtime (see <c>InputTestFixture</c>) simulate play mode changes by calling
        /// <see cref="InputSystemEditorInitializer.OnPlayModeChange"/> themselves, so actual changes are left alone
        /// while such a runtime is in use.
        /// </remarks>
        private static InputSystemStateManager stateManagerForPlayModeChanges =>
            InputSystem.s_Manager != null && InputRuntime.s_Instance is NativeInputRuntime
            ? InputSystemEditorInitializer.domainStateManager
            : null;

        [OnExitingEditMode]
        private static void OnExitingEditMode()
        {
            // Also runs before every code reload in Edit mode and when the Editor quits. Entering Play mode is
            // the only occasion when the Editor has already been asked to change play mode.
            if (!EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            var stateManager = stateManagerForPlayModeChanges;
            if (stateManager == null)
                return;

            stateManager.playModeTransition = InputSystemStateManager.PlayModeTransition.ExitedEditMode;
            InputSystemEditorInitializer.OnPlayModeChange(PlayModeStateChange.ExitingEditMode);
        }

        [OnEnteringPlayMode]
        private static void OnEnteringPlayMode()
        {
            // Also runs when Play mode is re-entered after a code reload in Play mode, which removes event handlers.
            Application.quitting -= OnApplicationQuitting;
            Application.quitting += OnApplicationQuitting;

            // That re-entry isn't a transition. OnCodeInitializing has run by then, so it's the transition state that
            // filters it out.
            var stateManager = stateManagerForPlayModeChanges;
            if (stateManager == null ||
                stateManager.playModeTransition != InputSystemStateManager.PlayModeTransition.ExitedEditMode)
                return;

            // Runs before the first scene loads, so Awake and OnEnable see the reset state, devices and enabled
            // project-wide actions, whether or not entering Play mode reloaded code. The transition itself completes
            // in OnFirstSceneLoaded.
            InputSystemEditorInitializer.ResetStaticsForPlayMode();
            InputSystemEditorInitializer.PrepareForPlayMode();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void OnFirstSceneLoaded()
        {
            // Runs every time Play mode is entered, also without a code or scene reload, but not after a code
            // reload in Play mode.
            var stateManager = stateManagerForPlayModeChanges;
            if (stateManager == null ||
                stateManager.playModeTransition != InputSystemStateManager.PlayModeTransition.ExitedEditMode)
                return;

            stateManager.playModeTransition = InputSystemStateManager.PlayModeTransition.EnteredPlayMode;
            InputSystemEditorInitializer.OnPlayModeChange(PlayModeStateChange.EnteredPlayMode);
        }

        private static void OnApplicationQuitting()
        {
            // In the Editor, only raised when exiting Play mode, before OnDisable and OnDestroy.
            BeginExitingPlayMode();
        }

        [OnExitingPlayMode]
        private static void OnExitingPlayMode()
        {
            // Also runs before a code reload in Play mode, after which the Editor is still playing.
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                return;

            Application.quitting -= OnApplicationQuitting;

            // Covers an exit that Application.quitting didn't handle, for example because a test runtime was in use.
            BeginExitingPlayMode();
        }

        private static void BeginExitingPlayMode()
        {
            var stateManager = stateManagerForPlayModeChanges;
            if (stateManager == null ||
                stateManager.playModeTransition == InputSystemStateManager.PlayModeTransition.None ||
                stateManager.playModeTransition == InputSystemStateManager.PlayModeTransition.ExitingPlayMode)
                return;

            stateManager.playModeTransition = InputSystemStateManager.PlayModeTransition.ExitingPlayMode;
            InputSystemEditorInitializer.OnPlayModeChange(PlayModeStateChange.ExitingPlayMode);
        }

        [OnEnteringEditMode]
        private static void OnEnteringEditMode()
        {
            // Also runs when the Editor starts and after every code reload in Edit mode. Only finish a round trip
            // that OnExitingEditMode started, including one where entering Play mode failed.
            var stateManager = stateManagerForPlayModeChanges;
            if (stateManager == null ||
                stateManager.playModeTransition == InputSystemStateManager.PlayModeTransition.None)
                return;

            stateManager.playModeTransition = InputSystemStateManager.PlayModeTransition.None;
            InputSystemEditorInitializer.OnPlayModeChange(PlayModeStateChange.EnteredEditMode);
        }

        [OnCodeDeinitializing]
        private static void OnCodeDeinitializing()
        {
            // Runs right before Unity serializes managed objects for a code reload, and when the Editor quits. Without
            // an initialized Input System, there's no state to save.
            if (InputSystem.s_Manager != null)
                InputSystemEditorInitializer.DeinitializeInEditor();
        }
    }
}
#endif
