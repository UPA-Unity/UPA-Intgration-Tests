using UnityEngine.TestRunner.TestProtocol;

namespace UnityEditor.TestTools.TestRunner.UnityTestProtocol
{
    // Writes the span context's spans to the editor log as CustomSpan messages.
    internal class UtpSpanSink : ISpanSink
    {
        readonly IUtpLogger m_Logger;

        public UtpSpanSink(IUtpLogger logger)
        {
            m_Logger = logger;
        }

        public void Write(CustomSpanEvent span)
        {
            if (span.phase == CustomSpanEvent.BeginPhase)
            {
                m_Logger.Log(new CustomSpanStartedMessage
                {
                    name = span.name,
                    spanId = span.spanId,
                    parentSpanId = span.parentSpanId,
                });
                return;
            }

            var message = new CustomSpanFinishedMessage
            {
                phase = span.phase,
                name = span.name,
                duration = span.durationMs,
                spanId = span.spanId,
                parentSpanId = span.parentSpanId,
            };
            if (span.endMs is { } endMs)
                message.time = endMs;
            m_Logger.Log(message);
        }
    }
}
