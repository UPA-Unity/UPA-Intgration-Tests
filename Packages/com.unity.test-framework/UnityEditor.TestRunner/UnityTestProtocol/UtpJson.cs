using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace UnityEditor.TestTools.TestRunner.UnityTestProtocol
{
    // Writes UTP messages with unset fields left out, so a later message about the same span does not
    // assert a default over a value an earlier one set. The native producer does the same thing with
    // rapidjson (UnityTestProtocol.cpp, AddSpanMembers).
    internal static class UtpJson
    {
        static readonly JsonSerializerOptions k_Options = new JsonSerializerOptions
        {
            // The messages carry public fields, not properties.
            IncludeFields = true,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            // Keeps <, > and + literal in test names, as JsonUtility did. "Unsafe" means unsafe to
            // embed in HTML, which nothing does: UTR reserializes before writing TestResults.js.
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        // The runtime type is passed explicitly: serializing against the static Message type would
        // emit only the base fields.
        public static string Serialize(Message message) =>
            JsonSerializer.Serialize(message, message.GetType(), k_Options);
    }
}
