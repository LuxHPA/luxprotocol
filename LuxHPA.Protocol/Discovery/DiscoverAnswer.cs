// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Net;
using System.Text.Json;

namespace LuxHPA.Protocol.Discovery;

/// <summary>
/// The answer of a LuxDSP server to a <see cref="DiscoverRequest"/>, sent back to the player as one UDP datagram:
/// the JSON object with <c>type</c> <c>luxdsp</c> and the fields of the record
/// </summary>
/// <param name="Name">The host name of the server</param>
/// <param name="ProtocolVersion">The <see cref="LuxHPA.Protocol.ProtocolVersion"/> the server speaks</param>
/// <param name="Address">
/// The IP address the server listens on, when it listens on one address; null when it listens on every address, and
/// the player takes the source of the answer
/// </param>
/// <param name="Port">The HTTP port of the server, nonzero</param>
public sealed record DiscoverAnswer(string Name, uint ProtocolVersion, string? Address, ushort Port)
{
    #region Public methods

    /// <summary>Reads a datagram as an answer</summary>
    /// <param name="datagram">The bytes received</param>
    /// <returns>
    /// The answer; null when the datagram is not a JSON object of type <c>luxdsp</c> with a name within the bounds of
    /// the player information, a protocol version, a nonzero port and, when present, an IP address
    /// </returns>
    public static DiscoverAnswer? Read(ReadOnlySpan<byte> datagram)
    {
        bool server = false;
        string? name = null;
        uint? version = null;
        string? address = null;
        ushort port = 0;
        try
        {
            Utf8JsonReader json = new Utf8JsonReader(datagram);
            if (!json.Read() || json.TokenType != JsonTokenType.StartObject)
                return null;

            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                if (json.ValueTextEquals("type"u8))
                {
                    json.Read();
                    server = json.TokenType == JsonTokenType.String && json.ValueTextEquals("luxdsp"u8);
                }
                else if (json.ValueTextEquals("name"u8))
                {
                    json.Read();
                    name = json.TokenType == JsonTokenType.String ? json.GetString() : null;
                }
                else if (json.ValueTextEquals("protocol_version"u8))
                {
                    json.Read();
                    version = json.TokenType == JsonTokenType.Number && json.TryGetUInt32(out uint read) ? read : null;
                }
                else if (json.ValueTextEquals("address"u8))
                {
                    json.Read();
                    address = json.TokenType == JsonTokenType.String ? json.GetString() : null;
                }
                else if (json.ValueTextEquals("port"u8))
                {
                    json.Read();
                    port = json.TokenType == JsonTokenType.Number && json.TryGetUInt16(out ushort read) ? read : (ushort)0;
                }
                else
                {
                    json.Read();
                }

                json.Skip();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        if (!server || name is null || !PlayerInfo.IsInfoText(name) || version is not { } protocolVersion || port == 0
            || (address is not null && !IPAddress.TryParse(address, out _)))
            return null;

        return new DiscoverAnswer(name, protocolVersion, address, port);
    }

    /// <summary>The datagram of the answer</summary>
    /// <returns>The UTF-8 JSON</returns>
    public byte[] ToBytes()
    {
        ArrayBufferWriter<byte> datagram = new ArrayBufferWriter<byte>();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(datagram))
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "luxdsp"u8);
            writer.Field("name"u8, this.Name);
            writer.Field("protocol_version"u8, this.ProtocolVersion);
            // A server that listens on every address leaves the field out
            if (this.Address is not null)
                writer.Field("address"u8, this.Address);
            writer.Field("port"u8, this.Port);
            writer.WriteEndObject();
        }

        return datagram.WrittenSpan.ToArray();
    }

    #endregion
}
