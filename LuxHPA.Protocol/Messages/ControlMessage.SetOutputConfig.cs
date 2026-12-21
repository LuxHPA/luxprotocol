// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: gives a player the server configures its output</summary>
    public sealed record SetOutputConfig : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>Nonzero id chosen by the server; the answer carries it back</summary>
        public required WireU64 RequestId { get; init; }

        /// <summary>The output configuration</summary>
        public required OutputConfig Config { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireOutputRequest(this.RequestId) ?? this.Config.Validate();

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "set_output_config"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.Field("config"u8, this.Config);
            writer.WriteEndObject();
        }
    }
}
