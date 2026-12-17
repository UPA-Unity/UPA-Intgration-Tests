#if ADAPTIVE_PROBE_VOLUMES_V2
// Tested: the core runtime asmdef references only Unity.Burst, Unity.Collections and Unity.Mathematics, written by
// name or as GUID:<asmdef guid>, so core code cannot reach legacy rp-core state or editor-only code. Code that
// talks to legacy rp-core goes in a separate assembly that references this one.
// Not tested: that the ProbeVolume2 assemblies are absent when the define is off; DefineSentinelTests covers that
// in every run that tests rp-core.
using System.Linq;
using NUnit.Framework;
using UnityEditor.Compilation;
using UnityEditorInternal;
using UnityEngine;

namespace UnityEditor.Rendering.ProbeVolume2.Tests
{
    class AssemblyStructureTests
    {
        const string k_CoreRuntime = "Unity.RenderPipelines.Core.ProbeVolume2.Runtime";
        static readonly string[] k_AllowedCoreRuntimeReferences = { "Unity.Burst", "Unity.Collections", "Unity.Mathematics" };

        [System.Serializable]
        class AsmdefData
        {
            public string name;
            public string[] references = { };
        }

        static AsmdefData LoadAsmdefAtPath(string path)
        {
            var asset = string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<AssemblyDefinitionAsset>(path);
            Assert.IsNotNull(asset, $"Could not load asmdef at '{path}'.");
            return JsonUtility.FromJson<AsmdefData>(asset.text);
        }

        const string k_GuidPrefix = "GUID:";

        static string ReferencedAssemblyName(string reference) =>
            reference.StartsWith(k_GuidPrefix)
                ? LoadAsmdefAtPath(AssetDatabase.GUIDToAssetPath(reference.Substring(k_GuidPrefix.Length))).name
                : reference;

        [Test]
        public void CoreRuntimeAsmdef_References_AreOnlyBurstCollectionsAndMathematics()
        {
            var asmdef = LoadAsmdefAtPath(CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(k_CoreRuntime));
            var disallowed = asmdef.references.Select(ReferencedAssemblyName).Except(k_AllowedCoreRuntimeReferences).ToArray();
            Assert.IsEmpty(disallowed, $"{k_CoreRuntime} references {string.Join(", ", disallowed)}.");
        }
    }
}
#endif
