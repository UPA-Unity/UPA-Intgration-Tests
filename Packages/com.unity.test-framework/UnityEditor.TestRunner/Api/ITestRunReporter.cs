using UnityEngine.TestTools;

namespace UnityEditor.TestTools.TestRunner.Api
{
    // A test run's tests, suites, the custom spans inside them and the files they produce, as one unit.
    internal interface ITestRunReporter : ICallbacks, ITestRunSpanListener, ITestRunArtifactListener
    {
        // The reporter's own output in the log, kept out of the tests' output.
        bool IsOwnLogMessage(string message);
    }
}
