// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Json;

/// <summary>
/// The JSON names of an enum: the snake_case of each member name
/// </summary>
/// <typeparam name="T">The enum type</typeparam>
internal static class SnakeCaseEnum<T> where T : struct, Enum
{
    #region Static fields

    /// <summary>
    /// The members, in declaration order
    /// </summary>
    private static readonly T[] s_values = Enum.GetValues<T>();

    /// <summary>
    /// The JSON names, in the order of <see cref="s_values"/>
    /// </summary>
    private static readonly JsonEncodedText[] s_names = Array.ConvertAll(s_values, Name);

    #endregion

    #region Public methods

    /// <summary>Reads exactly one of the names: other spellings and numbers fail</summary>
    /// <param name="reader">A reader on the value</param>
    /// <returns>The member</returns>
    /// <exception cref="JsonException">The value is not one of the names</exception>
    public static T Read(ref Utf8JsonReader reader)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            for (int index = 0; index < s_names.Length; index++)
            {
                if (reader.ValueTextEquals(s_names[index].EncodedUtf8Bytes))
                    return s_values[index];
            }
        }

        throw new JsonException("unknown " + typeof(T).Name);
    }

    /// <summary>Writes the name of a member as a string value</summary>
    /// <param name="writer">The writer</param>
    /// <param name="value">The member</param>
    public static void Write(Utf8JsonWriter writer, T value) =>
        writer.WriteStringValue(s_names[Array.IndexOf(s_values, value)]);

    #endregion

    #region Private methods

    /// <summary>
    /// The JSON name of a member: an underscore before every upper-case letter but the first, then all lower case
    /// </summary>
    /// <param name="value">The member</param>
    /// <returns>The encoded name</returns>
    private static JsonEncodedText Name(T value)
    {
        string member = value.ToString();
        StringBuilder name = new StringBuilder(member.Length + 4);
        for (int position = 0; position < member.Length; position++)
        {
            if (position > 0 && char.IsAsciiLetterUpper(member[position]))
                name.Append('_');

            name.Append(char.ToLowerInvariant(member[position]));
        }

        return JsonEncodedText.Encode(name.ToString());
    }

    #endregion
}

/// <summary>
/// Reads and writes an enum as the snake_case of its member names
/// </summary>
/// <typeparam name="T">The enum type</typeparam>
public sealed class SnakeCaseEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    /// <inheritdoc />
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) =>
        SnakeCaseEnum<T>.Read(ref reader);

    /// <inheritdoc />
    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
        SnakeCaseEnum<T>.Write(writer, value);
}
