// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Player to server, unsolicited: the lines the player logged at the level the server set, in the order they were
    /// written
    /// </summary>
    public sealed record LogLines : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>Lines the player dropped before this batch, since the previous batch</summary>
        public required WireU64 Dropped { get; init; }

        /// <summary>The lines, at most <see cref="ProtocolLimits.MaxLogBatch"/> bytes together</summary>
        public required ValueList<LogLine> Lines { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            int bytes = 0;
            foreach (LogLine line in this.Lines)
            {
                TypeError? lineError = line.Validate();
                if (lineError.HasValue)
                    return lineError;

                bytes += LogLine.BatchBytes(line.Component, line.Message);
                if (bytes > ProtocolLimits.MaxLogBatch)
                    return TypeError.InvalidLog;
            }

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "log_lines"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("dropped"u8, this.Dropped);
            writer.Field("lines"u8, this.Lines);
            writer.WriteEndObject();
        }
    }
}
