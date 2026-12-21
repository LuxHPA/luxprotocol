// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: answers <see cref="ListDevices"/></summary>
    public sealed record Devices : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The id of the request</summary>
        public required WireU64 RequestId { get; init; }

        /// <summary>The native backends of the build of the player, each once</summary>
        public required ValueList<OutputBackend> Backends { get; init; }

        /// <summary>
        /// The devices, in the order the player lists them, at most <see cref="ProtocolLimits.MaxListedDevices"/>
        /// and <see cref="ProtocolLimits.MaxDeviceList"/> bytes
        /// </summary>
        [JsonPropertyName("devices")]
        public required ValueList<ListedDevice> Listed { get; init; }

        /// <summary>Why the list is empty, when the player could not read it</summary>
        public new string? Error { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (RequireOutputRequest(this.RequestId) is { } request)
                return request;

            if (this.Listed.Count > ProtocolLimits.MaxListedDevices || (this.Error is not null && !PlayerInfo.IsInfoText(this.Error)))
                return TypeError.InvalidDevice;

            for (int index = 0; index < this.Backends.Count; index++)
            {
                OutputBackend backend = this.Backends[index];
                if (new DeviceRef { Backend = backend }.Validate(false) is not null)
                    return TypeError.InvalidDevice;

                for (int earlier = 0; earlier < index; earlier++)
                {
                    if (this.Backends[earlier] == backend)
                        return TypeError.InvalidDevice;
                }
            }

            int bytes = 0;
            foreach (ListedDevice device in this.Listed)
            {
                if (device.Validate() is { } invalid)
                    return invalid;

                bytes += device.ListBytes;
            }

            return bytes > ProtocolLimits.MaxDeviceList ? TypeError.InvalidDevice : null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "devices"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.Field("backends"u8, this.Backends);
            writer.Field("devices"u8, this.Listed);
            writer.Field("error"u8, this.Error);
            writer.WriteEndObject();
        }
    }
}
