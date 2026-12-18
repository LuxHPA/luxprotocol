// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// What a player accepts, declared in <see cref="ControlMessage.Hello"/> and
/// <see cref="ControlMessage.CapabilitiesChanged"/>
/// </summary>
public sealed record Capabilities : IJsonWritable
{
    /// <summary>Every format tuple the player accepts, without duplicates</summary>
    public required ValueList<AudioFormat> Formats { get; init; }

    /// <summary>Largest audio data per block the player accepts, at most 256 KiB</summary>
    public required uint MaxAudioPayload { get; init; }

    /// <summary>Checks the format count, the payload limit and every format</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidCapabilities"/> for any failure</returns>
    public TypeError? Validate()
    {
        int count = this.Formats.Count;
        if (count == 0 || count > ProtocolLimits.MaxCapabilities)
            return TypeError.InvalidCapabilities;

        if (this.MaxAudioPayload == 0 || this.MaxAudioPayload > ProtocolLimits.MaxAudioData)
            return TypeError.InvalidCapabilities;

        for (int index = 0; index < this.Formats.Count; index++)
        {
            if (this.Formats[index].Validate() is not null)
                return TypeError.InvalidCapabilities;

            for (int earlier = 0; earlier < index; earlier++)
            {
                if (this.Formats[earlier] == this.Formats[index])
                    return TypeError.InvalidCapabilities;
            }
        }

        return null;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("formats"u8, this.Formats);
        writer.Field("max_audio_payload"u8, this.MaxAudioPayload);
        writer.WriteEndObject();
    }
}
