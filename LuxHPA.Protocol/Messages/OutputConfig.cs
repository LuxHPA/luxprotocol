// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// The output configuration the server gives a player configured by the server, in
/// <see cref="ControlMessage.SetOutputConfig"/>
/// </summary>
public sealed record OutputConfig : IJsonWritable
{
    /// <summary>The device the player plays on</summary>
    public required DeviceRef Device { get; init; }

    /// <summary>Who applies the volume</summary>
    public required VolumeControl Volume { get; init; }

    /// <summary>The control that applies the hardware volume: an ALSA control, or the WASAPI endpoint of an ASIO DAC</summary>
    public MixerChoice? Mixer { get; init; }

    /// <summary>The DSD output and its representation; null plays no DSD</summary>
    public DsdChoice? Dsd { get; init; }

    /// <summary>Shared or exclusive access</summary>
    public required DeviceAccess Access { get; init; }

    /// <summary>The highest rate the player declares, nonzero; it takes the standard rates up to it</summary>
    public uint? MaxRateHz { get; init; }

    /// <summary>The rates the player declares, 1 to 20 nonzero rates</summary>
    public ValueList<uint>? RatesHz { get; init; }

    /// <summary>The output buffer of the player, in KiB; null takes the default of the player</summary>
    public uint? OutputBufferKib { get; init; }

    /// <summary>The device buffer requested; null leaves it to the player</summary>
    public BufferRequest? DeviceBuffer { get; init; }

    /// <summary>The device period requested; null leaves it to the player</summary>
    public PeriodRequest? DevicePeriod { get; init; }

    /// <summary>The PCM sample the player is limited to; null takes the deepest the device opens</summary>
    public DeviceSample? PcmSample { get; init; }

    /// <summary>The transfer to the device; null lets the device choose</summary>
    public OutputIo? Io { get; init; }

    /// <summary>ALSA opens the device twice, for the drivers that need it</summary>
    public required bool AlsaDoubleOpen { get; init; }

    /// <summary>ALSA opens PCM at 44.1 kHz between PCM and native DSD at the same rate, for the drivers that need it</summary>
    public required bool AlsaPcmBridge { get; init; }

    /// <summary>The real-time priority of the output thread; null keeps the default of the player</summary>
    public uint? RealtimePriority { get; init; }

    /// <summary>Pause around a rate change, half before the output opens again and half after</summary>
    public required uint RateChangeDelayMs { get; init; }

    /// <summary>Pause around a switch between PCM and DSD, split as <see cref="RateChangeDelayMs"/></summary>
    public required uint DsdSwitchDelayMs { get; init; }

    /// <summary>Idle time after which the output closes, in seconds; null keeps it open</summary>
    public uint? IdleCloseSeconds { get; init; }

    /// <summary>
    /// Checks the bounds of the wire: the device and the control within their bounds, a nonzero maximum rate and a
    /// list of 1 to <see cref="ProtocolLimits.MaxConfigRates"/> nonzero rates. Whether the fields fit together is
    /// the player's to check
    /// </summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidOutputConfig"/></returns>
    internal TypeError? Validate()
    {
        if (this.Device.Validate(true) is not null || this.Mixer?.Validate() is not null || this.MaxRateHz == 0)
            return TypeError.InvalidOutputConfig;

        if (this.RatesHz is { } rates
            && (rates.Count == 0 || rates.Count > ProtocolLimits.MaxConfigRates || rates.AsSpan().Contains(0u)))
            return TypeError.InvalidOutputConfig;

        return null;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("device"u8, this.Device);
        writer.Field("volume"u8, this.Volume);
        writer.Field("mixer"u8, this.Mixer);
        writer.Field("dsd"u8, this.Dsd);
        writer.Field("access"u8, this.Access);
        writer.Field("max_rate_hz"u8, this.MaxRateHz);
        writer.Field("rates_hz"u8, this.RatesHz);
        writer.Field("output_buffer_kib"u8, this.OutputBufferKib);
        writer.Field("device_buffer"u8, this.DeviceBuffer);
        writer.Field("device_period"u8, this.DevicePeriod);
        writer.Field("pcm_sample"u8, this.PcmSample);
        writer.Field("io"u8, this.Io);
        writer.Field("alsa_double_open"u8, this.AlsaDoubleOpen);
        writer.Field("alsa_pcm_bridge"u8, this.AlsaPcmBridge);
        writer.Field("realtime_priority"u8, this.RealtimePriority);
        writer.Field("rate_change_delay_ms"u8, this.RateChangeDelayMs);
        writer.Field("dsd_switch_delay_ms"u8, this.DsdSwitchDelayMs);
        writer.Field("idle_close_seconds"u8, this.IdleCloseSeconds);
        writer.WriteEndObject();
    }
}

/// <summary>
/// A device as the player addresses it: its backend and its stable id
/// </summary>
public sealed record DeviceRef : IJsonWritable
{
    /// <summary>The backend: a native one, or <c>stdout</c> in an output configuration</summary>
    public required OutputBackend Backend { get; init; }

    /// <summary>The stable id the device list gives; null is the default device of the system for the backend</summary>
    public string? Id { get; init; }

    /// <summary>
    /// Checks the backend and the id: a native backend, or <c>stdout</c> without an id when
    /// <paramref name="allowsStdout"/>, and an id within the bounds of the player information
    /// </summary>
    /// <param name="allowsStdout">Whether the reference may name the standard output</param>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidDevice"/></returns>
    internal TypeError? Validate(bool allowsStdout)
    {
        bool stdout = this.Backend.Kind == OutputBackendKind.Stdout;
        if (this.Backend.Kind == OutputBackendKind.External || (stdout && (!allowsStdout || this.Id is not null)))
            return TypeError.InvalidDevice;

        return this.Id is null || PlayerInfo.IsInfoText(this.Id) ? null : TypeError.InvalidDevice;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("backend"u8, this.Backend);
        writer.Field("id"u8, this.Id);
        writer.WriteEndObject();
    }
}

/// <summary>
/// A hardware volume control: an ALSA control of the card, with its index, or the WASAPI endpoint of the DAC an ASIO
/// driver plays on, with its id
/// </summary>
public sealed record MixerChoice : IJsonWritable
{
    /// <summary>The name of the control or of the endpoint</summary>
    public required string Name { get; init; }

    /// <summary>The index of the ALSA control</summary>
    public uint? Index { get; init; }

    /// <summary>The id of the WASAPI endpoint</summary>
    public string? Id { get; init; }

    /// <summary>
    /// What the control counts in <see cref="ProtocolLimits.MaxDeviceList"/>: the UTF-8 bytes of its texts and
    /// <see cref="ProtocolLimits.MixerOverhead"/>
    /// </summary>
    public int ListBytes => Encoding.UTF8.GetByteCount(this.Name) + (this.Id is null ? 0 : Encoding.UTF8.GetByteCount(this.Id))
                            + ProtocolLimits.MixerOverhead;

    /// <summary>Checks that the texts are within the bounds of the player information</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidDevice"/></returns>
    internal TypeError? Validate() =>
        PlayerInfo.IsInfoText(this.Name) && (this.Id is null || PlayerInfo.IsInfoText(this.Id)) ? null : TypeError.InvalidDevice;

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("name"u8, this.Name);
        writer.Field("index"u8, this.Index);
        writer.Field("id"u8, this.Id);
        writer.WriteEndObject();
    }
}

/// <summary>
/// A device of the player's list, with the hardware volume controls it offers
/// </summary>
public sealed record ListedDevice : IJsonWritable
{
    /// <summary>The native backend of the device</summary>
    public required OutputBackend Backend { get; init; }

    /// <summary>The stable id of the device</summary>
    public required string Id { get; init; }

    /// <summary>The name the system shows</summary>
    public required string Name { get; init; }

    /// <summary>The description of the backend: for ALSA the readable name of the device</summary>
    public string? Description { get; init; }

    /// <summary>
    /// The hardware volume controls: the ALSA controls of the card, or the WASAPI endpoints of an ASIO driver; empty for
    /// the other backends
    /// </summary>
    public required ValueList<MixerChoice> Mixers { get; init; }

    /// <summary>
    /// What the device counts in <see cref="ProtocolLimits.MaxDeviceList"/>: the UTF-8 bytes of its texts,
    /// <see cref="ProtocolLimits.DeviceOverhead"/> and what its controls count
    /// </summary>
    public int ListBytes
    {
        get
        {
            int bytes = Encoding.UTF8.GetByteCount(this.Id) + Encoding.UTF8.GetByteCount(this.Name)
                        + (this.Description is null ? 0 : Encoding.UTF8.GetByteCount(this.Description)) + ProtocolLimits.DeviceOverhead;
            foreach (MixerChoice mixer in this.Mixers)
                bytes += mixer.ListBytes;

            return bytes;
        }
    }

    /// <summary>Checks the backend, the texts and the number of controls</summary>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidDevice"/></returns>
    internal TypeError? Validate()
    {
        if (new DeviceRef { Backend = this.Backend, Id = this.Id }.Validate(false) is not null
            || !PlayerInfo.IsInfoText(this.Name) || (this.Description is not null && !PlayerInfo.IsInfoText(this.Description))
            || this.Mixers.Count > ProtocolLimits.MaxDeviceMixers)
            return TypeError.InvalidDevice;

        foreach (MixerChoice mixer in this.Mixers)
        {
            if (mixer.Validate() is not null)
                return TypeError.InvalidDevice;
        }

        return null;
    }

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer)
    {
        writer.WriteStartObject();
        writer.Field("backend"u8, this.Backend);
        writer.Field("id"u8, this.Id);
        writer.Field("name"u8, this.Name);
        writer.Field("description"u8, this.Description);
        writer.Field("mixers"u8, this.Mixers);
        writer.WriteEndObject();
    }
}

/// <summary>Who configures the output of a player</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<ConfigSource>))]
public enum ConfigSource
{
    /// <summary>The player configures itself and declares its output in <see cref="ControlMessage.Hello"/></summary>
    Player,

    /// <summary>The server configures the player with <see cref="ControlMessage.SetOutputConfig"/></summary>
    Server,
}

/// <summary>The DSD output of an <see cref="OutputConfig"/>: DoP in a PCM carrier, or native DSD in a word</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<DsdChoice>))]
public enum DsdChoice
{
    /// <summary>DoP in 32-bit samples</summary>
    Dop,

    /// <summary>DoP in 24-bit samples of four bytes</summary>
    Dop24,

    /// <summary>DoP in 24-bit samples of three bytes</summary>
    Dop24_3,

    /// <summary>Native DSD in the word the device declares</summary>
    Native,

    /// <summary>Native DSD in 8-bit words</summary>
    U8,

    /// <summary>Native DSD in 16-bit little-endian words</summary>
    U16le,

    /// <summary>Native DSD in 16-bit big-endian words</summary>
    U16be,

    /// <summary>Native DSD in 32-bit little-endian words</summary>
    U32le,

    /// <summary>Native DSD in 32-bit big-endian words</summary>
    U32be,
}

/// <summary>How a player answers <see cref="ControlMessage.SetOutputConfig"/></summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<ConfigResult>))]
public enum ConfigResult
{
    /// <summary>The player plays with the configuration and declares its formats and its device next</summary>
    Applied,

    /// <summary>The player refused the configuration and stays as it was</summary>
    Rejected,

    /// <summary>The device of the configuration is missing: the player keeps the configuration and waits for it</summary>
    DeviceAbsent,
}

/// <summary>Why a player rejected an output configuration</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<ConfigError>))]
public enum ConfigError
{
    /// <summary>The fields do not fit together, or a value is outside what the backend takes</summary>
    InvalidValue,

    /// <summary>The backend is not in the build of the player</summary>
    BackendUnavailable,

    /// <summary>The hardware volume control is not among those of the device</summary>
    MixerAbsent,

    /// <summary>The device could not be read</summary>
    DeviceUnreadable,

    /// <summary>The device gives no format with the configuration</summary>
    NoFormats,

    /// <summary>The player configures itself</summary>
    NotConfigurable,
}
