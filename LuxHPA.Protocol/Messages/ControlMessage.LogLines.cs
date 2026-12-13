using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: answers <see cref="LogRequest"/></summary>
    public sealed record LogLines : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>Nonzero id chosen by the server; the answer carries it back</summary>
        public required WireU64 RequestId { get; init; }

        /// <summary>Up to 32 lines, with growing sequences</summary>
        public required ValueList<LogLine> Lines { get; init; }

        /// <summary>Sequence of the latest line of the player</summary>
        public required WireU64 LatestSequence { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            TypeError? error = RequireRequest(this.RequestId);
            if (error.HasValue)
                return error;

            if (this.Lines.Count > ProtocolLimits.MaxLogLines)
                return TypeError.InvalidLog;

            ulong previous = 0;
            foreach (LogLine line in this.Lines)
            {
                TypeError? lineError = line.Validate();
                if (lineError.HasValue)
                    return lineError;

                if (line.Sequence.Value <= previous || line.Sequence.Value > this.LatestSequence.Value)
                    return TypeError.InvalidLog;

                previous = line.Sequence.Value;
            }

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "log_lines"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.Field("lines"u8, this.Lines);
            writer.Field("latest_sequence"u8, this.LatestSequence);
            writer.WriteEndObject();
        }
    }
}
