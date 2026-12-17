using System;
using System.IO;

namespace UnityEngine.TestTools
{
    // A file a test produced, such as a result image; only its path is reported, nothing copies or uploads it.
    internal static class TestArtifact
    {
        // Set by the test run's reporter.
        internal static ITestRunArtifactListener Listener { get; set; }

        // allowOverwrite lets the file replace one collected earlier under the same name, as a retried test's does.
        public static void Publish(string path, bool allowOverwrite = false)
        {
            if (string.IsNullOrWhiteSpace(path))
                throw new ArgumentException("An artifact needs a path.", nameof(path));

            Listener?.Publish(Path.GetFullPath(path), allowOverwrite);
        }
    }
}
