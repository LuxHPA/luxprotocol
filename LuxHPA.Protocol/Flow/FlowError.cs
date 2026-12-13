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
    /// The block has no units, exceeds the negotiated payload limit or does not hold exactly its units in the epoch
    /// format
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

    /// <summary>The block would cross the end-of-stream barrier</summary>
    BeyondEnd,

    /// <summary>The end of stream differs from the one announced before, or reaches only one of sequence and position</summary>
    ConflictingEnd,

    /// <summary>The admission was made against a state that has changed since</summary>
    StaleAdmission,

    /// <summary>More bytes consumed than received</summary>
    ConsumeExceeded,

    /// <summary>A counter overflowed</summary>
    Overflow,
}
