// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Messages;

/// <summary>Why the server refuses a handshake, sent in <see cref="ControlMessage.Reject"/></summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<RejectCode>))]
public enum RejectCode
{
    /// <summary>The player id is invalid</summary>
    InvalidPlayerId,

    /// <summary>A player with the same id is already connected</summary>
    DuplicatePlayerId,

    /// <summary>Another player id derives the same MAC address</summary>
    IdentityCollision,

    /// <summary>The capabilities are invalid</summary>
    InvalidCapabilities,

    /// <summary>The audio token is wrong or already used</summary>
    InvalidAudioToken,

    /// <summary>A handshake step did not arrive in time</summary>
    HandshakeTimeout,

    /// <summary>The server has reached its limits of players</summary>
    ServerBusy,

    /// <summary>An unexpected or invalid message</summary>
    ProtocolViolation,

    /// <summary>
    /// The <c>hello</c> carries a <see cref="LuxHPA.Protocol.ProtocolVersion"/> other than the server's, or none
    /// </summary>
    ProtocolVersionMismatch,
}

/// <summary>
/// Error reason carried by <see cref="ControlMessage.PrepareFailed"/>, <see cref="ControlMessage.ControlResult"/> and
/// <see cref="ControlMessage.Error"/>
/// </summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<ErrorCode>))]
public enum ErrorCode
{
    /// <summary>A command id that does not grow</summary>
    StaleCommand,

    /// <summary>The command does not apply to the state of the epoch</summary>
    InvalidState,

    /// <summary>A format the player did not declare</summary>
    UnsupportedFormat,

    /// <summary>The device did not open</summary>
    DeviceOpenFailed,

    /// <summary>The output or the engine failed during the epoch</summary>
    DeviceIo,

    /// <summary>The queue of duration commands is full</summary>
    BufferOverflow,
}

/// <summary>Epoch state reported in <see cref="ControlMessage.PlaybackStatus"/></summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<PlaybackState>))]
public enum PlaybackState
{
    /// <summary>The epoch is prepared and playback has not started</summary>
    Idle,

    /// <summary>Started, or run out of audio while playing: filling the output before playing</summary>
    Buffering,

    /// <summary>The output is playing</summary>
    Playing,

    /// <summary>Plain pause or an applied <see cref="ControlMessage.PauseFor"/></summary>
    Paused,

    /// <summary>An applied <see cref="ControlMessage.ResumeAt"/> waiting for its deadline</summary>
    Scheduled,

    /// <summary>A <see cref="ControlMessage.Skip"/> in progress</summary>
    Skipping,

    /// <summary>The player is emptying its output</summary>
    Draining,

    /// <summary>The output has drained</summary>
    Ended,

    /// <summary>The epoch was closed by a local output or engine failure</summary>
    Failed,
}

/// <summary>Progress of a duration command, reported in <see cref="ControlMessage.ControlResult"/></summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<ControlPhase>))]
public enum ControlPhase
{
    /// <summary>The command is installed</summary>
    Applied,

    /// <summary>The pause is over, the deadline has come or the skip has finished</summary>
    Completed,

    /// <summary>A later command, <see cref="ControlMessage.Stop"/> or <see cref="ControlMessage.Flush"/> replaced it</summary>
    Superseded,

    /// <summary>The command was refused; <see cref="ControlMessage.ControlResult.Error"/> gives the reason</summary>
    Rejected,
}

/// <summary>How the player obtained a reported position</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<PositionQuality>))]
public enum PositionQuality
{
    /// <summary>No position is known</summary>
    Unavailable,

    /// <summary>Computed by the player without an observation of the device</summary>
    Estimated,

    /// <summary>Observed on the device</summary>
    Measured,
}

/// <summary>Player log level, from least to most verbose</summary>
[JsonConverter(typeof(SnakeCaseEnumConverter<LogLevel>))]
public enum LogLevel
{
    /// <summary>Errors only</summary>
    Error,

    /// <summary>Warnings and errors</summary>
    Warn,

    /// <summary>Information, warnings and errors</summary>
    Info,

    /// <summary>Every line: debug lines and the levels above</summary>
    Debug,
}
