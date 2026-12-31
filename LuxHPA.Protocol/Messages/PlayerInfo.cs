// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// What a player is, where it runs and how its output is set up, declared in <see cref="ControlMessage.Hello"/> and
/// replaced by <see cref="ControlMessage.PlayerInfoChanged"/>
/// </summary>
public sealed record PlayerInfo : IJsonWritable
{
    /// <summary>The player program</summary>
    public required PlayerVersion Version { get; init; }

    /// <summary>The system the player runs on</summary>
    public required PlayerPlatform Platform { get; init; }

    /// <summary>
    /// The options the output runs with; null for a player the server configures until a configuration applies
    /// </summary>
    public StartOptions? Options { get; init; }

    /// <summary>The output device; null for a player the server configures until a configuration applies</summary>
    public DeviceInfo? Device { get; init; }

    /// <summary>Checks the bounds of every string and list</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidPlayerInfo"/> for any failure</returns>
    internal TypeError? Validate()
    {
        bool textsValid = IsInfoText(this.Version.Version)
                          && IsInfoText(this.Platform.Os)
                          && IsInfoText(this.Platform.Arch)
                          && IsOptionalInfoText(this.Platform.OsVersion)
                          && IsOptionalInfoText(this.Platform.HostName)
                          && IsOptionalInfoText(this.Options?.Mixer);
        if (!textsValid)
            return TypeError.InvalidPlayerInfo;

        ValueList<uint>? rates = this.Options?.RatesHz;
        if (rates is not null && (rates.Count == 0 || !AreInfoRates(rates)))
            return TypeError.InvalidPlayerInfo;

        if (this.Device is not { } device)
            return null;

        if (!IsInfoText(device.Id) || !IsOptionalInfoText(device.Backend.Provider) || !IsOptionalInfoText(device.Name)
            || !IsOptionalInfoText(device.QueryError))
            return TypeError.InvalidPlayerInfo;

        if (device.Applied is { SampleRateHz: 0 })
            return TypeError.InvalidPlayerInfo;

        return device.Capabilities is null || device.Capabilities.IsWithinBounds() ? null : TypeError.InvalidPlayerInfo;
    }

    /// <summary>
    /// Whether <paramref name="text"/> is a non-empty string of at most <see cref="ProtocolLimits.MaxInfoText"/>
    /// UTF-8 bytes without control characters
    /// </summary>
    /// <param name="text">The text to check</param>
    /// <returns>Whether the text is within the bounds</returns>
    internal static bool IsInfoText(string text) =>
        !string.IsNullOrEmpty(text)
        && Encoding.UTF8.GetByteCount(text) <= ProtocolLimits.MaxInfoText
        && !HasControl(text);

    /// <summary>
    /// Whether <paramref name="text"/> holds a control character, U+0000 to U+001F or U+007F to U+009F
    /// </summary>
    /// <param name="text">The text to check</param>
    /// <returns>Whether the text holds a control character</returns>
    internal static bool HasControl(ReadOnlySpan<char> text) =>
        text.ContainsAnyInRange('\u0000', '\u001f') || text.ContainsAnyInRange('\u007f', '\u009f');

    /// <summary>Whether <paramref name="text"/> is absent or within the bounds of <see cref="IsInfoText"/></summary>
    /// <param name="text">The text to check</param>
    /// <returns>Whether the text is absent or within the bounds</returns>
    private static bool IsOptionalInfoText(string? text) => text is null || IsInfoText(text);

    /// <summary>Whether a list holds at most <see cref="ProtocolLimits.MaxInfoRates"/> nonzero rates</summary>
    /// <param name="rates">The rates</param>
    /// <returns>Whether the list is within the bounds</returns>
    internal static bool AreInfoRates(ValueList<uint> rates) =>
        rates.Count <= ProtocolLimits.MaxInfoRates && !rates.AsSpan().Contains(0u);

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("version"u8, this.Version);
        writer.Field("platform"u8, this.Platform);
        writer.Field("options"u8, this.Options);
        writer.Field("device"u8, this.Device);
        writer.WriteEndObject();
    }
}

/// <summary>Version of the player program</summary>
public sealed record PlayerVersion : IJsonWritable
{
    /// <summary>Release version</summary>
    public required string Version { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("version"u8, this.Version);
        writer.WriteEndObject();
    }
}

/// <summary>Operating system and machine the player runs on</summary>
public sealed record PlayerPlatform : IJsonWritable
{
    /// <summary>Operating system family, such as <c>linux</c>, <c>macos</c> or <c>windows</c></summary>
    public required string Os { get; init; }

    /// <summary>Release of the operating system, when known</summary>
    public string? OsVersion { get; init; }

    /// <summary>Processor architecture, such as <c>x86_64</c> or <c>aarch64</c></summary>
    public required string Arch { get; init; }

    /// <summary>Name of the host, when known</summary>
    public string? HostName { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("os"u8, this.Os);
        writer.Field("os_version"u8, this.OsVersion);
        writer.Field("arch"u8, this.Arch);
        writer.Field("host_name"u8, this.HostName);
        writer.WriteEndObject();
    }
}

/// <summary>
/// The options that shape the output of the player, as it runs with them now:
/// <see cref="ControlMessage.PlayerInfoChanged"/> declares any that change
/// </summary>
public sealed record StartOptions : IJsonWritable
{
    /// <summary>DSD output and its representation; null when DSD output is off</summary>
    public DsdOutput? Dsd { get; init; }

    /// <summary>Rates the player is limited to; null takes every rate the device opens</summary>
    public ValueList<uint>? RatesHz { get; init; }

    /// <summary>PCM sample the player is limited to; null takes the first the device opens</summary>
    public DeviceSample? PcmSample { get; init; }

    /// <summary>Shared or exclusive access requested</summary>
    public required DeviceAccess Access { get; init; }

    /// <summary>Who applies the volume</summary>
    public required VolumeControl Volume { get; init; }

    /// <summary>
    /// The player follows the volume of the music server: it applies the level of the neutral volume on its device
    /// scale and mutes on gain 0, and a music server that holds the output level fixed holds the player at unity
    /// </summary>
    [JsonPropertyName("follows_server")]
    public required bool FollowsMusicServer { get; init; }

    /// <summary>Control that applies the hardware volume, when one is named</summary>
    public string? Mixer { get; init; }

    /// <summary>Output buffer of the player, in bytes</summary>
    public required uint OutputBufferBytes { get; init; }

    /// <summary>Device buffer requested; null leaves it to the device</summary>
    public BufferRequest? DeviceBuffer { get; init; }

    /// <summary>Device period requested; null leaves it to the device</summary>
    public PeriodRequest? DevicePeriod { get; init; }

    /// <summary>Transfer to the device; null when the backend has one way only</summary>
    public OutputIo? Io { get; init; }

    /// <summary>Real-time priority of the output thread, when the player sets one</summary>
    public uint? RealtimePriority { get; init; }

    /// <summary>Pause around a rate change, half before the output opens again and half after</summary>
    public required uint RateChangeDelayMs { get; init; }

    /// <summary>Pause around a switch between PCM and DSD, split as <see cref="RateChangeDelayMs"/></summary>
    public required uint DsdSwitchDelayMs { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("dsd"u8, this.Dsd);
        writer.Field("rates_hz"u8, this.RatesHz);
        writer.Field("pcm_sample"u8, this.PcmSample);
        writer.Field("access"u8, this.Access);
        writer.Field("volume"u8, this.Volume);
        writer.Field("follows_server"u8, this.FollowsMusicServer);
        writer.Field("mixer"u8, this.Mixer);
        writer.Field("output_buffer_bytes"u8, this.OutputBufferBytes);
        writer.Field("device_buffer"u8, this.DeviceBuffer);
        writer.Field("device_period"u8, this.DevicePeriod);
        writer.Field("io"u8, this.Io);
        writer.Field("realtime_priority"u8, this.RealtimePriority);
        writer.Field("rate_change_delay_ms"u8, this.RateChangeDelayMs);
        writer.Field("dsd_switch_delay_ms"u8, this.DsdSwitchDelayMs);
        writer.WriteEndObject();
    }
}

/// <summary>How the player carries DSD to the device when started with DSD output</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "transport")]
[JsonDerivedType(typeof(Native), "native")]
[JsonDerivedType(typeof(Dop), "dop")]
public abstract record DsdOutput : IJsonWritable
{
    /// <summary>
    /// Closes the hierarchy to the nested transports
    /// </summary>
    private DsdOutput()
    {
    }

    /// <summary>Native DSD in <see cref="Word"/></summary>
    public sealed record Native : DsdOutput
    {
        /// <summary>The word the device takes</summary>
        public required DsdWord Word { get; init; }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("transport"u8, "native"u8);
            writer.Field("word"u8, this.Word);
            writer.WriteEndObject();
        }
    }

    /// <summary>DSD over PCM in <see cref="Carrier"/></summary>
    public sealed record Dop : DsdOutput
    {
        /// <summary>The PCM sample that carries DoP; null when the device chooses the PCM sample at open</summary>
        public DeviceSample? Carrier { get; init; }

        /// <inheritdoc />
        private protected override void WriteJson(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("transport"u8, "dop"u8);
            writer.Field("carrier"u8, this.Carrier);
            writer.WriteEndObject();
        }
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer) => this.WriteJson(writer);

    /// <summary>Writes the object with its tag first</summary>
    /// <param name="writer">The writer</param>
    private protected abstract void WriteJson(Utf8JsonWriter writer);
}

/// <summary>How the player transfers samples to the device</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<OutputIo>))]
public enum OutputIo
{
    /// <summary>Memory-mapped when the device allows it, otherwise read/write</summary>
    Auto,

    /// <summary>Read/write transfers</summary>
    ReadWrite,

    /// <summary>Memory-mapped transfers</summary>
    MemoryMapped,
}

/// <summary>The output device of the player</summary>
public sealed record DeviceInfo : IJsonWritable
{
    /// <summary>The output backend</summary>
    public required OutputBackend Backend { get; init; }

    /// <summary>
    /// The device as the backend addresses it: PCM name, device UID, endpoint ID, driver CLSID or device node
    /// </summary>
    public required string Id { get; init; }

    /// <summary>The name the system shows for the device, when it has one</summary>
    public string? Name { get; init; }

    /// <summary>What the device takes, read without keeping it open; null when it cannot be read</summary>
    public DeviceCapabilities? Capabilities { get; init; }

    /// <summary>Why the capabilities could not be read</summary>
    public string? QueryError { get; init; }

    /// <summary>Buffer of the last open, once the output has opened</summary>
    public AppliedBuffer? Applied { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("backend"u8, this.Backend);
        writer.Field("id"u8, this.Id);
        writer.Field("name"u8, this.Name);
        writer.Field("capabilities"u8, this.Capabilities);
        writer.Field("query_error"u8, this.QueryError);
        writer.Field("applied"u8, this.Applied);
        writer.WriteEndObject();
    }
}

/// <summary>What the device itself takes, whatever the player options</summary>
public sealed record DeviceCapabilities : IJsonWritable
{
    /// <summary>The PCM samples the device takes</summary>
    public required ValueList<PcmSupport> Pcm { get; init; }

    /// <summary>The native DSD words the device takes</summary>
    public required ValueList<NativeDsdSupport> NativeDsd { get; init; }

    /// <summary>The PCM carriers of DoP</summary>
    public required ValueList<DopSupport> Dop { get; init; }

    /// <summary>Whether the device carries DSD natively or over PCM</summary>
    /// <returns>Whether any native DSD word or DoP carrier is declared</returns>
    public bool HasDsd() => this.NativeDsd.Count > 0 || this.Dop.Count > 0;

    /// <summary>
    /// Whether the entries are at most <see cref="ProtocolLimits.MaxInfoEntries"/> together, each with rates within
    /// the bounds and each range nonzero and ordered
    /// </summary>
    /// <returns>Whether the capabilities are within the bounds</returns>
    internal bool IsWithinBounds()
    {
        if (this.Pcm.Count + this.NativeDsd.Count + this.Dop.Count > ProtocolLimits.MaxInfoEntries)
            return false;

        foreach (PcmSupport pcm in this.Pcm)
        {
            if (!PlayerInfo.AreInfoRates(pcm.RatesHz))
                return false;

            RateRange? range = pcm.Range;
            if (range is not null && (range.MinHz == 0 || range.MinHz > range.MaxHz))
                return false;
        }

        foreach (NativeDsdSupport dsd in this.NativeDsd)
        {
            if (!PlayerInfo.AreInfoRates(dsd.BitRatesHz))
                return false;
        }

        foreach (DopSupport dop in this.Dop)
        {
            if (!PlayerInfo.AreInfoRates(dop.BitRatesHz))
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("pcm"u8, this.Pcm);
        writer.Field("native_dsd"u8, this.NativeDsd);
        writer.Field("dop"u8, this.Dop);
        writer.WriteEndObject();
    }
}

/// <summary>Rates a device takes as a continuous range</summary>
public sealed record RateRange : IJsonWritable
{
    /// <summary>Lowest rate, nonzero</summary>
    public required uint MinHz { get; init; }

    /// <summary>Highest rate, at least <see cref="MinHz"/></summary>
    public required uint MaxHz { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("min_hz"u8, this.MinHz);
        writer.Field("max_hz"u8, this.MaxHz);
        writer.WriteEndObject();
    }
}

/// <summary>A stereo PCM sample the device takes, and at which rates</summary>
public sealed record PcmSupport : IJsonWritable
{
    /// <summary>The stereo PCM sample</summary>
    public required DeviceSample Sample { get; init; }

    /// <summary>The access the support holds for, on a backend that has both</summary>
    public DeviceAccess? Access { get; init; }

    /// <summary>The standard rates the device takes, in ascending order</summary>
    public required ValueList<uint> RatesHz { get; init; }

    /// <summary>The range the device declares, when it declares one</summary>
    public RateRange? Range { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("sample"u8, this.Sample);
        writer.Field("access"u8, this.Access);
        writer.Field("rates_hz"u8, this.RatesHz);
        writer.Field("range"u8, this.Range);
        writer.WriteEndObject();
    }
}

/// <summary>A stereo native DSD word the device takes, and at which bit rates</summary>
public sealed record NativeDsdSupport : IJsonWritable
{
    /// <summary>The stereo native DSD word</summary>
    public required DsdWord Word { get; init; }

    /// <summary>The access the support holds for, on a backend that has both</summary>
    public DeviceAccess? Access { get; init; }

    /// <summary>DSD bit rates per channel, in ascending order</summary>
    public required ValueList<uint> BitRatesHz { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("word"u8, this.Word);
        writer.Field("access"u8, this.Access);
        writer.Field("bit_rates_hz"u8, this.BitRatesHz);
        writer.WriteEndObject();
    }
}

/// <summary>
/// DSD over PCM the device can carry: it takes <see cref="Carrier"/> at a sixteenth of each bit rate. The PCM carrier
/// is what is verified; the decoding of DoP is up to the DAC.
/// </summary>
public sealed record DopSupport : IJsonWritable
{
    /// <summary>The PCM sample that carries DoP</summary>
    public required DeviceSample Carrier { get; init; }

    /// <summary>The access the support holds for, on a backend that has both</summary>
    public DeviceAccess? Access { get; init; }

    /// <summary>DSD bit rates per channel, in ascending order</summary>
    public required ValueList<uint> BitRatesHz { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("carrier"u8, this.Carrier);
        writer.Field("access"u8, this.Access);
        writer.Field("bit_rates_hz"u8, this.BitRatesHz);
        writer.WriteEndObject();
    }
}

/// <summary>Device buffer the last open of the output applied</summary>
public sealed record AppliedBuffer : IJsonWritable
{
    /// <summary>Rate of the open, in frames per second</summary>
    public required uint SampleRateHz { get; init; }

    /// <summary>Device buffer, in frames, when the backend declares it</summary>
    public uint? BufferFrames { get; init; }

    /// <summary>Device period, in frames, when the backend declares it</summary>
    public uint? PeriodFrames { get; init; }

    /// <summary>Delay between writing a sample and its presentation at the DAC, when the backend declares it</summary>
    public uint? DelayUs { get; init; }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("sample_rate_hz"u8, this.SampleRateHz);
        writer.Field("buffer_frames"u8, this.BufferFrames);
        writer.Field("period_frames"u8, this.PeriodFrames);
        writer.Field("delay_us"u8, this.DelayUs);
        writer.WriteEndObject();
    }
}
