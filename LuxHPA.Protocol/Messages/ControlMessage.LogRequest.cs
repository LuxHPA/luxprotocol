using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: asks for log lines after <see cref="AfterSequence"/></summary>
    public sealed record LogRequest : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>Nonzero id chosen by the server; the answer carries it back</summary>
        public required WireU64 RequestId { get; init; }

        /// <summary>The lines after this sequence are requested</summary>
        public required WireU64 AfterSequence { get; init; }

        /// <summary>Most lines in the answer, 1 to 32</summary>
        public required uint MaxLines { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            TypeError? error = RequireRequest(this.RequestId);
            if (error.HasValue)
                return error;

            if (this.MaxLines == 0 || this.MaxLines > ProtocolLimits.MaxLogLines)
                return TypeError.InvalidLog;

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "log_request"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.Field("after_sequence"u8, this.AfterSequence);
            writer.Field("max_lines"u8, this.MaxLines);
            writer.WriteEndObject();
        }
    }
}
