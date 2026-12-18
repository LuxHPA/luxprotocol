// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: cumulative permission to send audio data bytes</summary>
    public sealed record Credit : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>Audio data bytes the server may have sent in the epoch so far</summary>
        public required WireU64 TotalGrantedBytes { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => Validate(this.Epoch);

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer) => Write(writer, this.Session, this.Epoch, this.TotalGrantedBytes);

        /// <summary>Checks the fields of a credit, as <see cref="Validate()"/> does</summary>
        /// <param name="epoch">The epoch</param>
        /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidEpoch"/></returns>
        internal static TypeError? Validate(WireU64 epoch) => RequireEpoch(epoch);

        /// <summary>Writes a credit of these fields, as <see cref="Write(Utf8JsonWriter)"/> does</summary>
        /// <param name="writer">The writer</param>
        /// <param name="session">Session of <see cref="Welcome"/></param>
        /// <param name="epoch">The epoch, nonzero</param>
        /// <param name="totalGrantedBytes">Audio data bytes the server may have sent in the epoch so far</param>
        internal static void Write(Utf8JsonWriter writer, SessionId session, WireU64 epoch, WireU64 totalGrantedBytes)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "credit"u8);
            writer.Field("session"u8, session);
            writer.Field("epoch"u8, epoch);
            writer.Field("total_granted_bytes"u8, totalGrantedBytes);
            writer.WriteEndObject();
        }
    }
}
