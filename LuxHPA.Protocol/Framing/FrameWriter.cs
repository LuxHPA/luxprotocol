// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Buffers.Binary;
using System.Text.Json;

namespace LuxHPA.Protocol.Framing;

/// <summary>
/// Encodes complete frames into an <see cref="IBufferWriter{T}"/>, such as the <c>PipeWriter</c> of a connection
/// </summary>
/// <remarks>
/// An encoder that fails advances the destination by nothing. Each control message writes its own JSON into a body
/// buffer of <see cref="ProtocolLimits.MaxControlBody"/> that the instance allocates once, so that encoding allocates
/// nothing; one instance serves one writer at a time.
/// </remarks>
public sealed class FrameWriter
{
    #region Fields

    /// <summary>
    /// The buffer of the control body being encoded
    /// </summary>
    private readonly BoundedBody _body = new BoundedBody();

    /// <summary>
    /// The JSON writer on <see cref="_body"/>
    /// </summary>
    private readonly Utf8JsonWriter _json;

    #endregion

    #region Constructor

    /// <summary>Creates the encoder with its control body buffer</summary>
    public FrameWriter()
    {
        this._json = new Utf8JsonWriter(this._body);
    }

    #endregion

    #region Public methods

    /// <summary>Validates <paramref name="message"/> and writes it as a complete control frame</summary>
    /// <param name="message">The message</param>
    /// <param name="destination">The writer that receives the frame</param>
    /// <exception cref="ProtocolException">
    /// <see cref="ProtocolError.InvalidMessage"/> when the message breaks a field constraint,
    /// <see cref="ProtocolError.FrameTooLarge"/> when its JSON exceeds <see cref="ProtocolLimits.MaxControlBody"/>
    /// </exception>
    public void WriteControl(ControlMessage message, IBufferWriter<byte> destination)
    {
        TypeError? error = message.Validate();
        if (error.HasValue)
            throw new ProtocolException(ProtocolError.InvalidMessage, messageError: error);

        this._body.Clear();
        this._json.Reset(this._body);
        message.Write(this._json);
        this._json.Flush();
        this.WriteBody(destination);
    }

    /// <summary>
    /// Writes a complete <see cref="ControlMessage.Credit"/> frame of these fields, without a message object: the
    /// encoding allocates nothing, for the credit a player grants at every block it plays
    /// </summary>
    /// <param name="session">Session of <see cref="ControlMessage.Welcome"/></param>
    /// <param name="epoch">The epoch, nonzero</param>
    /// <param name="totalGrantedBytes">Audio data bytes the server may have sent in the epoch so far</param>
    /// <param name="destination">The writer that receives the frame</param>
    /// <exception cref="ProtocolException"><see cref="ProtocolError.InvalidMessage"/> for a zero epoch</exception>
    public void WriteCredit(SessionId session, WireU64 epoch, WireU64 totalGrantedBytes, IBufferWriter<byte> destination)
    {
        TypeError? error = ControlMessage.Credit.Validate(epoch);
        if (error.HasValue)
            throw new ProtocolException(ProtocolError.InvalidMessage, messageError: error);

        this._body.Clear();
        this._json.Reset(this._body);
        ControlMessage.Credit.Write(this._json, session, epoch, totalGrantedBytes);
        this._json.Flush();
        this.WriteBody(destination);
    }

    /// <summary>Writes a complete audio frame: the header, the audio metadata and <paramref name="data"/></summary>
    /// <param name="header">The audio metadata</param>
    /// <param name="data">The audio data, at most 256 KiB</param>
    /// <param name="destination">The writer that receives the frame</param>
    /// <exception cref="ProtocolException">
    /// <see cref="ProtocolError.InvalidAudio"/> for a zero epoch or zero units, <see cref="ProtocolError.FrameTooLarge"/>
    /// for data above 256 KiB
    /// </exception>
    public static void WriteAudio(in AudioHeader header, ReadOnlySpan<byte> data, IBufferWriter<byte> destination)
    {
        if (header.Epoch.Value == 0 || header.Units == 0)
            throw new ProtocolException(ProtocolError.InvalidAudio);

        if (data.Length > ProtocolLimits.MaxAudioData)
            throw new ProtocolException(ProtocolError.FrameTooLarge);

        int bodyLength = ProtocolLimits.AudioMetadataLength + data.Length;
        Span<byte> frame = destination.GetSpan(ProtocolLimits.HeaderLength + bodyLength);
        BinaryPrimitives.WriteUInt32BigEndian(frame, ProtocolLimits.Magic);
        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(4), (ushort)FrameKind.Audio);
        BinaryPrimitives.WriteUInt32BigEndian(frame.Slice(6), (uint)bodyLength);
        header.Write(frame.Slice(ProtocolLimits.HeaderLength));
        data.CopyTo(frame.Slice(ProtocolLimits.HeaderLength + ProtocolLimits.AudioMetadataLength));
        destination.Advance(ProtocolLimits.HeaderLength + bodyLength);
    }

    #endregion

    #region Private methods

    /// <summary>Frames the JSON body just written into <paramref name="destination"/></summary>
    /// <param name="destination">The writer that receives the frame</param>
    /// <exception cref="ProtocolException"><see cref="ProtocolError.FrameTooLarge"/> when the body exceeds its limit</exception>
    private void WriteBody(IBufferWriter<byte> destination)
    {
        ReadOnlySpan<byte> written = this._body.WrittenSpan;
        if (written.Length > ProtocolLimits.MaxControlBody)
            throw new ProtocolException(ProtocolError.FrameTooLarge);

        Span<byte> frame = destination.GetSpan(ProtocolLimits.HeaderLength + written.Length);
        BinaryPrimitives.WriteUInt32BigEndian(frame, ProtocolLimits.Magic);
        BinaryPrimitives.WriteUInt16BigEndian(frame.Slice(4), (ushort)FrameKind.Control);
        BinaryPrimitives.WriteUInt32BigEndian(frame.Slice(6), (uint)written.Length);
        written.CopyTo(frame.Slice(ProtocolLimits.HeaderLength));
        destination.Advance(ProtocolLimits.HeaderLength + written.Length);
    }

    #endregion
}
