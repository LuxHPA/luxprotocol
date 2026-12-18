// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Server to player: resumes so that the resume point reaches the DAC at <see cref="DeadlineJiffies"/>
    /// </summary>
    public sealed record ResumeAt : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>Nonzero id, growing within the epoch</summary>
        public required WireU64 CommandId { get; init; }

        /// <summary>Player clock at which the resume point is presented</summary>
        public required uint DeadlineJiffies { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireEpoch(this.Epoch) ?? RequireCommand(this.CommandId);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "resume_at"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("command_id"u8, this.CommandId);
            writer.Field("deadline_jiffies"u8, this.DeadlineJiffies);
            writer.WriteEndObject();
        }
    }
}
