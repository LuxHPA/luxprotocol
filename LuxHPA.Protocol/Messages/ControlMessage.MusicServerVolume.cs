// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Server to player, after <see cref="SessionReady"/> and whenever it changes: whether the levels the player takes
    /// outside the music server go back to the music server
    /// </summary>
    public sealed record MusicServerVolume : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>
        /// True when the server has an active control of the music server, which takes the volume of the player: the
        /// player reports its levels with <see cref="DeviceVolumeChanged"/>. False when the player follows the volume
        /// of the music server one way and sends no level of its own.
        /// </summary>
        public required bool Returns { get; init; }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "server_volume"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("returns"u8, this.Returns);
            writer.WriteEndObject();
        }
    }
}
