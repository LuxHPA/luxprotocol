// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol.Messages;

/// <summary>
/// Why a message or value fails validation
/// </summary>
public enum TypeError
{
    /// <summary>A required string is empty</summary>
    EmptyString,

    /// <summary>DSD units that are not a multiple of 8</summary>
    InvalidAlignment,

    /// <summary>Capabilities out of their bounds</summary>
    InvalidCapabilities,

    /// <summary>A zero command id, or a <see cref="ControlMessage.ControlResult"/> whose fields do not match its phase</summary>
    InvalidCommand,

    /// <summary>A zero epoch</summary>
    InvalidEpoch,

    /// <summary>
    /// An audio or device format out of its bounds, or a <see cref="ControlMessage.Prepare"/> whose codec delay is
    /// present without an Opus format or absent with one
    /// </summary>
    InvalidFormat,

    /// <summary>A <see cref="ControlMessage.Welcome"/> with a zero heartbeat interval or a timeout not above it</summary>
    InvalidHandshake,

    /// <summary>A log request, line or batch out of its bounds</summary>
    InvalidLog,

    /// <summary>An invalid player id</summary>
    InvalidPlayerId,

    /// <summary>Player information out of its bounds</summary>
    InvalidPlayerInfo,

    /// <summary>
    /// A gain outside <c>0..=65536</c>, a neutral volume outside <c>0..=100</c>, a fixed volume below unity or
    /// reported, or device steps outside their range
    /// </summary>
    InvalidVolume,
}

/// <summary>
/// Readable text of <see cref="TypeError"/>
/// </summary>
public static class TypeErrorExtensions
{
    /// <summary>Describes the error in one line</summary>
    /// <param name="error">The error</param>
    /// <returns>The description</returns>
    public static string Describe(this TypeError error) => error switch
    {
        TypeError.EmptyString => "required string is empty",
        TypeError.InvalidAlignment => "audio units are not byte-aligned",
        TypeError.InvalidCapabilities => "capability list or payload limit is invalid",
        TypeError.InvalidCommand => "control command id or result is invalid",
        TypeError.InvalidEpoch => "stream epoch must be nonzero",
        TypeError.InvalidFormat => "audio format is invalid or unsupported",
        TypeError.InvalidHandshake => "handshake timing is invalid",
        TypeError.InvalidLog => "log request, line, or batch is invalid",
        TypeError.InvalidPlayerId => "player id is invalid",
        TypeError.InvalidPlayerInfo => "player information is out of bounds",
        TypeError.InvalidVolume => "volume gain, neutral volume or device steps outside their range",
        _ => throw new ArgumentOutOfRangeException(nameof(error)),
    };
}
