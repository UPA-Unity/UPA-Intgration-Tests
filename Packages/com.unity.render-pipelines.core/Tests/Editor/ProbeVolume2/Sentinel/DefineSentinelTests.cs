// Deliberately not wrapped in #if ADAPTIVE_PROBE_VOLUMES_V2: this assembly compiles in every project that tests
// rp-core, so a run that expects APV2 but compiled without the define fails instead of running zero APV2 tests,
// and a run that does not expect it fails if the define leaks in.
//
// Tested: ADAPTIVE_PROBE_VOLUMES_V2 is compiled in exactly when the editor gets -expect-adaptive-probe-volumes-v2,
// and the define-constrained rp-core ProbeVolume2 assemblies are loaded exactly then.
// Not tested: player build targets (the APV2 tests are editor-only); the URP ProbeVolume2 assemblies, which the
// URP sentinel covers.
using System;
using System.Linq;
using NUnit.Framework;
using UnityEngine.Assemblies;

namespace UnityEditor.Rendering.ProbeVolume2.Tests
{
    class DefineSentinelTests
    {
        const string k_ExpectDefineArgument = "-expect-adaptive-probe-volumes-v2";

#if ADAPTIVE_PROBE_VOLUMES_V2
        const bool k_DefineCompiledIn = true;
#else
        const bool k_DefineCompiledIn = false;
#endif

        static readonly string[] k_ConstrainedAssemblies =
        {
            "Unity.RenderPipelines.Core.ProbeVolume2.Runtime",
            "Unity.RenderPipelines.Core.ProbeVolume2.Editor",
            "Unity.RenderPipelines.Core.ProbeVolume2.Editor.Tests",
        };

        static bool RunExpectsDefine => Array.IndexOf(Environment.GetCommandLineArgs(), k_ExpectDefineArgument) >= 0;

        static string FailureMessage =>
            $"ADAPTIVE_PROBE_VOLUMES_V2 compiled in: {k_DefineCompiledIn}. {k_ExpectDefineArgument} on the command line: {RunExpectsDefine}.";

        [Test]
        public void ScriptingDefine_RunDoesNotExpectIt_IsNotCompiledIn()
        {
            if (!RunExpectsDefine)
                Assert.IsFalse(k_DefineCompiledIn, FailureMessage);
        }

        [Test]
        public void ScriptingDefine_RunExpectsIt_IsCompiledIn()
        {
            if (RunExpectsDefine)
                Assert.IsTrue(k_DefineCompiledIn, FailureMessage);
        }

        [TestCaseSource(nameof(k_ConstrainedAssemblies))]
        public void ConstrainedAssembly_AnyRun_IsLoadedOnlyWithTheDefine(string assemblyName)
        {
            bool loaded = CurrentAssemblies.GetLoadedAssemblies().Any(a => a.GetName().Name == assemblyName);
            Assert.AreEqual(k_DefineCompiledIn, loaded, $"{assemblyName} loaded: {loaded}. {FailureMessage}");
        }
    }
}
