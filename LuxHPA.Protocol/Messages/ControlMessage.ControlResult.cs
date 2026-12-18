// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: progress of a duration command</summary>
    public sealed record ControlResult : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>The id of the command</summary>
        public required WireU64 CommandId { get; init; }

        /// <summary>How far the command has come</summary>
        public required ControlPhase Phase { get; init; }

        /// <summary>Position presented at the DAC</summary>
        public required WireU64 Position { get; init; }

        /// <summary>How the position was obtained</summary>
        public required PositionQuality PositionQuality { get; init; }

        /// <summary>
        /// Units actually skipped; only with <see cref="ControlPhase.Completed"/> or
        /// <see cref="ControlPhase.Superseded"/>
        /// </summary>
        public WireU64? AdvancedUnits { get; init; }

        /// <summary>Present exactly when the phase is <see cref="ControlPhase.Rejected"/></summary>
        public new ErrorCode? Error { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            TypeError? error = RequireEpoch(this.Epoch) ?? RequireCommand(this.CommandId);
            if (error.HasValue)
                return error;

            bool advances = this.Phase == ControlPhase.Completed || this.Phase == ControlPhase.Superseded;
            if ((this.Phase == ControlPhase.Rejected) != this.Error.HasValue || (!advances && this.AdvancedUnits.HasValue))
                return TypeError.InvalidCommand;

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "control_result"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("command_id"u8, this.CommandId);
            writer.Field("phase"u8, this.Phase);
            writer.Field("position"u8, this.Position);
            writer.Field("position_quality"u8, this.PositionQuality);
            writer.Field("advanced_units"u8, this.AdvancedUnits);
            writer.Field("error"u8, this.Error);
            writer.WriteEndObject();
        }
    }
}
