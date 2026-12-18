// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Messages;

namespace LuxHPA.Protocol.Flow;

/// <summary>
/// Why <see cref="FlowReceiver"/> refuses a block, an end of stream or a consumption
/// </summary>
public enum FlowError
{
    /// <summary>The initial credit or the negotiated payload limit is zero, or the limit exceeds 256 KiB</summary>
    InvalidCapacity,

    /// <summary>The epoch is zero</summary>
    InvalidEpoch,

    /// <summary>The format of the epoch fails <see cref="AudioFormat.Validate"/></summary>
    InvalidFormat,

    /// <summary>
    /// The block has no units or exceeds the negotiated payload limit; its PCM or DSD data does not hold exactly its
    /// units; its Opus data is not a valid sequence of packets, decodes to fewer units than it declares, or to more
    /// while the end of stream lies past it
    /// </summary>
    InvalidPayload,

    /// <summary>The block belongs to another session</summary>
    WrongSession,

    /// <summary>The block belongs to another epoch</summary>
    StaleEpoch,

    /// <summary>The block or the end of stream does not continue the sequence</summary>
    WrongSequence,

    /// <summary>The block or the end of stream does not continue the position</summary>
    WrongPosition,

    /// <summary>The block would exceed the credit granted so far</summary>
    CreditExceeded,

    /// <summary>The epoch has already reached its end of stream</summary>
    AlreadyFinished,

    /// <summary>The block would cross the end-of-stream barrier, or follows the last Opus block of the epoch</summary>
    BeyondEnd,

    /// <summary>
    /// The end of stream differs from the one announced before, reaches only one of sequence and position, or lies past
    /// the last Opus block of the epoch
    /// </summary>
    ConflictingEnd,

    /// <summary>The admission was made against a state that has changed since</summary>
    StaleAdmission,

    /// <summary>More bytes consumed than received</summary>
    ConsumeExceeded,

    /// <summary>A counter overflowed</summary>
    Overflow,
}
