#if (UNITY_EDITOR || PACKAGE_DOCS_GENERATION)
using System;
using System.Collections.Generic;
using UnityEditor;

namespace UnityEngine.InputSystem.Editor
{
    /// <summary>
    /// This class controls all required plugins and extension packages are installed for the InputSystem.
    /// </summary>
    /// <remarks>
    /// For some platforms, the InputSystem requires additional plugins to be installed. This class checks if the required plugins are installed and throws a warning if they are not.
    /// </remarks>
    public class InputSystemPluginControl
    {
        // Platform extension packages call RegisterPlatform from their own [InitializeOnLoad] static constructors,
        // which run after every [OnCodeInitializing] method. Delay the check until they have registered.
        internal static void ScheduleCheckForExtension()
        {
            EditorApplication.delayCall += CheckForExtension;
        }

        private static void CheckForExtension()
        {
            EditorApplication.delayCall -= CheckForExtension;
            ThrowWarningOnMissingPlugin();
        }

        // This static HashSet is reset on every code reload, before platform extension packages register again.
        // This is pre-populated with the list of platforms that don't need a extra platform specific input system package to add platform specific functionality.
        private static HashSet<BuildTarget> s_supportedBuildTargets = new HashSet<BuildTarget>()
        {
            BuildTarget.StandaloneOSX,
            BuildTarget.StandaloneWindows,
            BuildTarget.iOS,
            BuildTarget.Android,
            BuildTarget.StandaloneWindows64,
            BuildTarget.WebGL,
            BuildTarget.WSAPlayer,
            BuildTarget.StandaloneLinux64,
            BuildTarget.tvOS,
            BuildTarget.LinuxHeadlessSimulation,
            BuildTarget.EmbeddedLinux,
            BuildTarget.QNX,
            BuildTarget.VisionOS,
            (BuildTarget)49,
            BuildTarget.NoTarget
        };

        static bool BuildTargetNeedsPlugin()
        {
            BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
            foreach (var platform in s_supportedBuildTargets)
            {
                if (platform == target) return false;
            }
            return true;
        }

        private const string PlugInName = "com.unity.inputsystem.";

        /// <summary>
        /// Used to register extensions externally to the InputSystem, this is needed for all Platforms that require a plugin to be installed.
        /// </summary>
        /// <remarks>
        /// This method is internally called by the InputSystem package extensions to register the PlugIn. This can be called for custom extensions on custom platforms.
        /// </remarks>
        public static void RegisterPlatform(BuildTarget target)
        {
            s_supportedBuildTargets.Add(target);
        }

        private static bool IsPluginInstalled()
        {
            var registeredPackages = UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages();
            var plugInName = PlugInName + EditorUserBuildSettings.activeBuildTarget.ToString();
            foreach (var package in registeredPackages)
            {
                if (package.name.Equals(plugInName, StringComparison.InvariantCultureIgnoreCase))
                    return true;
            }
            return false;
        }

        private static void ThrowWarningOnMissingPlugin()
        {
            if (!BuildTargetNeedsPlugin())
                return;
            if (!IsPluginInstalled())
                Debug.LogError("Active Input Handling is set to InputSystem, but no Plugin for " + EditorUserBuildSettings.activeBuildTarget + " was found. Please install the missing InputSystem package extensions.");
        }
    }
}
#endif
