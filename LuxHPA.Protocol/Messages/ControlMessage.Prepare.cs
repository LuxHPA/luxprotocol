// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: opens a new epoch in <see cref="Format"/></summary>
    public sealed record Prepare : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>Format of the audio of the epoch</summary>
        public required AudioFormat Format { get; init; }

        /// <summary>Position of the first audio block</summary>
        public required WireU64 StartPosition { get; init; }

        /// <summary>
        /// Output units that, from <see cref="StartPosition"/>, precede the content the epoch starts from: the common
        /// delay of the DSP chain
        /// </summary>
        public required WireU64 LatencyUnits { get; init; }

        /// <summary>
        /// Identifies the conversion and the profile the epoch is processed with, and changes whenever either changes:
        /// an output kept open for an epoch of another value reopens
        /// </summary>
        public required WireU64 Processing { get; init; }

        /// <summary>
        /// Units of the decoded PCM the decoder drops at the start of the epoch, its pre-skip; present exactly with an
        /// <see cref="AudioFormat.Opus"/> format
        /// </summary>
        public uint? CodecDelayUnits { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            TypeError? error = RequireEpoch(this.Epoch) ?? this.Format.Validate();
            if (error.HasValue)
                return error;

            if ((this.Format is AudioFormat.Opus) != this.CodecDelayUnits.HasValue)
                return TypeError.InvalidFormat;

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "prepare"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("format"u8, this.Format);
            writer.Field("start_position"u8, this.StartPosition);
            writer.Field("latency_units"u8, this.LatencyUnits);
            writer.Field("processing"u8, this.Processing);
            writer.Field("codec_delay_units"u8, this.CodecDelayUnits);
            writer.WriteEndObject();
        }
    }
}
