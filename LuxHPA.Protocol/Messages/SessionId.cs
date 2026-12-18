// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// Session the server assigns in <see cref="ControlMessage.Welcome"/>; every later message carries it. It travels in
/// JSON as 32 lower-case hex digits and in audio metadata as 16 raw bytes.
/// </summary>
[JsonConverter(typeof(Converter))]
public readonly record struct SessionId
{
    #region Fields

    /// <summary>
    /// The 16 bytes, big-endian
    /// </summary>
    private readonly UInt128 _value;

    #endregion

    #region Constructor

    /// <summary>
    /// Wraps a value read from its hex digits
    /// </summary>
    /// <param name="value">The value</param>
    private SessionId(UInt128 value)
    {
        this._value = value;
    }

    /// <summary>Wraps the raw bytes</summary>
    /// <param name="bytes">Exactly 16 bytes</param>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> does not hold exactly 16 bytes</exception>
    public SessionId(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 16)
            throw new ArgumentException("a session id has 16 bytes", nameof(bytes));

        this._value = BinaryPrimitives.ReadUInt128BigEndian(bytes);
    }

    #endregion

    #region Public methods

    /// <summary>The id as 32 lower-case hex digits</summary>
    /// <returns>The hex digits</returns>
    public override string ToString() => this._value.ToString("x32", null);

    #endregion

    #region Internal methods

    /// <summary>Writes the raw bytes, as they travel in audio metadata</summary>
    /// <param name="destination">At least 16 bytes</param>
    internal void WriteTo(Span<byte> destination) => BinaryPrimitives.WriteUInt128BigEndian(destination, this._value);

    /// <summary>Writes the value as 32 lower-case hex digits</summary>
    /// <param name="writer">The writer</param>
    internal void Write(Utf8JsonWriter writer) => HexId.Write(writer, this._value);

    #endregion

    #region Nested types

    /// <summary>
    /// The JSON converter of <see cref="SessionId"/>: it writes and reads exactly 32 lower-case hex digits
    /// </summary>
    public sealed class Converter : JsonConverter<SessionId>
    {
        /// <inheritdoc />
        public override SessionId Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
            new SessionId(HexId.Read(ref reader));

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, SessionId value, JsonSerializerOptions options) =>
            value.Write(writer);
    }

    #endregion
}
