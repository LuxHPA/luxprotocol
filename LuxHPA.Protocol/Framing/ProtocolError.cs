// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Messages;

namespace LuxHPA.Protocol.Framing;

/// <summary>
/// Why a frame cannot be encoded or decoded
/// </summary>
public enum ProtocolError
{
    /// <summary>The frame does not start with <c>LUXH</c></summary>
    BadMagic,

    /// <summary>The header carries a frame type other than control (1) or audio (2)</summary>
    UnknownKind,

    /// <summary>The body length is below the minimum of its frame type</summary>
    InvalidLength,

    /// <summary>The body exceeds the limit of its frame type</summary>
    FrameTooLarge,

    /// <summary>The control body is not canonical JSON of a known message</summary>
    InvalidControl,

    /// <summary>The control message is well formed but breaks a field constraint</summary>
    InvalidMessage,

    /// <summary>The audio metadata has a zero epoch or zero units</summary>
    InvalidAudio,

    /// <summary>The connection ended within a frame</summary>
    Truncated,
}

/// <summary>
/// A frame that cannot be encoded or decoded. On a <see cref="FrameReader"/> the error stays latched: the connection
/// is over.
/// </summary>
public sealed class ProtocolException : Exception
{
    #region Constructor

    /// <summary>
    /// Creates the exception of an error, with its message
    /// </summary>
    /// <param name="error">What failed</param>
    /// <param name="unknownKind">The frame type of the header, for <see cref="ProtocolError.UnknownKind"/></param>
    /// <param name="messageError">The broken constraint, for <see cref="ProtocolError.InvalidMessage"/></param>
    internal ProtocolException(ProtocolError error, ushort unknownKind = 0, TypeError? messageError = null)
        : base(error switch
        {
            ProtocolError.BadMagic => "invalid protocol magic",
            ProtocolError.UnknownKind => $"unknown frame kind {unknownKind}",
            ProtocolError.InvalidLength => "frame has an invalid length",
            ProtocolError.FrameTooLarge => "frame exceeds its wire limit",
            ProtocolError.InvalidControl => "control JSON is invalid or non-canonical",
            ProtocolError.InvalidMessage => $"control message is invalid: {messageError?.Describe()}",
            ProtocolError.InvalidAudio => "audio metadata is invalid",
            ProtocolError.Truncated => "connection ended within a frame",
            _ => throw new ArgumentOutOfRangeException(nameof(error)),
        })
    {
        this.Error = error;
        this.UnknownKind = unknownKind;
        this.MessageError = messageError;
    }

    #endregion

    #region Properties

    /// <summary>What failed</summary>
    public ProtocolError Error { get; }

    /// <summary>The frame type of the header, for <see cref="ProtocolError.UnknownKind"/></summary>
    public ushort UnknownKind { get; }

    /// <summary>The broken constraint, for <see cref="ProtocolError.InvalidMessage"/></summary>
    public TypeError? MessageError { get; }

    #endregion
}
