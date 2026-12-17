namespace UnityEngine.TestTools
{
    // Receives the files a test run announces through TestArtifact. Main thread only.
    internal interface ITestRunArtifactListener
    {
        // path is absolute.
        void Publish(string path, bool allowOverwrite);
    }
}
