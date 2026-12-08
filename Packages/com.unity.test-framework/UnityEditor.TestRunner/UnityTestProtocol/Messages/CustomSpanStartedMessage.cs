namespace UnityEditor.TestTools.TestRunner.UnityTestProtocol
{
    // A UnityEngine.TestTools.CustomSpan starting.
    internal class CustomSpanStartedMessage : Message
    {
        public string name;
        public string spanId;
        public string parentSpanId;

        public CustomSpanStartedMessage()
        {
            type = "CustomSpan";
            phase = "Begin";
        }
    }
}
