// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: the device opened for the epoch</summary>
    public sealed record Prepared : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>The format of <see cref="Prepare"/></summary>
        public required AudioFormat Format { get; init; }

        /// <summary>The latency of <see cref="Prepare"/></summary>
        public required WireU64 LatencyUnits { get; init; }

        /// <summary>The output the player opened</summary>
        public required OutputDevice Output { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireEpoch(this.Epoch) ?? this.Format.Validate() ?? this.Output.Validate();

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "prepared"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("format"u8, this.Format);
            writer.Field("latency_units"u8, this.LatencyUnits);
            writer.Field("output"u8, this.Output);
            writer.WriteEndObject();
        }
    }
}
