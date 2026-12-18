// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// One line of the player log, sent in <see cref="ControlMessage.LogLines"/>
/// </summary>
public sealed record LogLine : IJsonWritable
{
    /// <summary>Player clock when the line was logged; before the start of the clock it wraps below zero</summary>
    public required uint PlayerJiffies { get; init; }

    /// <summary>Level of the line</summary>
    public required LogLevel Level { get; init; }

    /// <summary>Component that logged the line, 1 to 32 bytes</summary>
    public required string Component { get; init; }

    /// <summary>Text of the line, 1 to 4096 bytes</summary>
    public required string Message { get; init; }

    /// <summary>
    /// The bytes a line counts in <see cref="ProtocolLimits.MaxLogBatch"/>: the UTF-8 of
    /// <paramref name="component"/> and <paramref name="message"/> plus <see cref="ProtocolLimits.LogLineOverhead"/>
    /// </summary>
    /// <param name="component">The component of the line</param>
    /// <param name="message">The text of the line</param>
    /// <returns>The bytes of the line</returns>
    public static int BatchBytes(string component, string message) =>
        Encoding.UTF8.GetByteCount(component) + Encoding.UTF8.GetByteCount(message) + ProtocolLimits.LogLineOverhead;

    /// <summary>Checks the length and characters of the strings</summary>
    /// <returns><see langword="null"/>, <see cref="TypeError.EmptyString"/> or <see cref="TypeError.InvalidLog"/></returns>
    internal TypeError? Validate()
    {
        if (string.IsNullOrEmpty(this.Component) || string.IsNullOrEmpty(this.Message))
            return TypeError.EmptyString;

        if (Encoding.UTF8.GetByteCount(this.Component) > ProtocolLimits.MaxLogComponent
            || Encoding.UTF8.GetByteCount(this.Message) > ProtocolLimits.MaxLogMessage
            || PlayerInfo.HasControl(this.Component)
            || PlayerInfo.HasControl(this.Message))
            return TypeError.InvalidLog;

        return null;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("player_jiffies"u8, this.PlayerJiffies);
        writer.Field("level"u8, this.Level);
        writer.Field("component"u8, this.Component);
        writer.Field("message"u8, this.Message);
        writer.WriteEndObject();
    }
}
