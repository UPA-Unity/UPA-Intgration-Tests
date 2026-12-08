using System;
using System.Diagnostics;
using System.Text.Json.Serialization;

namespace UnityEditor.TestTools.TestRunner.UnityTestProtocol
{
    [Serializable]
    internal abstract class Message
    {
        // Negative order keeps the header ahead of every subclass's fields, as the rest of UTP
        // writes it; System.Text.Json otherwise emits derived members before base ones.
        [JsonPropertyOrder(-5)] public string type;
        // Milliseconds since unix epoch
        [JsonPropertyOrder(-4)] public ulong time;
        [JsonPropertyOrder(-3)] public int version;
        [JsonPropertyOrder(-2)] public string phase;
        [JsonPropertyOrder(-1)] public int processId;

        protected Message()
        {
            version = 2;
            phase = "Immediate";
            processId = Process.GetCurrentProcess().Id;
            AddTimeStamp();
        }

        public void AddTimeStamp()
        {
            time = Convert.ToUInt64((DateTime.UtcNow - new DateTime(1970, 1, 1)).TotalMilliseconds);
        }
    }
}
