// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: replaces the capabilities declared in <see cref="Hello"/></summary>
    public sealed record CapabilitiesChanged : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The formats the player accepts now</summary>
        public required Capabilities Capabilities { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => this.Capabilities.Validate();

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "capabilities_changed"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("capabilities"u8, this.Capabilities);
            writer.WriteEndObject();
        }
    }
}
