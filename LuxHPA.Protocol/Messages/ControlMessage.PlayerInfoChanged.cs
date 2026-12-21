// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: replaces the information declared in <see cref="Hello"/></summary>
    public sealed record PlayerInfoChanged : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The information that holds now, with its options and its device</summary>
        public required PlayerInfo Info { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() =>
            this.Info.Options is null || this.Info.Device is null ? TypeError.InvalidPlayerInfo : this.Info.Validate();

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "player_info_changed"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("info"u8, this.Info);
            writer.WriteEndObject();
        }
    }
}
