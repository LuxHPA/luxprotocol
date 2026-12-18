// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// Output backend of the player. It travels in JSON as the name of the backend, such as <c>"alsa"</c>, and an
/// output of the application the player runs in as <c>{"external":{"provider":"…"}}</c>.
/// </summary>
[JsonConverter(typeof(Converter))]
public sealed record OutputBackend : IJsonWritable
{
    #region Static fields

    /// <summary>The JSON names of the backends, in the order of <see cref="OutputBackendKind"/></summary>
    private static readonly JsonEncodedText[] s_names =
    [
        JsonEncodedText.Encode("alsa"),
        JsonEncodedText.Encode("oss"),
        JsonEncodedText.Encode("coreaudio"),
        JsonEncodedText.Encode("wasapi"),
        JsonEncodedText.Encode("asio"),
        JsonEncodedText.Encode("stdout"),
        JsonEncodedText.Encode("external"),
    ];

    #endregion

    #region Constructor

    /// <summary>
    /// Creates a backend
    /// </summary>
    /// <param name="kind">The backend</param>
    /// <param name="provider">Name of the output, for <see cref="OutputBackendKind.External"/></param>
    private OutputBackend(OutputBackendKind kind, string? provider)
    {
        this.Kind = kind;
        this.Provider = provider;
    }

    #endregion

    #region Public methods

    /// <summary>An output supplied by the application the player runs in, under the name it gives</summary>
    /// <param name="provider">Name of the output, given by the application</param>
    /// <returns>The backend</returns>
    public static OutputBackend External(string provider) => new OutputBackend(OutputBackendKind.External, provider);

    #endregion

    #region Private methods

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        if (this.Kind != OutputBackendKind.External)
        {
            writer.WriteStringValue(s_names[(int)this.Kind]);
            return;
        }

        writer.WriteStartObject();
        writer.WritePropertyName(s_names[(int)OutputBackendKind.External]);
        writer.WriteStartObject();
        writer.Field("provider"u8, this.Provider);
        writer.WriteEndObject();
        writer.WriteEndObject();
    }

    #endregion

    #region Properties

    /// <summary>ALSA, on Linux</summary>
    public static OutputBackend Alsa { get; } = new OutputBackend(OutputBackendKind.Alsa, null);

    /// <summary>OSS, on FreeBSD</summary>
    public static OutputBackend Oss { get; } = new OutputBackend(OutputBackendKind.Oss, null);

    /// <summary>Core Audio, on macOS</summary>
    public static OutputBackend CoreAudio { get; } = new OutputBackend(OutputBackendKind.CoreAudio, null);

    /// <summary>WASAPI, on Windows</summary>
    public static OutputBackend Wasapi { get; } = new OutputBackend(OutputBackendKind.Wasapi, null);

    /// <summary>ASIO, on Windows</summary>
    public static OutputBackend Asio { get; } = new OutputBackend(OutputBackendKind.Asio, null);

    /// <summary>Raw samples on standard output</summary>
    public static OutputBackend Stdout { get; } = new OutputBackend(OutputBackendKind.Stdout, null);

    /// <summary>The backend</summary>
    public OutputBackendKind Kind { get; }

    /// <summary>Name of the output given by the application, for <see cref="OutputBackendKind.External"/></summary>
    public string? Provider { get; }

    #endregion

    #region Nested types

    /// <summary>
    /// The JSON converter of <see cref="OutputBackend"/>: a backend without fields travels as its name, the external
    /// output as a map from <c>external</c> to its fields
    /// </summary>
    public sealed class Converter : JsonConverter<OutputBackend>
    {
        /// <inheritdoc />
        public override OutputBackend Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            // A unit variant travels as its name, or as a map from its name to null; the external output as a map
            // from "external" to its fields
            bool isMap = reader.TokenType == JsonTokenType.StartObject;
            if (isMap && (!reader.Read() || reader.TokenType != JsonTokenType.PropertyName))
                throw new JsonException("expected an output backend");

            if (reader.TokenType != JsonTokenType.String && reader.TokenType != JsonTokenType.PropertyName)
                throw new JsonException("expected an output backend");

            int index = 0;
            while (index < s_names.Length && !reader.ValueTextEquals(s_names[index].EncodedUtf8Bytes))
                index++;

            if (index == s_names.Length)
                throw new JsonException("unknown output backend");

            OutputBackendKind kind = (OutputBackendKind)index;
            if (!isMap)
            {
                if (kind == OutputBackendKind.External)
                    throw new JsonException("the external output has fields");

                return new OutputBackend(kind, null);
            }

            OutputBackend backend;
            reader.Read();
            if (kind != OutputBackendKind.External)
            {
                if (reader.TokenType != JsonTokenType.Null)
                    throw new JsonException("a unit output backend maps to null");

                backend = new OutputBackend(kind, null);
            }
            else
            {
                backend = External(ReadProvider(ref reader));
            }

            if (!reader.Read() || reader.TokenType != JsonTokenType.EndObject)
                throw new JsonException("an output backend has exactly one key");

            return backend;
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, OutputBackend value, JsonSerializerOptions options) =>
            ((IJsonWritable)value).Write(writer);

        /// <summary>Reads the fields of the external output: exactly its provider</summary>
        /// <param name="reader">A reader on the start of the fields</param>
        /// <returns>The provider</returns>
        /// <exception cref="JsonException">The fields are not exactly one provider string</exception>
        private static string ReadProvider(ref Utf8JsonReader reader)
        {
            if (reader.TokenType != JsonTokenType.StartObject)
                throw new JsonException("expected the fields of an external output");

            string? provider = null;
            while (reader.Read() && reader.TokenType == JsonTokenType.PropertyName)
            {
                if (!reader.ValueTextEquals("provider"u8) || provider is not null)
                    throw new JsonException("unknown or duplicate field of an external output");

                reader.Read();
                if (reader.TokenType != JsonTokenType.String)
                    throw new JsonException("expected the provider name");

                provider = reader.GetString()!;
            }

            if (provider is null)
                throw new JsonException("missing field provider");

            return provider;
        }
    }

    #endregion
}

/// <summary>The output backends a player can run</summary>
public enum OutputBackendKind
{
    /// <summary>ALSA, on Linux</summary>
    Alsa,

    /// <summary>OSS, on FreeBSD</summary>
    Oss,

    /// <summary>Core Audio, on macOS</summary>
    CoreAudio,

    /// <summary>WASAPI, on Windows</summary>
    Wasapi,

    /// <summary>ASIO, on Windows</summary>
    Asio,

    /// <summary>Raw samples on standard output</summary>
    Stdout,

    /// <summary>An output supplied by the application the player runs in</summary>
    External,
}
