namespace UnityEditor.TestTools.TestRunner.UnityTestProtocol
{
    // A UnityEngine.TestTools.CustomSpan ending, or a recorded one as a Complete message whose time is its end.
    internal class CustomSpanFinishedMessage : Message
    {
        public string name;
        public ulong duration; // milliseconds
        public string spanId;
        public string parentSpanId;

        public CustomSpanFinishedMessage()
        {
            type = "CustomSpan";
            phase = "End";
        }
    }
}
