// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Keepalive, sent by both sides at the interval of <see cref="Welcome"/></summary>
    public sealed record Heartbeat : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>
        /// Opaque value, which the player sends back in its answer to each heartbeat of the server. Each side takes any
        /// message of the other, a heartbeat of any nonce included, as a sign of life
        /// </summary>
        public required WireU64 Nonce { get; init; }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "heartbeat"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("nonce"u8, this.Nonce);
            writer.WriteEndObject();
        }
    }
}
