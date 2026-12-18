// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Server to player: no audio follows past <see cref="NextSequence"/> and <see cref="EndPosition"/>, the exclusive
    /// end
    /// </summary>
    public sealed record EndOfStream : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>Sequence of the block after the last one</summary>
        public required WireU64 NextSequence { get; init; }

        /// <summary>Position after the last unit</summary>
        public required WireU64 EndPosition { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireEpoch(this.Epoch);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "end_of_stream"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("next_sequence"u8, this.NextSequence);
            writer.Field("end_position"u8, this.EndPosition);
            writer.WriteEndObject();
        }
    }
}
