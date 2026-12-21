// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: asks for the devices of a player the server configures</summary>
    public sealed record ListDevices : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>Nonzero id chosen by the server; the answer carries it back</summary>
        public required WireU64 RequestId { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => RequireOutputRequest(this.RequestId);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "list_devices"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.WriteEndObject();
        }
    }
}
