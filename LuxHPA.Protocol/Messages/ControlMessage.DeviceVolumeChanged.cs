// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Player to server: the player took a level outside the music server, by the keys of the DAC, another mixer or
    /// the application that embeds it, at any time of the session. The player reports it as its neutral volume, which
    /// the server converts to the volume curve of the music server and sends there.
    /// </summary>
    public sealed record DeviceVolumeChanged : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>
        /// The neutral volume, <c>0..=100</c>: where the level lies on the device scale of the player, from its lowest
        /// level at 0 to its highest at 100
        /// </summary>
        public required int NeutralVolume { get; init; }

        /// <summary>What the hardware control holds</summary>
        public required DeviceVolume Device { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (this.NeutralVolume < 0 || this.NeutralVolume > ProtocolLimits.MaxVolume)
                return TypeError.InvalidVolume;

            return this.Device.Validate();
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "device_volume_changed"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("neutral_volume"u8, this.NeutralVolume);
            writer.Field("device"u8, this.Device);
            writer.WriteEndObject();
        }
    }
}
