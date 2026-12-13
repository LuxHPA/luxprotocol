using LuxHPA.Protocol.Json;
using System.Text;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// One line of the player log, returned in <see cref="ControlMessage.LogLines"/>
/// </summary>
public sealed record LogLine : IJsonWritable
{
    /// <summary>Nonzero, one more than the previous line of the player process</summary>
    public required WireU64 Sequence { get; init; }

    /// <summary>Player clock when the line was logged</summary>
    public required uint PlayerJiffies { get; init; }

    /// <summary>Level of the line</summary>
    public required LogLevel Level { get; init; }

    /// <summary>Component that logged the line, 1 to 32 bytes</summary>
    public required string Component { get; init; }

    /// <summary>Text of the line, 1 to 512 bytes</summary>
    public required string Message { get; init; }

    /// <summary>Checks the sequence and the length and characters of the strings</summary>
    /// <returns><see langword="null"/>, <see cref="TypeError.EmptyString"/> or <see cref="TypeError.InvalidLog"/></returns>
    internal TypeError? Validate()
    {
        if (this.Sequence.Value == 0)
            return TypeError.InvalidLog;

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
        writer.Field("sequence"u8, this.Sequence);
        writer.Field("player_jiffies"u8, this.PlayerJiffies);
        writer.Field("level"u8, this.Level);
        writer.Field("component"u8, this.Component);
        writer.Field("message"u8, this.Message);
        writer.WriteEndObject();
    }
}
