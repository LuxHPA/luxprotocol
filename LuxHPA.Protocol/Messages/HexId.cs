// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// The JSON form of the 16-byte identifiers <see cref="SessionId"/> and <see cref="AudioToken"/>: exactly 32
/// lower-case hexadecimal digits
/// </summary>
internal static class HexId
{
    #region Public methods

    /// <summary>Reads 32 lower-case hex digits into a big-endian 128-bit value</summary>
    /// <param name="reader">A reader on a JSON string</param>
    /// <returns>The value of the digits</returns>
    /// <exception cref="JsonException">The token is not a string of exactly 32 lower-case hex digits</exception>
    public static UInt128 Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType != JsonTokenType.String)
            throw new JsonException("expected exactly 32 lowercase hexadecimal characters");

        // 32 digits take at most 192 bytes escaped
        long escapedLength = reader.HasValueSequence ? reader.ValueSequence.Length : reader.ValueSpan.Length;
        if (escapedLength > 192)
            throw new JsonException("expected exactly 32 lowercase hexadecimal characters");

        Span<byte> text = stackalloc byte[192];
        int length = reader.CopyString(text);
        if (length != 32)
            throw new JsonException("expected exactly 32 lowercase hexadecimal characters");

        UInt128 value = 0;
        foreach (byte digit in text.Slice(0, 32))
        {
            int nibble;
            if (digit >= (byte)'0' && digit <= (byte)'9')
            {
                nibble = digit - '0';
            }
            else if (digit >= (byte)'a' && digit <= (byte)'f')
            {
                nibble = digit - 'a' + 10;
            }
            else
            {
                throw new JsonException("non-canonical hex");
            }

            value = (value << 4) | (uint)nibble;
        }

        return value;
    }

    /// <summary>Writes a 128-bit value as 32 lower-case hex digits</summary>
    /// <param name="writer">The writer of the JSON string</param>
    /// <param name="value">The value</param>
    public static void Write(Utf8JsonWriter writer, UInt128 value)
    {
        Span<byte> text = stackalloc byte[32];
        value.TryFormat(text, out _, "x32", provider: null);
        writer.WriteStringValue(text);
    }

    #endregion
}
