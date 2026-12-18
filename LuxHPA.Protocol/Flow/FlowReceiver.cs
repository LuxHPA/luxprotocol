// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Framing;
using LuxHPA.Protocol.Messages;
using System.Buffers;

namespace LuxHPA.Protocol.Flow;

/// <summary>
/// Validates the audio of one epoch as a player receives it: byte credit, contiguity of the blocks and the
/// end-of-stream barrier
/// </summary>
/// <remarks>
/// <see cref="Admit"/> checks each block before it is stored and <see cref="Commit"/> applies it after;
/// <see cref="Consume"/> returns the credit to grant as the output plays; <see cref="End"/> installs the end-of-stream
/// barrier, which may arrive before the last blocks since it travels on the control connection. A rejected block
/// leaves the state unchanged. The data of a PCM or DSD block holds exactly its units; the data of an Opus block is a
/// valid sequence of packets that decodes to its units, or to more only in the last block of the epoch, after which
/// no block is admitted and the end of stream lands on the point it reached. The credit counts the bytes on the wire.
/// </remarks>
public sealed class FlowReceiver
{
    #region Fields

    /// <summary>
    /// The session of the blocks
    /// </summary>
    private readonly SessionId _session;

    /// <summary>
    /// The epoch, nonzero
    /// </summary>
    private readonly ulong _epoch;

    /// <summary>
    /// The format of the epoch, which sizes or structures the data of each block
    /// </summary>
    private readonly AudioFormat _format;

    /// <summary>
    /// The negotiated limit of audio data per block
    /// </summary>
    private readonly int _maxAudioPayload;

    /// <summary>
    /// Audio data bytes the sender may have sent in the epoch so far
    /// </summary>
    private ulong _totalGranted;

    /// <summary>
    /// Audio data bytes committed in the epoch so far
    /// </summary>
    private ulong _totalReceived;

    /// <summary>
    /// Audio data bytes the output consumed in the epoch so far
    /// </summary>
    private ulong _totalConsumed;

    /// <summary>
    /// The sequence the next block carries
    /// </summary>
    private ulong _nextSequence;

    /// <summary>
    /// The position the next block starts at
    /// </summary>
    private ulong _nextPosition;

    /// <summary>
    /// The end of stream, once announced
    /// </summary>
    private EndBarrier? _pendingEnd;

    /// <summary>
    /// Whether an Opus block that decodes to more units than it declares has been committed: it is the last of the
    /// epoch
    /// </summary>
    private bool _lastCommitted;

    #endregion

    #region Constructor

    /// <summary>
    /// Creates the receiver of a validated epoch
    /// </summary>
    /// <param name="session">The session of the blocks</param>
    /// <param name="epoch">The epoch, nonzero</param>
    /// <param name="format">The valid format of the epoch</param>
    /// <param name="maxAudioPayload">The negotiated limit of audio data per block</param>
    /// <param name="capacityBytes">The initial credit</param>
    /// <param name="startPosition">The position of the first block</param>
    private FlowReceiver(SessionId session, ulong epoch, AudioFormat format, int maxAudioPayload, ulong capacityBytes,
        ulong startPosition)
    {
        this._session = session;
        this._epoch = epoch;
        this._format = format;
        this._maxAudioPayload = maxAudioPayload;
        this._totalGranted = capacityBytes;
        this._nextPosition = startPosition;
    }

    #endregion

    #region Public methods

    /// <summary>
    /// Starts an epoch with <paramref name="capacityBytes"/> of initial credit and blocks expected from
    /// <paramref name="startPosition"/>
    /// </summary>
    /// <param name="session">The session of the blocks</param>
    /// <param name="epoch">The epoch, nonzero</param>
    /// <param name="format">The format of the epoch</param>
    /// <param name="maxAudioPayload">The negotiated limit of audio data per block, 1 byte to 256 KiB</param>
    /// <param name="capacityBytes">The initial credit, nonzero</param>
    /// <param name="startPosition">The position of the first block</param>
    /// <param name="receiver">The receiver, when the result is <see langword="null"/></param>
    /// <returns><see langword="null"/>, or why the epoch cannot start</returns>
    public static FlowError? Create(SessionId session, WireU64 epoch, AudioFormat format, uint maxAudioPayload,
        ulong capacityBytes, WireU64 startPosition, out FlowReceiver? receiver)
    {
        receiver = null;
        if (format.Validate() is not null)
            return FlowError.InvalidFormat;

        if (epoch.Value == 0)
            return FlowError.InvalidEpoch;

        if (capacityBytes == 0 || maxAudioPayload == 0 || maxAudioPayload > ProtocolLimits.MaxAudioData)
            return FlowError.InvalidCapacity;

        receiver = new FlowReceiver(session, epoch.Value, format, (int)maxAudioPayload, capacityBytes,
            startPosition.Value);
        return null;
    }

    /// <summary>Checks a complete block without changing the state; only <see cref="Commit"/> applies it</summary>
    /// <param name="header">The metadata of the block</param>
    /// <param name="data">The audio data of the block</param>
    /// <param name="admission">The admission to commit, when the result is <see langword="null"/></param>
    /// <returns><see langword="null"/>, or why the block is refused</returns>
    public FlowError? Admit(in AudioHeader header, ReadOnlySequence<byte> data, out Admission admission)
    {
        admission = default;
        if (this.IsFinished)
            return FlowError.AlreadyFinished;

        if (header.Session != this._session)
            return FlowError.WrongSession;

        if (header.Epoch.Value != this._epoch)
            return FlowError.StaleEpoch;

        if (header.Sequence.Value != this._nextSequence)
            return FlowError.WrongSequence;

        if (header.Position.Value != this._nextPosition)
            return FlowError.WrongPosition;

        if (this._lastCommitted)
            return FlowError.BeyondEnd;

        if (header.Units == 0 || data.Length > this._maxAudioPayload)
            return FlowError.InvalidPayload;

        bool last = false;
        if (this._format is AudioFormat.Opus)
        {
            if (!AudioFormat.Opus.TryCountUnits(data, out uint decoded) || decoded < header.Units)
                return FlowError.InvalidPayload;

            last = decoded > header.Units;
        }
        else
        {
            TypeError? lengthError = this._format.DataLengthForUnits(header.Units, out long expected);
            if (lengthError == TypeError.InvalidAlignment)
                return FlowError.InvalidPayload;

            if (lengthError.HasValue)
                return FlowError.InvalidFormat;

            if (expected != data.Length)
                return FlowError.InvalidPayload;
        }

        ulong dataLength = (ulong)data.Length;

        if (this._totalReceived > ulong.MaxValue - dataLength)
            return FlowError.Overflow;

        if (this._totalReceived + dataLength > this._totalGranted)
            return FlowError.CreditExceeded;

        if (this._nextSequence == ulong.MaxValue || this._nextPosition > ulong.MaxValue - header.Units)
            return FlowError.Overflow;

        ulong sequenceAfter = this._nextSequence + 1;
        ulong positionAfter = this._nextPosition + header.Units;
        if (this._pendingEnd.HasValue && !this._pendingEnd.Value.Admits(sequenceAfter, positionAfter))
            return FlowError.BeyondEnd;

        if (last && this._pendingEnd.HasValue && this._pendingEnd != new EndBarrier(sequenceAfter, positionAfter))
            return FlowError.InvalidPayload;

        admission = new Admission(this._session, this._epoch, this._totalReceived, this._nextSequence,
            this._nextPosition, dataLength, header.Units, last);
        return null;
    }

    /// <summary>Applies an admitted block. An admission made against a state that has changed since is refused and changes nothing.</summary>
    /// <param name="admission">The admission of <see cref="Admit"/></param>
    /// <returns><see langword="null"/>, or why the block is refused</returns>
    public FlowError? Commit(in Admission admission)
    {
        if (this.IsFinished)
            return FlowError.AlreadyFinished;

        if (admission.Session != this._session
            || admission.Epoch != this._epoch
            || admission.PriorReceived != this._totalReceived
            || admission.Sequence != this._nextSequence
            || admission.Position != this._nextPosition)
            return FlowError.StaleAdmission;

        if (this._totalReceived > ulong.MaxValue - admission.DataLength
            || this._nextSequence == ulong.MaxValue
            || this._nextPosition > ulong.MaxValue - admission.Units)
            return FlowError.Overflow;

        ulong received = this._totalReceived + admission.DataLength;
        ulong sequence = this._nextSequence + 1;
        ulong position = this._nextPosition + admission.Units;
        if (received > this._totalGranted)
            return FlowError.CreditExceeded;

        // The end of stream travels on control and can arrive between admit and commit: check the barrier again
        // before changing anything
        if (this._pendingEnd.HasValue && !this._pendingEnd.Value.Admits(sequence, position))
            return FlowError.BeyondEnd;

        if (admission.Last && this._pendingEnd.HasValue && this._pendingEnd != new EndBarrier(sequence, position))
            return FlowError.InvalidPayload;

        this._totalReceived = received;
        this._nextSequence = sequence;
        this._nextPosition = position;
        this._lastCommitted = admission.Last;
        if (this._pendingEnd == new EndBarrier(sequence, position))
            this.IsFinished = true;

        return null;
    }

    /// <summary>Replenishes the cumulative credit by exactly the number of consumed data bytes</summary>
    /// <param name="payloadBytes">The audio data bytes the output consumed</param>
    /// <param name="update">The counters to send in <see cref="ControlMessage.Credit"/>, when the result is <see langword="null"/></param>
    /// <returns><see langword="null"/>, or why the consumption is refused</returns>
    public FlowError? Consume(ulong payloadBytes, out CreditUpdate update)
    {
        update = default;
        if (this._totalConsumed > ulong.MaxValue - payloadBytes)
            return FlowError.Overflow;

        ulong consumed = this._totalConsumed + payloadBytes;
        if (consumed > this._totalReceived)
            return FlowError.ConsumeExceeded;

        if (this._totalGranted > ulong.MaxValue - payloadBytes)
            return FlowError.Overflow;

        this._totalConsumed = consumed;
        this._totalGranted += payloadBytes;
        update = new CreditUpdate(this._totalGranted, this._totalConsumed);
        return null;
    }

    /// <summary>
    /// Installs the end-of-stream barrier. While earlier audio is still in flight, blocks are admitted only up to the
    /// announced sequence and position. The same barrier again, as a resumed session sends it, changes nothing.
    /// </summary>
    /// <param name="sequence">The sequence of the block after the last one</param>
    /// <param name="endPosition">The position after the last unit</param>
    /// <returns><see langword="null"/>, or why the end of stream is refused</returns>
    public FlowError? End(WireU64 sequence, WireU64 endPosition)
    {
        EndBarrier barrier = new EndBarrier(sequence.Value, endPosition.Value);
        if (this.IsFinished)
            return this._pendingEnd == barrier ? null : FlowError.AlreadyFinished;

        if (this._pendingEnd.HasValue && this._pendingEnd.Value != barrier)
            return FlowError.ConflictingEnd;

        if (barrier.Sequence < this._nextSequence)
            return FlowError.WrongSequence;

        if (barrier.Position < this._nextPosition)
            return FlowError.WrongPosition;

        if ((barrier.Sequence == this._nextSequence) != (barrier.Position == this._nextPosition))
            return FlowError.ConflictingEnd;

        if (this._lastCommitted && barrier != new EndBarrier(this._nextSequence, this._nextPosition))
            return FlowError.ConflictingEnd;

        this._pendingEnd = barrier;
        if (barrier == new EndBarrier(this._nextSequence, this._nextPosition))
            this.IsFinished = true;

        return null;
    }

    #endregion

    #region Properties

    /// <summary>Whether every block up to the barrier has arrived</summary>
    public bool IsFinished { get; private set; }

    /// <summary>Credit to grant when the epoch is prepared</summary>
    public CreditUpdate InitialCredit => new CreditUpdate(this._totalGranted, this._totalConsumed);

    /// <summary>The sequence of the next block to admit: the first not received whole</summary>
    public WireU64 NextSequence => new WireU64(this._nextSequence);

    /// <summary>The cumulative credit granted so far</summary>
    public WireU64 TotalGranted => new WireU64(this._totalGranted);

    #endregion

    #region Nested types

    /// <summary>
    /// The end of stream: the sequence of the block after the last one and the position after the last unit
    /// </summary>
    /// <param name="Sequence">The sequence after the last block</param>
    /// <param name="Position">The position after the last unit</param>
    private readonly record struct EndBarrier(ulong Sequence, ulong Position)
    {
        /// <summary>
        /// Whether a block that ends at <paramref name="sequence"/> and <paramref name="position"/> stays within the
        /// barrier
        /// </summary>
        /// <param name="sequence">The sequence after the block</param>
        /// <param name="position">The position after the block</param>
        /// <returns>Whether the block is admissible</returns>
        public bool Admits(ulong sequence, ulong position)
        {
            // Every block advances both sequence and position, so reaching only one of them can never be repaired by a
            // later block
            return sequence <= this.Sequence
                   && position <= this.Position
                   && (sequence == this.Sequence) == (position == this.Position);
        }
    }

    #endregion
}

/// <summary>
/// A block that <see cref="FlowReceiver.Admit"/> accepted, to pass to <see cref="FlowReceiver.Commit"/>
/// </summary>
public readonly record struct Admission
{
    #region Constructor

    /// <summary>
    /// Records the state the block was admitted against and the block itself
    /// </summary>
    /// <param name="session">The session of the receiver</param>
    /// <param name="epoch">The epoch of the receiver</param>
    /// <param name="priorReceived">The bytes received before the block</param>
    /// <param name="sequence">The sequence of the block</param>
    /// <param name="position">The position of the block</param>
    /// <param name="dataLength">The bytes of audio data of the block</param>
    /// <param name="units">The units of the block</param>
    /// <param name="last">Whether the block is an Opus block that decodes to more units than it declares</param>
    internal Admission(SessionId session, ulong epoch, ulong priorReceived, ulong sequence, ulong position,
        ulong dataLength, ulong units, bool last)
    {
        this.Session = session;
        this.Epoch = epoch;
        this.PriorReceived = priorReceived;
        this.Sequence = sequence;
        this.Position = position;
        this.DataLength = dataLength;
        this.Units = units;
        this.Last = last;
    }

    #endregion

    #region Properties

    /// <summary>The session of the receiver</summary>
    internal SessionId Session { get; }

    /// <summary>The epoch of the receiver</summary>
    internal ulong Epoch { get; }

    /// <summary>The bytes received before the block</summary>
    internal ulong PriorReceived { get; }

    /// <summary>The sequence of the block</summary>
    internal ulong Sequence { get; }

    /// <summary>The position of the block</summary>
    internal ulong Position { get; }

    /// <summary>The bytes of audio data of the block</summary>
    internal ulong DataLength { get; }

    /// <summary>The units of the block</summary>
    internal ulong Units { get; }

    /// <summary>Whether the block is an Opus block that decodes to more units than it declares: the last of the epoch</summary>
    internal bool Last { get; }

    #endregion
}

/// <summary>
/// Cumulative counters to send in a <see cref="ControlMessage.Credit"/> message
/// </summary>
/// <param name="TotalGrantedBytes">Audio data bytes the sender may have sent in the epoch so far</param>
/// <param name="TotalConsumedBytes">Audio data bytes the player has consumed in the epoch so far</param>
public readonly record struct CreditUpdate(WireU64 TotalGrantedBytes, WireU64 TotalConsumedBytes);
