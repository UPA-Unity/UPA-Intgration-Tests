using System;
using UnityEngine.TestRunner.TestProtocol;

namespace UnityEngine.TestTools
{
    // A named timing span reported over the Unity Test Protocol. Outside a UTP run, calls only validate their arguments.
    // Main thread only. SpanContext picks the parent and decides when an open span is abandoned.
    internal sealed class CustomSpan : IDisposable
    {
        string m_SpanId;

        CustomSpan(string spanId)
        {
            m_SpanId = spanId;
        }

        public static CustomSpan Begin(string name)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("A span needs a non-empty name.", nameof(name));
            return new CustomSpan(SpanContext.BeginCustom(name));
        }

        // A span measured elsewhere. A time of unspecified kind is treated as UTC.
        public static void Record(string name, DateTime startUtc, DateTime endUtc)
        {
            if (string.IsNullOrEmpty(name))
                throw new ArgumentException("A span needs a non-empty name.", nameof(name));
            var startMs = ToUnixMs(startUtc);
            var endMs = ToUnixMs(endUtc);
            if (endMs < startMs)
                throw new ArgumentException("endUtc can't be before startUtc.", nameof(endUtc));

            SpanContext.RecordCustom(name, startMs, endMs);
        }

        // Only the first call has an effect.
        public void Dispose()
        {
            var spanId = m_SpanId;
            m_SpanId = null;
            SpanContext.EndCustom(spanId);
        }

        static ulong ToUnixMs(DateTime time)
        {
            var utc = time.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(time, DateTimeKind.Utc) : time.ToUniversalTime();
            var ms = new DateTimeOffset(utc).ToUnixTimeMilliseconds();
            return ms <= 0 ? 0UL : (ulong)ms;
        }
    }
}
