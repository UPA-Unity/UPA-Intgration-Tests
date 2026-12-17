// Deliberately not wrapped in #if ADAPTIVE_PROBE_VOLUMES_V2: this assembly compiles in every project that tests
// URP, so it fails if a URP ProbeVolume2 assembly loads without the define or is missing with it.
//
// Tested: the define-constrained URP ProbeVolume2 assemblies are loaded exactly when ADAPTIVE_PROBE_VOLUMES_V2 is
// compiled in.
// Not tested: whether the run expects the define; the rp-core sentinel checks that against
// -expect-adaptive-probe-volumes-v2.
using System.Linq;
using NUnit.Framework;
using UnityEngine.Assemblies;

namespace UnityEditor.Rendering.Universal.ProbeVolume2.Tests
{
    class DefineSentinelTests
    {
#if ADAPTIVE_PROBE_VOLUMES_V2
        const bool k_DefineCompiledIn = true;
#else
        const bool k_DefineCompiledIn = false;
#endif

        static readonly string[] k_ConstrainedAssemblies =
        {
            "Unity.RenderPipelines.Universal.ProbeVolume2.Runtime",
            "Unity.RenderPipelines.Universal.ProbeVolume2.Editor.Tests",
        };

        [TestCaseSource(nameof(k_ConstrainedAssemblies))]
        public void ConstrainedAssembly_AnyRun_IsLoadedOnlyWithTheDefine(string assemblyName)
        {
            bool loaded = CurrentAssemblies.GetLoadedAssemblies().Any(a => a.GetName().Name == assemblyName);
            Assert.AreEqual(k_DefineCompiledIn, loaded, $"{assemblyName} loaded: {loaded}. ADAPTIVE_PROBE_VOLUMES_V2 compiled in: {k_DefineCompiledIn}.");
        }
    }
}
