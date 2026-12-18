// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: refuses the handshake</summary>
    public sealed record Reject : ControlMessage
    {
        /// <summary>Why the handshake is refused</summary>
        public required RejectCode Code { get; init; }

        /// <summary>Readable detail, nonempty</summary>
        public required string Message { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => string.IsNullOrEmpty(this.Message) ? TypeError.EmptyString : null;

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "reject"u8);
            writer.Field("code"u8, this.Code);
            writer.Field("message"u8, this.Message);
            writer.WriteEndObject();
        }
    }
}
