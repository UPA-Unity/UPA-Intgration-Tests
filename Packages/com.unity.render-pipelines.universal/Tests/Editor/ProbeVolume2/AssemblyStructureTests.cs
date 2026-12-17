#if ADAPTIVE_PROBE_VOLUMES_V2
// Tested: the URP ProbeVolume2 runtime asmdef references no editor-only assembly, written by name or as
// GUID:<asmdef guid>.
// Not tested: that the assembly is absent when the define is off; DefineSentinelTests covers that in every run
// that tests URP.
using System.Linq;
using NUnit.Framework;
using UnityEditor.Compilation;
using UnityEditorInternal;
using UnityEngine;

namespace UnityEditor.Rendering.Universal.ProbeVolume2.Tests
{
    class AssemblyStructureTests
    {
        const string k_UrpRuntime = "Unity.RenderPipelines.Universal.ProbeVolume2.Runtime";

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
        public void UrpRuntimeAsmdef_References_IncludeNoEditorOnlyAssembly()
        {
            var editorOnly = CompilationPipeline.GetAssemblies()
                .Where(a => (a.flags & AssemblyFlags.EditorAssembly) != 0)
                .Select(a => a.name)
                .ToHashSet();
            var asmdef = LoadAsmdefAtPath(CompilationPipeline.GetAssemblyDefinitionFilePathFromAssemblyName(k_UrpRuntime));
            var offending = asmdef.references.Select(ReferencedAssemblyName).Where(editorOnly.Contains).ToArray();
            Assert.IsEmpty(offending, $"{k_UrpRuntime} references editor-only assemblies: {string.Join(", ", offending)}.");
        }
    }
}
#endif
