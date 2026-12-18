// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// The output the player opened for an epoch, declared in <see cref="ControlMessage.Prepared"/>
/// </summary>
public sealed record OutputDevice : IJsonWritable
{
    /// <summary>The format opened on the device</summary>
    public required DeviceFormat Format { get; init; }

    /// <summary>Shared or exclusive access, on a backend that has both</summary>
    public DeviceAccess? Access { get; init; }

    /// <summary>Who applies the volume</summary>
    public required VolumeControl Volume { get; init; }

    /// <summary>Delay between writing a sample and its presentation at the DAC, when the backend declares it</summary>
    public uint? DelayUs { get; init; }

    /// <summary>Checks that the declared rates are nonzero</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidFormat"/></returns>
    internal TypeError? Validate() => this.Format.Validate();

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("format"u8, this.Format);
        writer.Field("access"u8, this.Access);
        writer.Field("volume"u8, this.Volume);
        writer.Field("delay_us"u8, this.DelayUs);
        writer.WriteEndObject();
    }
}

/// <summary>
/// The format the player actually opened on the device
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "format")]
[JsonDerivedType(typeof(Pcm), "pcm")]
[JsonDerivedType(typeof(Dsd), "dsd")]
public abstract record DeviceFormat : IJsonWritable
{
    /// <summary>
    /// Closes the hierarchy to the nested formats
    /// </summary>
    private DeviceFormat()
    {
    }

    /// <summary>Checks that the declared rates are nonzero</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidFormat"/></returns>
    internal abstract TypeError? Validate();

    /// <summary>PCM output</summary>
    public sealed record Pcm : DeviceFormat
    {
        /// <summary>Rate the player writes, in frames per second</summary>
        public required uint SampleRateHz { get; init; }

        /// <summary>Sample the player writes</summary>
        public required DeviceSample Sample { get; init; }

        /// <summary>
        /// Rate the hardware runs at, when the backend knows it: if it differs from <see cref="SampleRateHz"/> the
        /// operating system converts
        /// </summary>
        public uint? DeviceRateHz { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (this.SampleRateHz == 0 || this.DeviceRateHz == 0)
                return TypeError.InvalidFormat;

            return null;
        }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("format"u8, "pcm"u8);
            writer.Field("sample_rate_hz"u8, this.SampleRateHz);
            writer.Field("sample"u8, this.Sample);
            writer.Field("device_rate_hz"u8, this.DeviceRateHz);
            writer.WriteEndObject();
        }
    }

    /// <summary>DSD output</summary>
    public sealed record Dsd : DeviceFormat
    {
        /// <summary>How DSD reaches the DAC</summary>
        public required DsdTransport Transport { get; init; }

        /// <summary>DSD bits per second per channel</summary>
        public required uint BitRateHz { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (this.BitRateHz == 0)
                return TypeError.InvalidFormat;

            return null;
        }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("format"u8, "dsd"u8);
            writer.Field("transport"u8, this.Transport);
            writer.Field("bit_rate_hz"u8, this.BitRateHz);
            writer.WriteEndObject();
        }
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer) => this.WriteJson(writer);

    /// <summary>Writes the object with its tag first</summary>
    /// <param name="writer">The writer</param>
    private protected abstract void WriteJson(Utf8JsonWriter writer);
}

/// <summary>PCM sample on the output device: as the player writes it, or as the device takes it</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DeviceSample>))]
public enum DeviceSample
{
    /// <summary>16-bit integer, little-endian</summary>
    S16Le,

    /// <summary>16-bit integer, big-endian</summary>
    S16Be,

    /// <summary>24-bit integer in three bytes, little-endian</summary>
    S24PackedLe,

    /// <summary>24-bit integer in three bytes, big-endian</summary>
    S24PackedBe,

    /// <summary>24-bit integer in the low three bytes of four, little-endian</summary>
    S24In32Le,

    /// <summary>32-bit integer, little-endian</summary>
    S32Le,

    /// <summary>32-bit integer, big-endian</summary>
    S32Be,

    /// <summary>32-bit float, little-endian</summary>
    F32Le,
}

/// <summary>Word of native DSD on the device: 8, 16 or 32 DSD bits per channel and the byte order of the wider words</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DsdWord>))]
public enum DsdWord
{
    /// <summary>8 DSD bits per channel</summary>
    U8,

    /// <summary>16 DSD bits per channel, little-endian</summary>
    U16Le,

    /// <summary>16 DSD bits per channel, big-endian</summary>
    U16Be,

    /// <summary>32 DSD bits per channel, little-endian</summary>
    U32Le,

    /// <summary>32 DSD bits per channel, big-endian</summary>
    U32Be,
}

/// <summary>How the player carries DSD to the DAC: native with 8, 16 or 32-bit words, or DoP</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DsdTransport>))]
public enum DsdTransport
{
    /// <summary>Native DSD in 8-bit words</summary>
    Native8,

    /// <summary>Native DSD in 16-bit words</summary>
    Native16,

    /// <summary>Native DSD in 32-bit words</summary>
    Native32,

    /// <summary>DSD over PCM</summary>
    Dop,
}

/// <summary>Whether the player shares the output device or holds it exclusively</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DeviceAccess>))]
public enum DeviceAccess
{
    /// <summary>Through the mixer of the system, with other applications</summary>
    Shared,

    /// <summary>Held by the player alone</summary>
    Exclusive,
}

/// <summary>Who applies the volume: the player on the samples, the DAC, or nobody</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<VolumeControl>))]
public enum VolumeControl
{
    /// <summary>The player scales the samples</summary>
    Software,

    /// <summary>The player writes the volume control of the device</summary>
    Hardware,

    /// <summary>Nobody: the level stays at unity</summary>
    Fixed,
}

/// <summary>
/// The level a hardware volume control holds after a write, in the unit the control exposes, read back from the
/// device where the driver allows it
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "unit")]
[JsonDerivedType(typeof(Decibels), "decibels")]
[JsonDerivedType(typeof(Steps), "steps")]
public abstract record DeviceVolume : IJsonWritable
{
    /// <summary>
    /// Closes the hierarchy to the nested units
    /// </summary>
    private DeviceVolume()
    {
    }

    /// <summary>Checks that the steps lie within their range</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidVolume"/></returns>
    internal abstract TypeError? Validate();

    /// <summary>A control with a decibel scale, per channel in hundredths of a dB; null is a level of minus infinity</summary>
    public sealed record Decibels : DeviceVolume
    {
        /// <summary>Left channel, in hundredths of a dB</summary>
        public int? LeftCentiDb { get; init; }

        /// <summary>Right channel, in hundredths of a dB</summary>
        public int? RightCentiDb { get; init; }

        /// <summary>Whether the mute of the control is on</summary>
        public required bool Muted { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() => null;

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("unit"u8, "decibels"u8);
            writer.Field("left_centi_db"u8, this.LeftCentiDb);
            writer.Field("right_centi_db"u8, this.RightCentiDb);
            writer.Field("muted"u8, this.Muted);
            writer.WriteEndObject();
        }
    }

    /// <summary>A control without a decibel scale: its raw steps within its range</summary>
    public sealed record Steps : DeviceVolume
    {
        /// <summary>Left channel step</summary>
        public required int Left { get; init; }

        /// <summary>Right channel step</summary>
        public required int Right { get; init; }

        /// <summary>Lowest step of the control</summary>
        public required int Minimum { get; init; }

        /// <summary>Highest step of the control</summary>
        public required int Maximum { get; init; }

        /// <summary>Whether the mute of the control is on</summary>
        public required bool Muted { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            bool inRange = this.Minimum <= this.Maximum
                           && this.Left >= this.Minimum && this.Left <= this.Maximum
                           && this.Right >= this.Minimum && this.Right <= this.Maximum;
            return inRange ? null : TypeError.InvalidVolume;
        }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("unit"u8, "steps"u8);
            writer.Field("left"u8, this.Left);
            writer.Field("right"u8, this.Right);
            writer.Field("minimum"u8, this.Minimum);
            writer.Field("maximum"u8, this.Maximum);
            writer.Field("muted"u8, this.Muted);
            writer.WriteEndObject();
        }
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer) => this.WriteJson(writer);

    /// <summary>Writes the object with its tag first</summary>
    /// <param name="writer">The writer</param>
    private protected abstract void WriteJson(Utf8JsonWriter writer);
}
