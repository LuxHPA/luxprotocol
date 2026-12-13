using LuxHPA.Protocol.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// Format of the audio stream on the wire, fixed for a whole epoch
/// </summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "format")]
[JsonDerivedType(typeof(Pcm), "pcm")]
[JsonDerivedType(typeof(Dsd), "dsd")]
public abstract record AudioFormat : IJsonWritable
{
    /// <summary>
    /// Closes the hierarchy to the nested formats
    /// </summary>
    private AudioFormat()
    {
    }

    /// <summary>Checks rate, channel count and the sample type and bit combination</summary>
    /// <returns><see langword="null"/> when the format is valid, otherwise <see cref="TypeError.InvalidFormat"/></returns>
    public abstract TypeError? Validate();

    /// <summary>
    /// Bytes of audio data that <paramref name="units"/> occupy in this format; DSD units must be a multiple of 8
    /// </summary>
    /// <param name="units">Units of the format</param>
    /// <param name="length">The bytes, when the result is <see langword="null"/></param>
    /// <returns>
    /// <see langword="null"/>, or <see cref="TypeError.InvalidFormat"/> for an invalid format and
    /// <see cref="TypeError.InvalidAlignment"/> for DSD units that are not a multiple of 8
    /// </returns>
    public abstract TypeError? DataLengthForUnits(uint units, out long length);

    /// <summary>
    /// PCM; a unit is one frame. Each sample travels in the whole bytes that hold <see cref="ValidBits"/>; the player
    /// widens integer samples into its <see cref="SlotBits"/> itself.
    /// </summary>
    public sealed record Pcm : AudioFormat
    {
        /// <summary>Integer or float samples</summary>
        public required PcmSampleType SampleType { get; init; }

        /// <summary>
        /// Significant bits. On the wire an integer sample takes the next multiple of 8, with the significant bits at
        /// the top.
        /// </summary>
        public required ushort ValidBits { get; init; }

        /// <summary>Bits each sample occupies on the device</summary>
        public required ushort SlotBits { get; init; }

        /// <summary>Byte order of the samples on the wire</summary>
        public required Endianness Endianness { get; init; }

        /// <summary>Frames per second, nonzero</summary>
        public required uint SampleRateHz { get; init; }

        /// <summary>Channels per frame, at least 1</summary>
        public required ushort Channels { get; init; }

        /// <summary>Bits of a sample on the wire: <see cref="ValidBits"/> rounded up to whole bytes</summary>
        /// <returns>The bits</returns>
        public ushort WireBits() => (ushort)((this.ValidBits + 7) / 8 * 8);

        /// <inheritdoc />
        public override TypeError? Validate()
        {
            if (this.SampleRateHz == 0 || this.Channels == 0)
                return TypeError.InvalidFormat;

            bool valid;
            switch (this.SampleType)
            {
                case PcmSampleType.SignedInteger:
                    bool integerSlot = this.SlotBits == 16 || this.SlotBits == 24 || this.SlotBits == 32;
                    valid = integerSlot && this.ValidBits >= 16 && this.ValidBits <= this.SlotBits;
                    break;
                case PcmSampleType.Float:
                    bool floatSlot = this.SlotBits == 32 || this.SlotBits == 64;
                    valid = floatSlot && this.ValidBits == this.SlotBits;
                    break;
                default:
                    valid = false;
                    break;
            }

            return valid ? null : TypeError.InvalidFormat;
        }

        /// <inheritdoc />
        public override TypeError? DataLengthForUnits(uint units, out long length)
        {
            length = 0;
            TypeError? error = this.Validate();
            if (error.HasValue)
                return error;

            length = (long)units * this.Channels * (this.WireBits() / 8);
            return null;
        }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("format"u8, "pcm"u8);
            writer.Field("sample_type"u8, this.SampleType);
            writer.Field("valid_bits"u8, this.ValidBits);
            writer.Field("slot_bits"u8, this.SlotBits);
            writer.Field("endianness"u8, this.Endianness);
            writer.Field("sample_rate_hz"u8, this.SampleRateHz);
            writer.Field("channels"u8, this.Channels);
            writer.WriteEndObject();
        }
    }

    /// <summary>DSD; a unit is one bit per channel</summary>
    public sealed record Dsd : AudioFormat
    {
        /// <summary>How the bits are packed</summary>
        public required DsdPacking Packing { get; init; }

        /// <summary>How the channels are laid out</summary>
        public required DsdLayout Layout { get; init; }

        /// <summary>DSD bits per second per channel, nonzero: 2822400 for DSD64</summary>
        public required uint BitRateHz { get; init; }

        /// <summary>Channels, at least 1</summary>
        public required ushort Channels { get; init; }

        /// <summary>Order of the bits in each byte</summary>
        public required DsdBitOrder BitOrder { get; init; }

        /// <inheritdoc />
        public override TypeError? Validate()
        {
            if (this.BitRateHz == 0 || this.Channels == 0)
                return TypeError.InvalidFormat;

            return null;
        }

        /// <inheritdoc />
        public override TypeError? DataLengthForUnits(uint units, out long length)
        {
            length = 0;
            TypeError? error = this.Validate();
            if (error.HasValue)
                return error;

            if (units % 8 != 0)
                return TypeError.InvalidAlignment;

            length = (long)(units / 8) * this.Channels;
            return null;
        }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("format"u8, "dsd"u8);
            writer.Field("packing"u8, this.Packing);
            writer.Field("layout"u8, this.Layout);
            writer.Field("bit_rate_hz"u8, this.BitRateHz);
            writer.Field("channels"u8, this.Channels);
            writer.Field("bit_order"u8, this.BitOrder);
            writer.WriteEndObject();
        }
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer) => this.WriteJson(writer);

    /// <summary>Writes the object with its tag first</summary>
    /// <param name="writer">The writer</param>
    private protected abstract void WriteJson(Utf8JsonWriter writer);
}

/// <summary>PCM sample encoding: two's complement integer or IEEE float</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<PcmSampleType>))]
public enum PcmSampleType
{
    /// <summary>Two's complement integer</summary>
    SignedInteger,

    /// <summary>IEEE 754 float</summary>
    Float,
}

/// <summary>Byte order of PCM samples</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<Endianness>))]
public enum Endianness
{
    /// <summary>Least significant byte first</summary>
    Little,

    /// <summary>Most significant byte first</summary>
    Big,
}

/// <summary>How DSD bits are packed on the wire; this version knows only raw bytes</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DsdPacking>))]
public enum DsdPacking
{
    /// <summary>Eight DSD bits per byte, with no framing</summary>
    Raw,
}

/// <summary>Channel layout of DSD data: bytes interleaved per channel</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DsdLayout>))]
public enum DsdLayout
{
    /// <summary>One byte of each channel in turn</summary>
    Interleaved,
}

/// <summary>Order of the DSD bits inside each byte</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DsdBitOrder>))]
public enum DsdBitOrder
{
    /// <summary>The earliest bit in the most significant bit</summary>
    MsbFirst,

    /// <summary>The earliest bit in the least significant bit</summary>
    LsbFirst,
}
