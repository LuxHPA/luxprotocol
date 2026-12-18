// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Buffers.Binary;
using System.IO.Pipelines;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace LuxHPA.Protocol.Framing;

/// <summary>
/// Reads the frames of one connection from a <see cref="PipeReader"/>
/// </summary>
/// <remarks>
/// <para>
/// Each <see cref="ReadAsync"/> or <see cref="TryRead"/> returns one frame. The audio data of a frame borrows the
/// buffer of the pipe until the next read, which releases it. A decoding error stays latched: every later read throws
/// it again.
/// </para>
/// <para>
/// The reader holds a frame unconsumed until it is complete, so the pipe lets at least
/// <see cref="ProtocolLimits.HeaderLength"/> plus <see cref="ProtocolLimits.MaxAudioBody"/> bytes through before it
/// pauses its writer.
/// </para>
/// </remarks>
public sealed class FrameReader
{
    #region Fields

    /// <summary>
    /// The pipe of the connection
    /// </summary>
    private readonly PipeReader _reader;

    /// <summary>
    /// The latched decoding error, thrown again by every later read
    /// </summary>
    private ProtocolException? _failure;

    /// <summary>
    /// The end of the frame returned last, released by the next read
    /// </summary>
    private SequencePosition? _frameEnd;

    /// <summary>
    /// Whether the next frame is the <c>hello</c> of a player, read first for its protocol version
    /// </summary>
    private bool _hello;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the reader of a connection
    /// </summary>
    /// <param name="reader">The pipe of the connection</param>
    /// <param name="hello">
    /// The first frame is the <c>hello</c> of a player: a <c>hello</c> whose <c>protocol_version</c> is missing or
    /// other than <see cref="ProtocolVersion.Current"/> is read only for its <see cref="HelloPreview"/>, whatever
    /// its other fields, and returned as <see cref="DecodedFrame.OtherVersion"/>
    /// </param>
    public FrameReader(PipeReader reader, bool hello = false)
    {
        this._reader = reader;
        this._hello = hello;
    }

    #endregion

    #region Public methods

    /// <summary>Reads the next complete frame</summary>
    /// <param name="cancellationToken">Cancels the wait for data</param>
    /// <returns>The frame, or <see langword="null"/> when the connection ended between two frames</returns>
    /// <exception cref="ProtocolException">
    /// The bytes break the framing, or the connection ended within a frame (<see cref="ProtocolError.Truncated"/>)
    /// </exception>
    /// <exception cref="OperationCanceledException">The read was cancelled</exception>
    [AsyncMethodBuilder(typeof(PoolingAsyncValueTaskMethodBuilder<>))]
    public async ValueTask<DecodedFrame?> ReadAsync(CancellationToken cancellationToken = default)
    {
        this.Release();
        while (true)
        {
            ReadResult read = await this._reader.ReadAsync(cancellationToken).ConfigureAwait(false);
            if (this.Take(read, cancellationToken, out DecodedFrame? frame))
                return frame;
        }
    }

    /// <summary>
    /// Reads the next frame when the pipe already holds all of it, without waiting: a reader polled on its own thread
    /// takes its frames without the state of an asynchronous read
    /// </summary>
    /// <param name="frame">The frame, or <see langword="null"/> when the connection ended between two frames</param>
    /// <returns><see langword="false"/> while the next frame is not complete</returns>
    /// <exception cref="ProtocolException">
    /// The bytes break the framing, or the connection ended within a frame (<see cref="ProtocolError.Truncated"/>)
    /// </exception>
    /// <exception cref="OperationCanceledException">The read was cancelled</exception>
    public bool TryRead(out DecodedFrame? frame)
    {
        this.Release();
        frame = null;
        return this._reader.TryRead(out ReadResult read) && this.Take(read, CancellationToken.None, out frame);
    }

    #endregion

    #region Internal methods

    /// <summary>Decodes the frame at the start of <paramref name="buffer"/>, once it is complete</summary>
    /// <param name="buffer">The bytes received and not yet consumed</param>
    /// <param name="end">The end of the frame, when one is returned</param>
    /// <param name="hello">The frame is the <c>hello</c> of a player, read first for its protocol version</param>
    /// <returns>The frame, or <see langword="null"/> while it is incomplete</returns>
    /// <exception cref="ProtocolException">The header or the body breaks the framing</exception>
    internal static DecodedFrame? Decode(ReadOnlySequence<byte> buffer, out SequencePosition end, bool hello = false)
    {
        end = buffer.Start;
        if (buffer.Length < ProtocolLimits.HeaderLength)
            return null;

        Span<byte> header = stackalloc byte[ProtocolLimits.HeaderLength];
        buffer.Slice(0, ProtocolLimits.HeaderLength).CopyTo(header);
        if (BinaryPrimitives.ReadUInt32BigEndian(header) != ProtocolLimits.Magic)
            throw new ProtocolException(ProtocolError.BadMagic);

        FrameKind kind = (FrameKind)BinaryPrimitives.ReadUInt16BigEndian(header.Slice(4));
        int minimum;
        int maximum;
        switch (kind)
        {
            case FrameKind.Control:
                minimum = 0;
                maximum = ProtocolLimits.MaxControlBody;
                break;
            case FrameKind.Audio:
                minimum = ProtocolLimits.AudioMetadataLength;
                maximum = ProtocolLimits.MaxAudioBody;
                break;
            default:
                throw new ProtocolException(ProtocolError.UnknownKind, unknownKind: (ushort)kind);
        }

        uint bodyLength = BinaryPrimitives.ReadUInt32BigEndian(header.Slice(6));
        if (bodyLength > maximum)
            throw new ProtocolException(ProtocolError.FrameTooLarge);

        if (bodyLength < minimum)
            throw new ProtocolException(ProtocolError.InvalidLength);

        if (buffer.Length < ProtocolLimits.HeaderLength + bodyLength)
            return null;

        ReadOnlySequence<byte> body = buffer.Slice(ProtocolLimits.HeaderLength, bodyLength);
        end = body.End;
        if (kind == FrameKind.Control)
        {
            HelloPreview? otherVersion = hello ? HelloPreview.Read(body) : null;
            return otherVersion is not null ? new DecodedFrame(otherVersion) : new DecodedFrame(DecodeControl(body));
        }

        return DecodeAudio(body);
    }

    /// <summary>Parses and validates a control body</summary>
    /// <param name="body">The JSON of the message</param>
    /// <returns>The message</returns>
    /// <exception cref="ProtocolException">
    /// <see cref="ProtocolError.InvalidControl"/> when the body is not canonical JSON of a known message,
    /// <see cref="ProtocolError.InvalidMessage"/> when the message breaks a field constraint
    /// </exception>
    internal static ControlMessage DecodeControl(ReadOnlySequence<byte> body)
    {
        ControlMessage? message;
        try
        {
            Utf8JsonReader json = new Utf8JsonReader(body);
            message = JsonSerializer.Deserialize(ref json, ProtocolJsonContext.Default.ControlMessage);
            // Whitespace alone may follow the message
            json.Read();
        }
        catch (Exception error)
        {
            if (!(error is JsonException || error is NotSupportedException || error is InvalidOperationException))
                throw;

            throw new ProtocolException(ProtocolError.InvalidControl);
        }

        if (message is null)
            throw new ProtocolException(ProtocolError.InvalidControl);

        TypeError? invalid = message.Validate();
        if (invalid.HasValue)
            throw new ProtocolException(ProtocolError.InvalidMessage, messageError: invalid);

        return message;
    }

    /// <summary>Splits an audio body into metadata and data</summary>
    /// <param name="body">At least the 44 bytes of the audio metadata</param>
    /// <returns>The audio frame</returns>
    /// <exception cref="ProtocolException"><see cref="ProtocolError.InvalidAudio"/> for a zero epoch or zero units</exception>
    internal static DecodedFrame DecodeAudio(ReadOnlySequence<byte> body)
    {
        Span<byte> metadata = stackalloc byte[ProtocolLimits.AudioMetadataLength];
        body.Slice(0, ProtocolLimits.AudioMetadataLength).CopyTo(metadata);
        AudioHeader header = AudioHeader.Read(metadata);
        if (header.Epoch.Value == 0 || header.Units == 0)
            throw new ProtocolException(ProtocolError.InvalidAudio);

        return new DecodedFrame(header, body.Slice(ProtocolLimits.AudioMetadataLength));
    }

    #endregion

    #region Private methods

    /// <summary>Releases the frame returned last and throws the latched decoding error</summary>
    private void Release()
    {
        if (this._failure is not null)
            throw this._failure;

        if (this._frameEnd.HasValue)
        {
            this._reader.AdvanceTo(this._frameEnd.Value);
            this._frameEnd = null;
        }
    }

    /// <summary>
    /// Takes the frame at the start of what <paramref name="read"/> returned, or marks it examined while the frame is
    /// incomplete
    /// </summary>
    /// <param name="read">A read of the pipe</param>
    /// <param name="cancellationToken">The token the read was cancelled with</param>
    /// <param name="frame">The frame, or <see langword="null"/> when the connection ended between two frames</param>
    /// <returns><see langword="false"/> while the frame is incomplete and more data can come</returns>
    private bool Take(ReadResult read, CancellationToken cancellationToken, out DecodedFrame? frame)
    {
        ReadOnlySequence<byte> buffer = read.Buffer;
        try
        {
            frame = Decode(buffer, out SequencePosition end, this._hello);
            if (frame is not null)
            {
                this._frameEnd = end;
                this._hello = false;
                return true;
            }
        }
        catch (ProtocolException error)
        {
            this._reader.AdvanceTo(buffer.Start, buffer.End);
            this._failure = error;
            throw;
        }

        this._reader.AdvanceTo(buffer.Start, buffer.End);
        if (read.IsCanceled)
            throw new OperationCanceledException(cancellationToken);

        if (!read.IsCompleted)
            return false;

        if (buffer.IsEmpty)
            return true;

        this._failure = new ProtocolException(ProtocolError.Truncated);
        throw this._failure;
    }

    #endregion
}
