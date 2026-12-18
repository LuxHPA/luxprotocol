// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Player to server: a button of the LMS remote, at any time of the session, which the server passes to LMS as IR
    /// at the player clock <see cref="PlayerJiffies"/>
    /// </summary>
    public sealed record Ir : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>Player clock when the button was pressed</summary>
        public required uint PlayerJiffies { get; init; }

        /// <summary>The 32-bit code of the button in the IR file of LMS</summary>
        public required uint Code { get; init; }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "ir"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("player_jiffies"u8, this.PlayerJiffies);
            writer.Field("code"u8, this.Code);
            writer.WriteEndObject();
        }
    }
}
