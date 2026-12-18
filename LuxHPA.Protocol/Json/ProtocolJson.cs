// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Messages;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace LuxHPA.Protocol.Json;

/// <summary>
/// The JSON of the protocol types for the serializer options and source-generated contexts of other assemblies
/// </summary>
public static class ProtocolJson
{
    #region Properties

    /// <summary>
    /// Resolves <see cref="ControlMessage"/>, its messages and the records and lists they hold to the JSON of the wire,
    /// byte for byte, whatever the naming, escaping and null handling of the options. Combine it ahead of the context of
    /// the consumer with <see cref="JsonTypeInfoResolver.Combine(IJsonTypeInfoResolver[])"/>: it serves the protocol
    /// records and lists, and the context serves the rest, including the protocol enums and value types, which carry
    /// their own converters.
    /// </summary>
    /// <remarks>
    /// Reading follows the contract of the decoder: unknown and duplicate fields are refused, absent or null optional
    /// fields read as null and required fields must be present and non-null.
    /// </remarks>
    public static IJsonTypeInfoResolver TypeInfoResolver { get; } = new WireResolver();

    #endregion

    #region Nested types

    /// <summary>
    /// Serves every type that writes itself with a <see cref="WireConverter{T}"/>
    /// </summary>
    private sealed class WireResolver : IJsonTypeInfoResolver
    {
        /// <inheritdoc />
        public JsonTypeInfo? GetTypeInfo(Type type, JsonSerializerOptions options)
        {
            if (!typeof(IJsonWritable).IsAssignableFrom(type))
                return null;

            object? converter = Activator.CreateInstance(typeof(WireConverter<>).MakeGenericType(type));
            JsonTypeInfo info = (JsonTypeInfo)typeof(JsonMetadataServices)
                .GetMethod(nameof(JsonMetadataServices.CreateValueInfo))!
                .MakeGenericMethod(type)
                .Invoke(null, new object?[] { options, converter })!;
            // The converter writes and reads the message tag itself
            info.PolymorphismOptions = null;
            return info;
        }
    }

    /// <summary>
    /// Writes a value with its own writer and reads it with the decoding contract of
    /// <see cref="ProtocolJsonContext"/>; a single message reads as a <see cref="ControlMessage"/> of its type
    /// </summary>
    /// <typeparam name="T">The protocol type</typeparam>
    private sealed class WireConverter<T> : JsonConverter<T>
    {
        /// <summary>
        /// The type information the value is decoded with: the message base for a single message
        /// </summary>
        private readonly JsonTypeInfo _decoding = ProtocolJsonContext.Default.GetTypeInfo(
            typeof(ControlMessage).IsAssignableFrom(typeof(T)) ? typeof(ControlMessage) : typeof(T))!;

        /// <inheritdoc />
        public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (JsonSerializer.Deserialize(ref reader, this._decoding) is T value)
                return value;

            throw new JsonException($"expected {typeof(T).Name}");
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options) =>
            ((IJsonWritable)value!).Write(writer);
    }

    #endregion
}
