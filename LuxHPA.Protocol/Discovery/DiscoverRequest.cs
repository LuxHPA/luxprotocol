// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace LuxHPA.Protocol.Discovery;

/// <summary>
/// The question a player broadcasts to find the LuxDSP servers of its network: one UDP datagram, the JSON object
/// <c>{"type":"discover"}</c>, sent to <see cref="Port"/>. A server answers with a <see cref="DiscoverAnswer"/>.
/// </summary>
public sealed record DiscoverRequest
{
    #region Constants

    /// <summary>The UDP port the servers answer the question on</summary>
    public const int Port = 8790;

    #endregion

    #region Public methods

    /// <summary>Reads a datagram as the question</summary>
    /// <param name="datagram">The bytes received</param>
    /// <returns>The question; null when the datagram is not a JSON object of type <c>discover</c></returns>
    public static DiscoverRequest? Read(ReadOnlySpan<byte> datagram)
    {
        bool discover = false;
        try
        {
            Utf8JsonReader json = new Utf8JsonReader(datagram);
            if (!json.Read() || json.TokenType != JsonTokenType.StartObject)
                return null;

            while (json.Read() && json.TokenType == JsonTokenType.PropertyName)
            {
                bool type = json.ValueTextEquals("type"u8);
                json.Read();
                if (type)
                    discover = json.TokenType == JsonTokenType.String && json.ValueTextEquals("discover"u8);
                json.Skip();
            }
        }
        catch (JsonException)
        {
            return null;
        }

        return discover ? new DiscoverRequest() : null;
    }

    /// <summary>The datagram of the question</summary>
    /// <returns>The UTF-8 JSON</returns>
    public byte[] ToBytes() => "{\"type\":\"discover\"}"u8.ToArray();

    #endregion
}
