using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework.Interfaces;
using NUnit.Framework.Internal;
using NUnit.Framework.Internal.Commands;
using UnityEngine.TestRunner.NUnitExtensions.Runner;

namespace UnityEngine.TestTools
{
    // Resumes CoreCLR GC stress while a test runs and pauses it again afterwards, so whole suites can be stress
    // tested without opting in test by test. Only has an effect on CoreCLR started with GC stress, which starts
    // with stress paused; everywhere else SetGCStressPaused is a no-op.
    // TestCommandBuilder adds it twice:
    // - Around the test method: every test body is stressed.
    // - Around EnumerableSetUpTearDownCommand, once per fixture: for the first test of each fixture, everything
    //   from [UnitySetUp]/[SetUp] to [TearDown]/[UnityTearDown] is stressed too. The other tests of the fixture run
    //   the same SetUp and TearDown code, so stressing it again would mostly cost time. Fixtures already stressed
    //   are kept in a static set, which a domain reload clears, so after a reload a fixture can be stressed again.
    // CompositeWorkItem also stresses [OneTimeSetUp]/[OneTimeTearDown] (ResumeIfEnabled, StressSteps), which run
    // once per fixture outside the per-test chain.
    // Coroutine tests, [UnitySetUp]/[UnityTearDown] and IEnumerator or async one-time methods are stressed only
    // inside each step of their enumerator: stress is paused at every yield, so neither the frames between steps,
    // domain reloads they yield for, nor nested enumerators they yield (the runner drives those) are stressed.
    // Enabled by the -gc-stress-tests command line argument, or by CORECLR_GC_STRESS=2 (the GCStress mode) in the
    // environment: the same switches make the runtime start with GC stress (Bootstrap_CoreCLR.cpp), so one variable
    // enables both.
    // A build made with -sCORECLR_GC_STRESS=1 always starts with GC stress, but still needs one of them to stress tests.
    // With -gc-stress-startup as well, the runtime does not pause stress after initialization, so editor startup runs
    // stressed until the first stress scope here ends and pauses it.
    internal class GCStressTestCommand : DelegatingTestCommand
    {
        const string k_CommandLineArg = "-gc-stress-tests";
        const string k_EnvironmentVariable = "CORECLR_GC_STRESS";

        public static readonly bool IsEnabled =
            Array.IndexOf(Environment.GetCommandLineArgs(), k_CommandLineArg) >= 0 ||
            Environment.GetEnvironmentVariable(k_EnvironmentVariable) == "2";

        // Matches the UTR --timeout of the GC stress jobs: 20 times the default 180 s.
        const int k_TimeoutMultiplier = 20;

        static readonly HashSet<string> s_StressedFixtures = new HashSet<string>();

        readonly bool m_OncePerFixture;

        // Stressed tests run many times slower, so their time limits are scaled.
        public static int ScaleTimeout(int timeout)
        {
            return IsEnabled ? (int)Math.Min((long)timeout * k_TimeoutMultiplier, int.MaxValue) : timeout;
        }

        GCStressTestCommand(TestCommand innerCommand, bool oncePerFixture)
            : base(innerCommand)
        {
            m_OncePerFixture = oncePerFixture;
        }

        // Only an enumerable inner command gets an enumerable wrapper, so that UnityLogCheckDelegatingCommand runs
        // every other test through Execute, as without stress: an exception such as Assert.Pass ends the test there
        // without checking its logs.
        public static TestCommand Wrap(TestCommand innerCommand, bool oncePerFixture = false)
        {
            return innerCommand is IEnumerableTestMethodCommand
                ? new EnumerableGCStressTestCommand(innerCommand, oncePerFixture)
                : new GCStressTestCommand(innerCommand, oncePerFixture);
        }

        public override TestResult Execute(ITestExecutionContext context)
        {
            if (!ShouldStress())
                return innerCommand.Execute(context);

            using (StressScope.Resume())
                return innerCommand.Execute(context);
        }

        // Stresses the code that runs until disposed, when GC stress testing is enabled.
        internal static StressScope ResumeIfEnabled() => IsEnabled ? StressScope.Resume() : default;

        // Stresses each step of the enumerable, when GC stress testing is enabled.
        internal static IEnumerable StressSteps(IEnumerable steps) => IsEnabled ? StressEachStep(steps) : steps;

        static IEnumerable StressEachStep(IEnumerable steps)
        {
            var enumerator = steps.GetEnumerator();
            try
            {
                while (true)
                {
                    bool hasNext;
                    using (StressScope.Resume())
                        hasNext = enumerator.MoveNext();

                    if (!hasNext)
                        yield break;

                    yield return enumerator.Current;
                }
            }
            finally
            {
                (enumerator as IDisposable)?.Dispose();
            }
        }

        // True for every test, or with oncePerFixture only for the first test of its fixture.
        bool ShouldStress()
        {
            if (!m_OncePerFixture)
                return true;

            // [TestCase] and [TestCaseSource] tests sit under a parameterized method suite, so walk up to the fixture.
            ITest fixture = Test.Parent;
            while (fixture != null && fixture is not TestFixture)
                fixture = fixture.Parent;

            return s_StressedFixtures.Add(fixture?.FullName ?? Test.FullName);
        }

        // Resumes stress until disposed. A struct, so the scopes allocate nothing.
        // Scopes nest on one thread (the once-per-fixture scope around the test body scope), so only the outermost
        // scope of a thread resumes and pauses stress.
        // Currently tests run one at a time (CompositeWorkItem.RunChildren runs children sequentially).
        // SetGCStressPaused is a single flag, not a count, so if scopes on two threads overlapped the first to end
        // would pause stress for the rest of the other test. Overlap is reported as an error instead of silently
        // losing stress coverage.
        internal readonly struct StressScope : IDisposable
        {
            [ThreadStatic] static int s_ThreadDepth;
            static int s_ActiveThreads;

            readonly bool m_Active;

            StressScope(bool active) => m_Active = active;

            public static StressScope Resume()
            {
                if (s_ThreadDepth++ == 0)
                {
                    if (System.Threading.Interlocked.Increment(ref s_ActiveThreads) > 1)
                        Debug.LogError("GC stress: tests overlap. GCStressTestCommand assumes tests run one at a time; " +
                            "the overlapping tests are only partly stressed.");

                    UnityEngine.Diagnostics.Utils.SetGCStressPaused(false);
                }

                return new StressScope(true);
            }

            // default(StressScope), from ResumeIfEnabled with stress testing off, did not resume and does nothing.
            public void Dispose()
            {
                if (!m_Active)
                    return;

                if (--s_ThreadDepth == 0)
                {
                    UnityEngine.Diagnostics.Utils.SetGCStressPaused(true);
                    System.Threading.Interlocked.Decrement(ref s_ActiveThreads);
                }
            }
        }

        sealed class EnumerableGCStressTestCommand : GCStressTestCommand, IEnumerableTestMethodCommand
        {
            public EnumerableGCStressTestCommand(TestCommand innerCommand, bool oncePerFixture)
                : base(innerCommand, oncePerFixture)
            {
            }

            public IEnumerable ExecuteEnumerable(ITestExecutionContext context)
            {
                var steps = ((IEnumerableTestMethodCommand)innerCommand).ExecuteEnumerable(context);
                return ShouldStress() ? StressEachStep(steps) : steps;
            }
        }
    }
}
