// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: answers <see cref="QueryDevice"/></summary>
    public sealed record DeviceQueried : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The id of the request</summary>
        public required WireU64 RequestId { get; init; }

        /// <summary>The device read</summary>
        public required DeviceRef Device { get; init; }

        /// <summary>What the device takes; null when the read failed</summary>
        public DeviceCapabilities? Capabilities { get; init; }

        /// <summary>Whether the device has the control that hardware volume drives</summary>
        public required bool HardwareVolume { get; init; }

        /// <summary>Why the read failed</summary>
        public new string? Error { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (RequireOutputRequest(this.RequestId) is { } request)
                return request;

            if (this.Device.Validate(false) is not null || (this.Error is not null && !PlayerInfo.IsInfoText(this.Error))
                || this.Capabilities?.IsWithinBounds() == false)
                return TypeError.InvalidDevice;

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "device_queried"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.Field("device"u8, this.Device);
            writer.Field("capabilities"u8, this.Capabilities);
            writer.Field("hardware_volume"u8, this.HardwareVolume);
            writer.Field("error"u8, this.Error);
            writer.WriteEndObject();
        }
    }
}
