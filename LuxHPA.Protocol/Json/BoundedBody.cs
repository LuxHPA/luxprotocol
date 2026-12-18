// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Framing;
using System.Buffers;

namespace LuxHPA.Protocol.Json;

/// <summary>
/// The buffer of one control body, allocated once: a write past <see cref="ProtocolLimits.MaxControlBody"/> stops
/// the encoding
/// </summary>
/// <remarks>
/// The JSON writer asks for room ahead of each token, up to its growth size of 4 KiB; the buffer holds that much
/// beyond the limit so that a body within the limit always gets the room it asks for. The final length is checked
/// against the limit exactly.
/// </remarks>
internal sealed class BoundedBody : IBufferWriter<byte>
{
    #region Fields

    /// <summary>
    /// The bytes of the body, with the growth room of the JSON writer beyond the limit
    /// </summary>
    private readonly byte[] _buffer = new byte[ProtocolLimits.MaxControlBody + 2 * 4096];

    /// <summary>
    /// The number of bytes written
    /// </summary>
    private int _written;

    #endregion

    #region Public methods

    /// <summary>Empties the body</summary>
    public void Clear() => this._written = 0;

    /// <inheritdoc />
    public void Advance(int count) => this._written += count;

    /// <inheritdoc />
    /// <exception cref="ProtocolException"><see cref="ProtocolError.FrameTooLarge"/> when the room left is below the hint</exception>
    public Memory<byte> GetMemory(int sizeHint = 0)
    {
        if (sizeHint > this._buffer.Length - this._written)
            throw new ProtocolException(ProtocolError.FrameTooLarge);

        return this._buffer.AsMemory(this._written);
    }

    /// <inheritdoc />
    /// <exception cref="ProtocolException"><see cref="ProtocolError.FrameTooLarge"/> when the room left is below the hint</exception>
    public Span<byte> GetSpan(int sizeHint = 0)
    {
        if (sizeHint > this._buffer.Length - this._written)
            throw new ProtocolException(ProtocolError.FrameTooLarge);

        return this._buffer.AsSpan(this._written);
    }

    #endregion

    #region Properties

    /// <summary>The bytes written</summary>
    public ReadOnlySpan<byte> WrittenSpan => this._buffer.AsSpan(0, this._written);

    #endregion
}
