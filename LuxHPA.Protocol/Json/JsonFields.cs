// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Framing;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace LuxHPA.Protocol.Json;

/// <summary>
/// Writes the fields of the control JSON. A null optional field is written as <c>null</c>.
/// </summary>
internal static class JsonFields
{
    #region Constants

    /// <summary>
    /// The lower-case hex digits of a <c>\u00xx</c> escape
    /// </summary>
    private const string HexDigits = "0123456789abcdef";

    #endregion

    #region Public methods

    /// <summary>Writes a number field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, uint value) =>
        writer.WriteNumber(name, value);

    /// <summary>Writes a number field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, ushort value) =>
        writer.WriteNumber(name, (uint)value);

    /// <summary>Writes a number field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, int value) =>
        writer.WriteNumber(name, value);

    /// <summary>Writes a boolean field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, bool value) =>
        writer.WriteBoolean(name, value);

    /// <summary>Writes an optional number field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, uint? value)
    {
        if (value.HasValue)
        {
            writer.WriteNumber(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    /// <summary>Writes an optional number field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, int? value)
    {
        if (value.HasValue)
        {
            writer.WriteNumber(name, value.Value);
        }
        else
        {
            writer.WriteNull(name);
        }
    }

    /// <summary>Writes a 64-bit field as a decimal string</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, WireU64 value)
    {
        writer.WritePropertyName(name);
        value.Write(writer);
    }

    /// <summary>Writes an optional 64-bit field as a decimal string</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, WireU64? value)
    {
        writer.WritePropertyName(name);
        if (value.HasValue)
        {
            value.Value.Write(writer);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    /// <summary>Writes a session field as 32 hex digits</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The session</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, SessionId value)
    {
        writer.WritePropertyName(name);
        value.Write(writer);
    }

    /// <summary>Writes an audio token field as 32 hex digits</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The token</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, AudioToken value)
    {
        writer.WritePropertyName(name);
        value.Write(writer);
    }

    /// <summary>Writes a resume token field as 22 base64url characters</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The token</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, ResumeToken value)
    {
        writer.WritePropertyName(name);
        value.Write(writer);
    }

    /// <summary>Writes an optional string field with the escaping of <see cref="WireString"/></summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The string, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, string? value)
    {
        writer.WritePropertyName(name);
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            writer.WireString(value);
        }
    }

    /// <summary>Writes an enum field as the snake_case of the member name</summary>
    /// <typeparam name="T">The enum type</typeparam>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The member</param>
    public static void Field<T>(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, T value) where T : struct, Enum
    {
        writer.WritePropertyName(name);
        SnakeCaseEnum<T>.Write(writer, value);
    }

    /// <summary>Writes an optional enum field as the snake_case of the member name</summary>
    /// <typeparam name="T">The enum type</typeparam>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The member, or null</param>
    public static void Field<T>(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, T? value) where T : struct, Enum
    {
        writer.WritePropertyName(name);
        if (value.HasValue)
        {
            SnakeCaseEnum<T>.Write(writer, value.Value);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    /// <summary>Writes an optional device buffer request field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The request, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, BufferRequest? value)
    {
        writer.WritePropertyName(name);
        if (value.HasValue)
        {
            value.Value.Write(writer);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    /// <summary>Writes an optional device period request field</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The request, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, PeriodRequest? value)
    {
        writer.WritePropertyName(name);
        if (value.HasValue)
        {
            value.Value.Write(writer);
        }
        else
        {
            writer.WriteNullValue();
        }
    }

    /// <summary>Writes an optional field of a value that writes itself</summary>
    /// <param name="writer">The writer</param>
    /// <param name="name">The field name</param>
    /// <param name="value">The value, or null</param>
    public static void Field(this Utf8JsonWriter writer, ReadOnlySpan<byte> name, IJsonWritable? value)
    {
        writer.WritePropertyName(name);
        if (value is null)
        {
            writer.WriteNullValue();
        }
        else
        {
            value.Write(writer);
        }
    }

    /// <summary>
    /// Writes a string value with the escaping of the wire: <c>"</c> and <c>\</c> escaped, control characters below
    /// U+0020 as <c>\b</c>, <c>\t</c>, <c>\n</c>, <c>\f</c>, <c>\r</c> or <c>\u00xx</c> in lower-case hex, every other
    /// character as raw UTF-8. The control JSON of both sides is then the same byte for byte.
    /// </summary>
    /// <param name="writer">The writer</param>
    /// <param name="value">The string</param>
    /// <exception cref="ProtocolException">
    /// <see cref="ProtocolError.FrameTooLarge"/> when the string alone exceeds
    /// <see cref="ProtocolLimits.MaxControlBody"/>
    /// </exception>
    public static void WireString(this Utf8JsonWriter writer, string value)
    {
        int utf8Length = Encoding.UTF8.GetByteCount(value);
        if (utf8Length > ProtocolLimits.MaxControlBody)
            throw new ProtocolException(ProtocolError.FrameTooLarge);

        // The UTF-8 bytes, then the quotes and at most six bytes for every input byte
        byte[] rented = ArrayPool<byte>.Shared.Rent(2 + utf8Length * 7);
        try
        {
            Span<byte> utf8 = rented.AsSpan(0, utf8Length);
            Encoding.UTF8.GetBytes(value, utf8);
            Span<byte> output = rented.AsSpan(utf8Length);
            int used = 0;
            output[used++] = (byte)'"';
            foreach (byte current in utf8)
            {
                byte escape;
                switch (current)
                {
                    case (byte)'"':
                        escape = (byte)'"';
                        break;
                    case (byte)'\\':
                        escape = (byte)'\\';
                        break;
                    case (byte)'\b':
                        escape = (byte)'b';
                        break;
                    case (byte)'\t':
                        escape = (byte)'t';
                        break;
                    case (byte)'\n':
                        escape = (byte)'n';
                        break;
                    case (byte)'\f':
                        escape = (byte)'f';
                        break;
                    case (byte)'\r':
                        escape = (byte)'r';
                        break;
                    default:
                        escape = current < 0x20 ? (byte)'u' : (byte)0;
                        break;
                }

                if (escape == 0)
                {
                    output[used++] = current;
                    continue;
                }

                output[used++] = (byte)'\\';
                output[used++] = escape;
                if (escape == (byte)'u')
                {
                    output[used++] = (byte)'0';
                    output[used++] = (byte)'0';
                    output[used++] = (byte)HexDigits[current >> 4];
                    output[used++] = (byte)HexDigits[current & 0x0f];
                }
            }

            output[used++] = (byte)'"';
            writer.WriteRawValue(output.Slice(0, used), skipInputValidation: true);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    #endregion
}
