// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// A message on the control connection, plus <see cref="AttachAudio"/> and <see cref="AudioAttached"/> on the audio
/// connection. It travels as a JSON object whose <c>type</c> names the message in snake_case.
/// </summary>
/// <remarks>
/// <para>
/// The player sends <see cref="Hello"/> with its id, its <see cref="PlayerInfo"/> and the <see cref="Capabilities"/>
/// it accepts; the server answers <see cref="Welcome"/> with the <see cref="SessionId"/> and an
/// <see cref="AudioToken"/>, or <see cref="Reject"/>. The player opens the audio connection with
/// <see cref="AttachAudio"/>, and the server completes the handshake with <see cref="SessionReady"/> and
/// <see cref="MusicServerVolume"/>.
/// </para>
/// <para>
/// An epoch is a continuous stretch of audio in one <see cref="AudioFormat"/>. The server opens it with
/// <see cref="Prepare"/>; the player opens its output, answers <see cref="Prepared"/> and grants credit with
/// <see cref="Credit"/>. The server then sends <see cref="Start"/> and the audio blocks within the credit, and ends the
/// epoch with <see cref="EndOfStream"/>. The player reports its state with <see cref="PlaybackStatus"/>.
/// </para>
/// <para>
/// A player the server configures says so in <see cref="Hello"/>, without formats or device. The server lists its
/// devices with <see cref="ListDevices"/>, reads one with <see cref="QueryDevice"/> and gives it its output with
/// <see cref="SetOutputConfig"/>; the player then declares its formats and its device with
/// <see cref="CapabilitiesChanged"/> and <see cref="PlayerInfoChanged"/>.
/// </para>
/// </remarks>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "type")]
[JsonDerivedType(typeof(Hello), "hello")]
[JsonDerivedType(typeof(Welcome), "welcome")]
[JsonDerivedType(typeof(Reject), "reject")]
[JsonDerivedType(typeof(AttachAudio), "attach_audio")]
[JsonDerivedType(typeof(AudioAttached), "audio_attached")]
[JsonDerivedType(typeof(SessionReady), "session_ready")]
[JsonDerivedType(typeof(MusicServerVolume), "server_volume")]
[JsonDerivedType(typeof(CapabilitiesChanged), "capabilities_changed")]
[JsonDerivedType(typeof(PlayerInfoChanged), "player_info_changed")]
[JsonDerivedType(typeof(Prepare), "prepare")]
[JsonDerivedType(typeof(Prepared), "prepared")]
[JsonDerivedType(typeof(PrepareFailed), "prepare_failed")]
[JsonDerivedType(typeof(Start), "start")]
[JsonDerivedType(typeof(Pause), "pause")]
[JsonDerivedType(typeof(Resume), "resume")]
[JsonDerivedType(typeof(PauseFor), "pause_for")]
[JsonDerivedType(typeof(Skip), "skip")]
[JsonDerivedType(typeof(ResumeAt), "resume_at")]
[JsonDerivedType(typeof(ControlResult), "control_result")]
[JsonDerivedType(typeof(Flush), "flush")]
[JsonDerivedType(typeof(Flushed), "flushed")]
[JsonDerivedType(typeof(Stop), "stop")]
[JsonDerivedType(typeof(Stopped), "stopped")]
[JsonDerivedType(typeof(EndOfStream), "end_of_stream")]
[JsonDerivedType(typeof(Credit), "credit")]
[JsonDerivedType(typeof(PlaybackStatus), "playback_status")]
[JsonDerivedType(typeof(Volume), "volume")]
[JsonDerivedType(typeof(VolumeApplied), "volume_applied")]
[JsonDerivedType(typeof(DeviceVolumeChanged), "device_volume_changed")]
[JsonDerivedType(typeof(Ir), "ir")]
[JsonDerivedType(typeof(Heartbeat), "heartbeat")]
[JsonDerivedType(typeof(ClockStatus), "clock_status")]
[JsonDerivedType(typeof(Error), "error")]
[JsonDerivedType(typeof(LogLines), "log_lines")]
[JsonDerivedType(typeof(SetLogLevel), "set_log_level")]
[JsonDerivedType(typeof(LogLevelApplied), "log_level_applied")]
[JsonDerivedType(typeof(ListDevices), "list_devices")]
[JsonDerivedType(typeof(Devices), "devices")]
[JsonDerivedType(typeof(QueryDevice), "query_device")]
[JsonDerivedType(typeof(DeviceQueried), "device_queried")]
[JsonDerivedType(typeof(SetOutputConfig), "set_output_config")]
[JsonDerivedType(typeof(OutputConfigApplied), "output_config_applied")]
[JsonDerivedType(typeof(DeviceAbsent), "device_absent")]
public abstract partial record ControlMessage : IJsonWritable
{
    #region Constructor

    /// <summary>
    /// Closes the hierarchy to the nested messages
    /// </summary>
    private ControlMessage()
    {
    }

    #endregion

    #region Internal methods

    /// <summary>
    /// Checks the field constraints of the message: nonzero ids, valid formats and capabilities, gain range, log
    /// bounds and handshake timing
    /// </summary>
    /// <returns><see langword="null"/> when the message is valid, otherwise the broken constraint</returns>
    internal virtual TypeError? Validate() => null;

    /// <summary>Writes the message as a JSON object, with <c>type</c> first and the fields in the order of the wire contract</summary>
    /// <param name="writer">The writer</param>
    internal abstract void Write(Utf8JsonWriter writer);

    #endregion

    #region Private methods

    /// <inheritdoc />
    void IJsonWritable.Write(Utf8JsonWriter writer) => this.Write(writer);

    /// <summary>The rule of every epoch field: nonzero</summary>
    /// <param name="epoch">The epoch</param>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidEpoch"/></returns>
    private static TypeError? RequireEpoch(WireU64 epoch) => epoch.Value == 0 ? TypeError.InvalidEpoch : null;

    /// <summary>The rule of every log request id: nonzero</summary>
    /// <param name="request">The request id</param>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidLog"/></returns>
    private static TypeError? RequireRequest(WireU64 request) => request.Value == 0 ? TypeError.InvalidLog : null;

    /// <summary>The rule of every request id of a device or output configuration request: nonzero</summary>
    /// <param name="request">The request id</param>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidRequest"/></returns>
    private static TypeError? RequireOutputRequest(WireU64 request) => request.Value == 0 ? TypeError.InvalidRequest : null;

    /// <summary>The rule of every command id: nonzero</summary>
    /// <param name="command">The command id</param>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidCommand"/></returns>
    private static TypeError? RequireCommand(WireU64 command) => command.Value == 0 ? TypeError.InvalidCommand : null;

    /// <summary>The rule of every pair of gains: each in <c>0..=65536</c></summary>
    /// <param name="left">The left gain, Q16.16</param>
    /// <param name="right">The right gain, Q16.16</param>
    /// <returns><see langword="null"/>, or <see cref="TypeError.InvalidVolume"/></returns>
    private static TypeError? RequireGains(int left, int right)
    {
        if (left < 0 || left > ProtocolLimits.UnityGainQ16_16 || right < 0 || right > ProtocolLimits.UnityGainQ16_16)
            return TypeError.InvalidVolume;

        return null;
    }

    #endregion
}
