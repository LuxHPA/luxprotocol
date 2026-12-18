// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// Size of the device buffer the player requests. It travels in JSON as <c>{"milliseconds":40}</c> or
/// <c>{"frames":1764}</c>.
/// </summary>
/// <param name="Unit">The unit of <paramref name="Value"/></param>
/// <param name="Value">The size</param>
[JsonConverter(typeof(Converter))]
public readonly record struct BufferRequest(BufferRequestUnit Unit, uint Value)
{
    #region Internal methods

    /// <summary>Writes the request as a map of its unit to its value</summary>
    /// <param name="writer">The writer</param>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber(this.Unit == BufferRequestUnit.Milliseconds ? "milliseconds"u8 : "frames"u8, this.Value);
        writer.WriteEndObject();
    }

    #endregion

    #region Nested types

    /// <summary>The JSON converter of <see cref="BufferRequest"/>: a map of the unit to the size</summary>
    public sealed class Converter : JsonConverter<BufferRequest>
    {
        /// <inheritdoc />
        public override BufferRequest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            BufferRequestUnit unit;
            if (UnitRequest.ReadKey(ref reader, "milliseconds"u8))
            {
                unit = BufferRequestUnit.Milliseconds;
            }
            else if (reader.ValueTextEquals("frames"u8))
            {
                unit = BufferRequestUnit.Frames;
            }
            else
            {
                throw new JsonException("unknown buffer request");
            }

            return new BufferRequest(unit, UnitRequest.ReadValue(ref reader));
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, BufferRequest value, JsonSerializerOptions options) =>
            value.Write(writer);
    }

    #endregion
}

/// <summary>The unit of a <see cref="BufferRequest"/></summary>
public enum BufferRequestUnit
{
    /// <summary>A duration, in milliseconds</summary>
    Milliseconds,

    /// <summary>A size, in frames</summary>
    Frames,
}

/// <summary>
/// Period of the device buffer the player requests: a count per buffer or a size. It travels in JSON as
/// <c>{"count":4}</c> or <c>{"frames":441}</c>.
/// </summary>
/// <param name="Unit">The unit of <paramref name="Value"/></param>
/// <param name="Value">The count or the size</param>
[JsonConverter(typeof(Converter))]
public readonly record struct PeriodRequest(PeriodRequestUnit Unit, uint Value)
{
    #region Internal methods

    /// <summary>Writes the request as a map of its unit to its value</summary>
    /// <param name="writer">The writer</param>
    internal void Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.WriteNumber(this.Unit == PeriodRequestUnit.Count ? "count"u8 : "frames"u8, this.Value);
        writer.WriteEndObject();
    }

    #endregion

    #region Nested types

    /// <summary>The JSON converter of <see cref="PeriodRequest"/>: a map of the unit to the value</summary>
    public sealed class Converter : JsonConverter<PeriodRequest>
    {
        /// <inheritdoc />
        public override PeriodRequest Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            PeriodRequestUnit unit;
            if (UnitRequest.ReadKey(ref reader, "count"u8))
            {
                unit = PeriodRequestUnit.Count;
            }
            else if (reader.ValueTextEquals("frames"u8))
            {
                unit = PeriodRequestUnit.Frames;
            }
            else
            {
                throw new JsonException("unknown period request");
            }

            return new PeriodRequest(unit, UnitRequest.ReadValue(ref reader));
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, PeriodRequest value, JsonSerializerOptions options) =>
            value.Write(writer);
    }

    #endregion
}

/// <summary>The unit of a <see cref="PeriodRequest"/></summary>
public enum PeriodRequestUnit
{
    /// <summary>Periods per buffer</summary>
    Count,

    /// <summary>A period size, in frames</summary>
    Frames,
}

/// <summary>
/// Reads the map of one key and one 32-bit unsigned value that both requests travel as
/// </summary>
internal static class UnitRequest
{
    #region Public methods

    /// <summary>Moves to the key of the map and tells whether it is <paramref name="first"/></summary>
    /// <param name="reader">A reader on the start of the map</param>
    /// <param name="first">The first key the request knows</param>
    /// <returns>Whether the key is <paramref name="first"/>; the reader stays on the key</returns>
    /// <exception cref="JsonException">The token is not a map with a key</exception>
    public static bool ReadKey(ref Utf8JsonReader reader, ReadOnlySpan<byte> first)
    {
        if (reader.TokenType != JsonTokenType.StartObject
            || !reader.Read()
            || reader.TokenType != JsonTokenType.PropertyName)
            throw new JsonException("expected a map with one key");

        return reader.ValueTextEquals(first);
    }

    /// <summary>Reads the value after the key and the end of the map</summary>
    /// <param name="reader">A reader on the key</param>
    /// <returns>The value</returns>
    /// <exception cref="JsonException">The value is not a 32-bit unsigned number, or the map has more keys</exception>
    public static uint ReadValue(ref Utf8JsonReader reader)
    {
        if (!reader.Read() || reader.TokenType != JsonTokenType.Number || !reader.TryGetUInt32(out uint value)
            || !reader.Read() || reader.TokenType != JsonTokenType.EndObject)
            throw new JsonException("expected one 32-bit unsigned value");

        return value;
    }

    #endregion
}
