// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: pauses for <see cref="DurationMs"/></summary>
    public sealed record PauseFor : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>Nonzero id, growing within the epoch</summary>
        public required WireU64 CommandId { get; init; }

        /// <summary>Length of the pause, in milliseconds</summary>
        public required uint DurationMs { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireEpoch(this.Epoch) ?? RequireCommand(this.CommandId);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "pause_for"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("command_id"u8, this.CommandId);
            writer.Field("duration_ms"u8, this.DurationMs);
            writer.WriteEndObject();
        }
    }
}
