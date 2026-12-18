// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// What a <c>hello</c> of another <see cref="LuxHPA.Protocol.ProtocolVersion"/>, or without one, tells of the player,
/// read without the contract of this version: a field is kept only when it has the shape and the bounds of this
/// version, otherwise it is null
/// </summary>
/// <param name="PlayerId">The player id</param>
/// <param name="Name">The name of the player</param>
/// <param name="Version">The release version of the player program, from <c>info.version.version</c></param>
/// <param name="Os">The operating system of the player, from <c>info.platform.os</c></param>
/// <param name="ProtocolVersion">The protocol version of the player; null when it sends none</param>
public sealed record HelloPreview(string? PlayerId, string? Name, string? Version, string? Os, uint? ProtocolVersion)
{
    #region Internal methods

    /// <summary>
    /// Reads <paramref name="body"/> as a <c>hello</c> whose protocol version is not
    /// <see cref="LuxHPA.Protocol.ProtocolVersion.Current"/>: only <c>type</c>, <c>player_id</c>, <c>name</c>,
    /// <c>info.version.version</c>, <c>info.platform.os</c> and <c>protocol_version</c> are read, every other field
    /// is skipped
    /// </summary>
    /// <param name="body">The JSON of a control message</param>
    /// <returns>
    /// The preview; null when the body is not a JSON object of type <c>hello</c> or carries the protocol version of
    /// this build, which the strict decoding reads
    /// </returns>
    internal static HelloPreview? Read(ReadOnlySequence<byte> body)
    {
        string? type = null;
        string? playerId = null;
        string? name = null;
        string? version = null;
        string? os = null;
        uint? protocolVersion = null;

        try
        {
            Utf8JsonReader json = new Utf8JsonReader(body);
            if (!json.Read() || json.TokenType != JsonTokenType.StartObject)
                return null;

            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                if (json.ValueTextEquals("type"u8))
                {
                    type = ReadText(ref json);
                }
                else if (json.ValueTextEquals("player_id"u8))
                {
                    playerId = ReadText(ref json);
                }
                else if (json.ValueTextEquals("name"u8))
                {
                    name = ReadText(ref json);
                }
                else if (json.ValueTextEquals("protocol_version"u8))
                {
                    json.Read();
                    protocolVersion = json.TokenType == JsonTokenType.Number && json.TryGetUInt32(out uint read) ? read : null;
                    json.Skip();
                }
                else if (json.ValueTextEquals("info"u8))
                {
                    json.Read();
                    if (json.TokenType != JsonTokenType.StartObject)
                    {
                        json.Skip();
                        continue;
                    }
                    while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
                    {
                        if (json.ValueTextEquals("version"u8))
                        {
                            version = ReadNested(ref json, "version"u8);
                        }
                        else if (json.ValueTextEquals("platform"u8))
                        {
                            os = ReadNested(ref json, "os"u8);
                        }
                        else
                        {
                            json.Read();
                            json.Skip();
                        }
                    }
                }
                else
                {
                    json.Read();
                    json.Skip();
                }
            }
        }
        catch (JsonException)
        {
            return null;
        }

        if (type != "hello" || protocolVersion == LuxHPA.Protocol.ProtocolVersion.Current)
            return null;

        return new HelloPreview(
            playerId is not null && Identity.PlayerId.Validate(playerId) is null ? playerId : null,
            name is not null && PlayerInfo.IsInfoText(name) ? name : null,
            version is not null && PlayerInfo.IsInfoText(version) ? version : null,
            os is not null && PlayerInfo.IsInfoText(os) ? os : null,
            protocolVersion);
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The string value of the property the reader stands on; null for another kind of value, which is skipped
    /// </summary>
    /// <param name="json">The reader, on a property name</param>
    /// <returns>The string, or null</returns>
    private static string? ReadText(ref Utf8JsonReader json)
    {
        json.Read();
        if (json.TokenType == JsonTokenType.String)
            return json.GetString();

        json.Skip();
        return null;
    }

    /// <summary>
    /// The string <paramref name="field"/> of the object the property the reader stands on holds; null when the value
    /// is not an object or the field is not a string
    /// </summary>
    /// <param name="json">The reader, on a property name</param>
    /// <param name="field">The name of the field in the object</param>
    /// <returns>The string, or null</returns>
    private static string? ReadNested(ref Utf8JsonReader json, ReadOnlySpan<byte> field)
    {
        string? value = null;

        json.Read();
        if (json.TokenType != JsonTokenType.StartObject)
        {
            json.Skip();
            return null;
        }
        while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
        {
            if (json.ValueTextEquals(field))
            {
                string? text = ReadText(ref json);
                value ??= text;
            }
            else
            {
                json.Read();
                json.Skip();
            }
        }
        return value;
    }

    #endregion
}
