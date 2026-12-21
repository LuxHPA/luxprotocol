// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Player to server: the device of the configuration is missing when the player needs it; the player waits for it
    /// and declares its formats again when it returns
    /// </summary>
    public sealed record DeviceAbsent : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The missing device</summary>
        public required DeviceRef Device { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => this.Device.Validate(false);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "device_absent"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("device"u8, this.Device);
            writer.WriteEndObject();
        }
    }
}
