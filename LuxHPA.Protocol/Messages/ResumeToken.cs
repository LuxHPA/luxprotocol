// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// Secret that proves a reconnecting player owns the session it resumes. It travels in JSON as the 22 characters of
/// its 16 bytes in unpadded base64url.
/// </summary>
[JsonConverter(typeof(Converter))]
public readonly record struct ResumeToken
{
    #region Fields

    /// <summary>
    /// The 16 bytes, big-endian
    /// </summary>
    private readonly UInt128 _value;

    #endregion

    #region Constructor

    /// <summary>Wraps the raw bytes</summary>
    /// <param name="bytes">Exactly 16 bytes</param>
    /// <exception cref="ArgumentException"><paramref name="bytes"/> does not hold exactly 16 bytes</exception>
    public ResumeToken(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length != 16)
            throw new ArgumentException("a resume token has 16 bytes", nameof(bytes));

        this._value = BinaryPrimitives.ReadUInt128BigEndian(bytes);
    }

    #endregion

    #region Public methods

    /// <summary>The token as 22 base64url characters</summary>
    /// <returns>The characters</returns>
    public override string ToString()
    {
        Span<byte> bytes = stackalloc byte[16];
        BinaryPrimitives.WriteUInt128BigEndian(bytes, this._value);
        return Base64Url.EncodeToString(bytes);
    }

    #endregion

    #region Internal methods

    /// <summary>Writes the value as 22 base64url characters</summary>
    /// <param name="writer">The writer</param>
    internal void Write(Utf8JsonWriter writer)
    {
        Span<byte> bytes = stackalloc byte[16];
        Span<byte> text = stackalloc byte[22];
        BinaryPrimitives.WriteUInt128BigEndian(bytes, this._value);
        Base64Url.EncodeToUtf8(bytes, text);
        writer.WriteStringValue(text);
    }

    #endregion

    #region Nested types

    /// <summary>
    /// The JSON converter of <see cref="ResumeToken"/>: it writes and reads exactly 22 unpadded base64url characters
    /// </summary>
    public sealed class Converter : JsonConverter<ResumeToken>
    {
        /// <inheritdoc />
        public override ResumeToken Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String)
                throw new JsonException("expected 22 base64url characters");

            // 22 characters take at most 132 bytes escaped
            long escapedLength = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
            if (escapedLength > 132)
                throw new JsonException("expected 22 base64url characters");

            Span<byte> text = stackalloc byte[132];
            Span<byte> bytes = stackalloc byte[16];
            int length = reader.CopyString(text);
            if (length != 22
                || Base64Url.DecodeFromUtf8(text.Slice(0, 22), bytes, out _, out int written) != OperationStatus.Done
                || written != 16)
                throw new JsonException("expected 22 base64url characters");

            // Only the canonical spelling is read: the last character carries two unused bits that must be zero
            Span<byte> canonical = stackalloc byte[22];
            Base64Url.EncodeToUtf8(bytes, canonical);
            if (!canonical.SequenceEqual(text.Slice(0, 22)))
                throw new JsonException("non-canonical base64url");

            return new ResumeToken(bytes);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, ResumeToken value, JsonSerializerOptions options) =>
            value.Write(writer);
    }

    #endregion
}
