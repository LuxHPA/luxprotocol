// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// What a reconnecting player holds of its session, sent in <see cref="ControlMessage.Hello"/> to resume it
/// </summary>
public sealed record SessionResume : IJsonWritable
{
    /// <summary>The <see cref="ControlMessage.Welcome.ResumeToken"/> of the session</summary>
    public required ResumeToken Token { get; init; }

    /// <summary>The epoch the player has open, or null</summary>
    public required WireU64? Epoch { get; init; }

    /// <summary>The first block of <see cref="Epoch"/> the player has not received whole; zero without an epoch</summary>
    public required WireU64 NextSequence { get; init; }

    /// <summary>The last credit the player granted in <see cref="Epoch"/>; zero without an epoch</summary>
    public required WireU64 TotalGrantedBytes { get; init; }

    /// <summary>Checks that the figures of the epoch are zero without an epoch</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidHandshake"/></returns>
    public TypeError? Validate()
    {
        if (this.Epoch is null && (this.NextSequence.Value != 0 || this.TotalGrantedBytes.Value != 0))
            return TypeError.InvalidHandshake;

        return null;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("token"u8, this.Token);
        writer.Field("epoch"u8, this.Epoch);
        writer.Field("next_sequence"u8, this.NextSequence);
        writer.Field("total_granted_bytes"u8, this.TotalGrantedBytes);
        writer.WriteEndObject();
    }
}
