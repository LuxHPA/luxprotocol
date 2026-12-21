// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol;

/// <summary>
/// Sizes and bounds of the Lux wire contract
/// </summary>
/// <remarks>
/// A player opens two binary WebSocket connections to the server, at <see cref="PlayerPaths.Control"/> and
/// <see cref="PlayerPaths.Audio"/>, whose messages form one byte stream each. Every frame starts with a header of
/// <see cref="HeaderLength"/> bytes: the magic <c>LUXH</c>, the <see cref="FrameKind"/> and the body length, in
/// big-endian. A control body is the JSON of a <see cref="Messages.ControlMessage"/>, at most
/// <see cref="MaxControlBody"/> bytes; an audio body is an <see cref="Framing.AudioHeader"/> followed by the audio data,
/// at most <see cref="MaxAudioBody"/> bytes.
/// </remarks>
public static class ProtocolLimits
{
    /// <summary>First four bytes of every frame: <c>LUXH</c></summary>
    internal const uint Magic = 0x4C55_5848;

    /// <summary>Length of the frame header: magic, kind and body length</summary>
    public const int HeaderLength = 10;

    /// <summary>Length of the metadata that starts every audio body</summary>
    internal const int AudioMetadataLength = 44;

    /// <summary>Largest control body, in bytes</summary>
    public const int MaxControlBody = 64 * 1024;

    /// <summary>Largest audio data after the audio metadata, in bytes</summary>
    internal const int MaxAudioData = 256 * 1024;

    /// <summary>Largest audio body: metadata plus data</summary>
    public const int MaxAudioBody = AudioMetadataLength + MaxAudioData;

    /// <summary>Largest number of formats in <see cref="Messages.Capabilities"/></summary>
    internal const int MaxCapabilities = 64;

    /// <summary>
    /// Largest <see cref="Messages.ControlMessage.LogLines"/> batch, as the sum of
    /// <see cref="Messages.LogLine.BatchBytes"/> of its lines. JSON escapes a byte of text into at most six, and each
    /// line counts <see cref="LogLineOverhead"/> bytes for its fields, so a batch within this limit stays inside
    /// <see cref="MaxControlBody"/>.
    /// </summary>
    public const int MaxLogBatch = 10 * 1024;

    /// <summary>
    /// Bytes a log line counts in <see cref="MaxLogBatch"/> besides its component and message: at least the JSON of
    /// its fields with empty strings
    /// </summary>
    public const int LogLineOverhead = 80;

    /// <summary>Largest log message, in bytes</summary>
    public const int MaxLogMessage = 4096;

    /// <summary>Largest log component name, in bytes</summary>
    public const int MaxLogComponent = 32;

    /// <summary>Largest string in <see cref="Messages.PlayerInfo"/> and largest player name, in bytes</summary>
    public const int MaxInfoText = 256;

    /// <summary>Largest number of rates in one list of <see cref="Messages.PlayerInfo"/></summary>
    internal const int MaxInfoRates = 64;

    /// <summary>
    /// Largest number of PCM, native DSD and DoP entries together in <see cref="Messages.DeviceCapabilities"/>
    /// </summary>
    internal const int MaxInfoEntries = 64;

    /// <summary>Longest player id, in bytes</summary>
    internal const int MaxPlayerId = 128;

    /// <summary>Largest number of devices in <see cref="Messages.ControlMessage.Devices"/></summary>
    public const int MaxListedDevices = 128;

    /// <summary>Largest number of hardware volume controls of one <see cref="Messages.ListedDevice"/></summary>
    public const int MaxDeviceMixers = 32;

    /// <summary>
    /// Largest device list of <see cref="Messages.ControlMessage.Devices"/>, as the sum of
    /// <see cref="Messages.ListedDevice.ListBytes"/> of its devices. The texts of a device carry no control
    /// characters, so JSON escapes a byte of them into at most two, and each device and control counts
    /// <see cref="DeviceOverhead"/> and <see cref="MixerOverhead"/> bytes for its fields: a list within this limit stays
    /// inside <see cref="MaxControlBody"/> with the rest of the message.
    /// </summary>
    public const int MaxDeviceList = 30 * 1024;

    /// <summary>
    /// Bytes a device counts in <see cref="MaxDeviceList"/> besides its texts: at least the JSON of its fields with
    /// empty strings
    /// </summary>
    public const int DeviceOverhead = 96;

    /// <summary>
    /// Bytes a hardware volume control counts in <see cref="MaxDeviceList"/> besides its texts: at least the JSON of
    /// its fields with empty strings
    /// </summary>
    public const int MixerOverhead = 48;

    /// <summary>Largest number of rates in <see cref="Messages.OutputConfig.RatesHz"/></summary>
    public const int MaxConfigRates = 20;

    /// <summary>A gain of 1 in Q16.16, the highest gain of <see cref="Messages.ControlMessage.Volume"/></summary>
    public const int UnityGainQ16_16 = 65_536;

    /// <summary>
    /// The highest neutral volume, of <see cref="Messages.ControlMessage.Volume"/> and
    /// <see cref="Messages.ControlMessage.DeviceVolumeChanged"/>: the neutral volumes go from 0 to this one
    /// </summary>
    public const int MaxVolume = 100;

    /// <summary>
    /// The level in dB of neutral volume 0 on an output without a hardware volume, where the player applies the volume
    /// to the samples: its scale runs linear in dB from this level at neutral volume 0 to 0 dB at
    /// <see cref="MaxVolume"/>
    /// </summary>
    public const double SoftwareVolumeMinDb = -60.0;
}
