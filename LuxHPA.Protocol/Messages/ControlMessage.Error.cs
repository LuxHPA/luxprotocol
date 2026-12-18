// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: a player error; <see cref="Fatal"/> closes the session</summary>
    public sealed record Error : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>What failed</summary>
        public required ErrorCode Code { get; init; }

        /// <summary>Readable detail, nonempty</summary>
        public required string Message { get; init; }

        /// <summary>Whether the session closes</summary>
        public required bool Fatal { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => string.IsNullOrEmpty(this.Message) ? TypeError.EmptyString : RequireEpoch(this.Epoch);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "error"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("code"u8, this.Code);
            writer.Field("message"u8, this.Message);
            writer.Field("fatal"u8, this.Fatal);
            writer.WriteEndObject();
        }
    }
}
