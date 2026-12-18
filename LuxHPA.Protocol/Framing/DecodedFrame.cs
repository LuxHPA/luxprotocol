// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Messages;
using System.Buffers;

namespace LuxHPA.Protocol.Framing;

/// <summary>
/// A complete decoded frame: a validated control message, the <c>hello</c> of a player of another protocol version, or
/// an audio block
/// </summary>
public readonly struct DecodedFrame
{
    #region Constructor

    /// <summary>
    /// A control frame
    /// </summary>
    /// <param name="control">The validated message</param>
    internal DecodedFrame(ControlMessage control)
    {
        this.Kind = FrameKind.Control;
        this.Control = control;
    }

    /// <summary>
    /// The <c>hello</c> of a player of another protocol version, or without one
    /// </summary>
    /// <param name="otherVersion">What the <c>hello</c> tells of the player</param>
    internal DecodedFrame(HelloPreview otherVersion)
    {
        this.Kind = FrameKind.Control;
        this.OtherVersion = otherVersion;
    }

    /// <summary>
    /// An audio frame
    /// </summary>
    /// <param name="header">The metadata of the block</param>
    /// <param name="data">The audio data</param>
    internal DecodedFrame(AudioHeader header, ReadOnlySequence<byte> data)
    {
        this.Kind = FrameKind.Audio;
        this.AudioHeader = header;
        this.AudioData = data;
    }

    #endregion

    #region Properties

    /// <summary>Control or audio</summary>
    public FrameKind Kind { get; }

    /// <summary>The control message, for a control frame other than <see cref="OtherVersion"/></summary>
    public ControlMessage? Control { get; }

    /// <summary>
    /// The <c>hello</c> of a player of another protocol version, or without one, from a <see cref="FrameReader"/> of a
    /// <c>hello</c>; <see cref="Control"/> is then null
    /// </summary>
    public HelloPreview? OtherVersion { get; }

    /// <summary>The metadata of the audio block, for an audio frame</summary>
    public AudioHeader AudioHeader { get; }

    /// <summary>
    /// The audio data, for an audio frame: <see cref="AudioHeader.Units"/> in the epoch format, as
    /// <see cref="Flow.FlowReceiver"/> checks. It borrows the receive buffer and stays valid until the next read of the
    /// <see cref="FrameReader"/>.
    /// </summary>
    public ReadOnlySequence<byte> AudioData { get; }

    #endregion
}
