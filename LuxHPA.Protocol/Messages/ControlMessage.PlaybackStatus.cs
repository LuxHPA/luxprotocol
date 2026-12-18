// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: state and presented position of the epoch</summary>
    public sealed record PlaybackStatus : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>State of the epoch</summary>
        public required PlaybackState State { get; init; }

        /// <summary>Position presented at the DAC at <see cref="ObservedJiffies"/></summary>
        public required WireU64 Position { get; init; }

        /// <summary>How the position was obtained</summary>
        public required PositionQuality PositionQuality { get; init; }

        /// <summary>Units accepted and not yet passed to the output</summary>
        public required WireU64 BufferedUnits { get; init; }

        /// <summary>Audio data bytes consumed in the epoch so far</summary>
        public required WireU64 TotalConsumedBytes { get; init; }

        /// <summary>Times the output ran out of audio while playing this epoch and the audio then resumed</summary>
        public required WireU64 Underruns { get; init; }

        /// <summary>Player clock when the message is sent</summary>
        public required uint PlayerJiffies { get; init; }

        /// <summary>Player clock at the instant <see cref="Position"/> was observed</summary>
        public required uint ObservedJiffies { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireEpoch(this.Epoch);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "playback_status"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("state"u8, this.State);
            writer.Field("position"u8, this.Position);
            writer.Field("position_quality"u8, this.PositionQuality);
            writer.Field("buffered_units"u8, this.BufferedUnits);
            writer.Field("total_consumed_bytes"u8, this.TotalConsumedBytes);
            writer.Field("underruns"u8, this.Underruns);
            writer.Field("player_jiffies"u8, this.PlayerJiffies);
            writer.Field("observed_jiffies"u8, this.ObservedJiffies);
            writer.WriteEndObject();
        }
    }
}
