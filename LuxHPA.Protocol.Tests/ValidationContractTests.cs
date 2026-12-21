// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Flow;
using LuxHPA.Protocol.Framing;
using LuxHPA.Protocol.Json;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Text;
using System.Text.Json;

namespace LuxHPA.Protocol.Tests;

/// <summary>
/// Contract tests of the field constraints, the escaping and the value converters at their boundaries
/// </summary>
public sealed class ValidationContractTests
{
    #region Public methods

    /// <summary>
    /// A string escapes quote, backslash and the control characters below U+0020, and keeps every other character as
    /// raw UTF-8
    /// </summary>
    [Fact]
    public void WireStringEscapesExactlyTheControlCharacters()
    {
        ControlMessage.Reject reject = new ControlMessage.Reject
        {
            Code = RejectCode.ProtocolViolation,
            Message = "a\"b\\c\bd\te\nf\fg\rh\u0001i\u001fj\u007fk\u0080lé",
        };
        string body = Encoding.UTF8.GetString(WireContractTests.Encode(reject).AsSpan(ProtocolLimits.HeaderLength));

        Assert.Equal(
            "{\"type\":\"reject\",\"code\":\"protocol_violation\",\"message\":\"a\\\"b\\\\c\\bd\\te\\nf\\fg\\rh\\u0001i\\u001fj\u007fk\u0080lé\"}",
            body);
        Assert.Equal(reject, WireContractTests.DecodeControl(Encoding.UTF8.GetBytes(body)));
    }

    /// <summary>
    /// A session id reads only the 32 lower-case hex digits: the characters next to the digit ranges fail
    /// </summary>
    [Fact]
    public void HexIdReadsOnlyLowerCaseHexDigits()
    {
        ControlMessage.Heartbeat heartbeat = new ControlMessage.Heartbeat
        {
            Session = WireContractTests.Session(0x01),
            Nonce = 7,
        };
        string json = Encoding.UTF8.GetString(WireContractTests.Encode(heartbeat).AsSpan(ProtocolLimits.HeaderLength));
        string hex = "01010101010101010101010101010101";
        string allDigits = "0123456789abcdef0123456789abcdef";

        ControlMessage.Heartbeat decoded = Assert.IsType<ControlMessage.Heartbeat>(
            WireContractTests.DecodeControl(Encoding.UTF8.GetBytes(json.Replace(hex, allDigits))));
        Assert.Equal(allDigits, decoded.Session.ToString());
        foreach (string neighbour in new string[] { "/", ":", "`", "g", "A", "F" })
        {
            string invalid = json.Replace(hex, hex.Substring(0, 31) + neighbour);
            Assert.Equal(ProtocolError.InvalidControl, WireContractTests.DecodeControlError(Encoding.UTF8.GetBytes(invalid)));
        }

        Assert.Equal(ProtocolError.InvalidControl, WireContractTests.DecodeControlError(Encoding.UTF8.GetBytes(json.Replace(hex, hex.Substring(0, 31)))));
        Assert.Equal(ProtocolError.InvalidControl, WireContractTests.DecodeControlError(Encoding.UTF8.GetBytes(json.Replace(hex, hex + "0"))));
        Assert.Equal(ProtocolError.InvalidControl, WireContractTests.DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("\"" + hex + "\"", "1"))));
    }

    /// <summary>
    /// A decimal u64 reads up to the largest value, and fails above it, when empty and with a sign
    /// </summary>
    [Fact]
    public void WireU64ReadsTheWholeRangeOnly()
    {
        ControlMessage.Flush flush = new ControlMessage.Flush { Session = WireContractTests.Session(2), Epoch = 5 };
        string json = Encoding.UTF8.GetString(WireContractTests.Encode(flush).AsSpan(ProtocolLimits.HeaderLength));

        ControlMessage.Flush decoded = Assert.IsType<ControlMessage.Flush>(
            WireContractTests.DecodeControl(Encoding.UTF8.GetBytes(json.Replace("\"5\"", "\"18446744073709551615\""))));
        Assert.Equal(ulong.MaxValue, decoded.Epoch.Value);
        foreach (string invalid in new string[] { "\"18446744073709551616\"", "\"\"", "\"-1\"", "\"+1\"", "\" 1\"", "null" })
        {
            Assert.Equal(ProtocolError.InvalidControl, WireContractTests.DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("\"5\"", invalid))));
        }
    }

    /// <summary>
    /// A flow starts only with a valid format, a nonzero epoch, a nonzero credit and a payload limit of 1 byte to
    /// 256 KiB
    /// </summary>
    [Fact]
    public void FlowCreationChecksFormatEpochAndCapacity()
    {
        SessionId session = WireContractTests.Session(1);
        AudioFormat.Pcm invalidFormat = WireContractTests.Pcm32() with { SampleRateHz = 0 };

        Assert.Equal(FlowError.InvalidFormat, FlowReceiver.Create(session, 0, invalidFormat, 0, 0, 0, out FlowReceiver? receiver));
        Assert.Null(receiver);
        Assert.Equal(FlowError.InvalidEpoch, FlowReceiver.Create(session, 0, WireContractTests.Pcm32(), 0, 0, 0, out _));
        Assert.Equal(FlowError.InvalidCapacity, FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 1024, 0, 0, out _));
        Assert.Equal(FlowError.InvalidCapacity, FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 0, 8, 0, out _));
        Assert.Equal(FlowError.InvalidCapacity, FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 256 * 1024 + 1, 8, 0, out _));
        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 256 * 1024, 8, 0, out receiver));
        Assert.NotNull(receiver);
        Assert.Equal(new CreditUpdate(8, 0), receiver.InitialCredit);
        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 1, 1, 0, out _));
    }

    /// <summary>
    /// The end of stream refuses a barrier behind the stream or reaching only one of sequence and position, finishes at
    /// once on a barrier at the current point, and bounds the blocks admitted and committed after it
    /// </summary>
    [Fact]
    public void FlowEndBarrierBoundsTheBlocks()
    {
        SessionId session = WireContractTests.Session(3);
        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 1024, 64, 10, out FlowReceiver? flow));
        Assert.NotNull(flow);
        Assert.Null(flow.Admit(new AudioHeader(session, 1, 0, 10, 1), WireContractTests.Data(8), out Admission admission));
        Assert.Null(flow.Commit(admission));

        Assert.Equal(FlowError.WrongSequence, flow.End(0, 20));
        Assert.Equal(FlowError.WrongPosition, flow.End(3, 10));
        Assert.Equal(FlowError.ConflictingEnd, flow.End(1, 12));
        Assert.Equal(FlowError.ConflictingEnd, flow.End(2, 11));
        Assert.Null(flow.End(3, 13));
        Assert.Equal(FlowError.ConflictingEnd, flow.End(3, 14));
        Assert.Null(flow.End(3, 13));
        Assert.False(flow.IsFinished);

        Assert.Equal(FlowError.BeyondEnd, flow.Admit(new AudioHeader(session, 1, 1, 11, 2), WireContractTests.Data(16), out _));
        Assert.Null(flow.Admit(new AudioHeader(session, 1, 1, 11, 1), WireContractTests.Data(8), out admission));
        Assert.Null(flow.Commit(admission));
        Assert.Null(flow.Admit(new AudioHeader(session, 1, 2, 12, 1), WireContractTests.Data(8), out admission));
        Assert.Null(flow.Commit(admission));
        Assert.True(flow.IsFinished);
        Assert.Equal(new WireU64(3), flow.NextSequence);
        // A resumed session states its end again
        Assert.Null(flow.End(3, 13));
        Assert.Equal(FlowError.AlreadyFinished, flow.End(3, 14));
        Assert.Equal(FlowError.AlreadyFinished, flow.Commit(admission));
        Assert.Equal(FlowError.AlreadyFinished, flow.Admit(new AudioHeader(session, 1, 3, 13, 1), WireContractTests.Data(8), out _));

        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 1024, 64, 0, out FlowReceiver? immediate));
        Assert.NotNull(immediate);
        Assert.Null(immediate.End(0, 0));
        Assert.True(immediate.IsFinished);

        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 1024, 64, 0, out FlowReceiver? late));
        Assert.NotNull(late);
        Assert.Null(late.Admit(new AudioHeader(session, 1, 0, 0, 2), WireContractTests.Data(16), out admission));
        Assert.Null(late.End(1, 1));
        Assert.Equal(FlowError.BeyondEnd, late.Commit(admission));
        Assert.Null(late.Admit(new AudioHeader(session, 1, 0, 0, 1), WireContractTests.Data(8), out admission));
        Assert.Null(late.Commit(admission));
        Assert.True(late.IsFinished);
    }

    /// <summary>
    /// A block is refused for its session, its payload against the format and the limit, and the credit
    /// </summary>
    [Fact]
    public void FlowAdmissionChecksSessionPayloadAndCredit()
    {
        SessionId session = WireContractTests.Session(4);
        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Pcm32(), 16, 24, 0, out FlowReceiver? flow));
        Assert.NotNull(flow);

        Assert.Equal(FlowError.WrongSession, flow.Admit(new AudioHeader(WireContractTests.Session(5), 1, 0, 0, 1), WireContractTests.Data(8), out _));
        Assert.Equal(FlowError.WrongPosition, flow.Admit(new AudioHeader(session, 1, 0, 1, 1), WireContractTests.Data(8), out _));
        Assert.Equal(FlowError.InvalidPayload, flow.Admit(new AudioHeader(session, 1, 0, 0, 3), WireContractTests.Data(24), out _));
        Assert.Equal(FlowError.InvalidPayload, flow.Admit(new AudioHeader(session, 1, 0, 0, 2), WireContractTests.Data(12), out _));
        Assert.Null(flow.Admit(new AudioHeader(session, 1, 0, 0, 2), WireContractTests.Data(16), out Admission admission));
        Assert.Null(flow.Commit(admission));
        Assert.Equal(FlowError.CreditExceeded, flow.Admit(new AudioHeader(session, 1, 1, 2, 2), WireContractTests.Data(16), out _));
        Assert.Null(flow.Admit(new AudioHeader(session, 1, 1, 2, 1), WireContractTests.Data(8), out admission));
        Assert.Null(flow.Commit(admission));
        Assert.Equal(FlowError.StaleAdmission, flow.Commit(admission));
    }

    /// <summary>
    /// An Opus block is admitted for the structure of its packets and the units they decode to, with credit in bytes on
    /// the wire; it declares fewer units only as the last block, after which no block is admitted and the end of
    /// stream lands where it ended, whichever arrives first
    /// </summary>
    [Fact]
    public void OpusFlowChecksPacketsAndAdmitsOnlyAShortLastBlock()
    {
        SessionId session = WireContractTests.Session(8);
        ReadOnlySequence<byte> block = new ReadOnlySequence<byte>(WireContractTests.OpusData([0xF8, 0x01], [0xF8, 0x02]));
        ReadOnlySequence<byte> packet = new ReadOnlySequence<byte>(WireContractTests.OpusData([0xF8, 0x03]));
        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Opus(), 1024, 64, 0, out FlowReceiver? flow));
        Assert.NotNull(flow);

        Assert.Equal(FlowError.InvalidPayload, flow.Admit(new AudioHeader(session, 1, 0, 0, 1921), block, out _));
        Assert.Equal(FlowError.InvalidPayload, flow.Admit(new AudioHeader(session, 1, 0, 0, 1), new ReadOnlySequence<byte>(WireContractTests.OpusData([0xFB])), out _));
        Assert.Equal(FlowError.InvalidPayload, flow.Admit(new AudioHeader(session, 1, 0, 0, 1), WireContractTests.Data(3), out _));
        Assert.Null(flow.Admit(new AudioHeader(session, 1, 0, 0, 1920), block, out Admission admission));
        Assert.Null(flow.Commit(admission));
        Assert.Null(flow.Consume(8, out CreditUpdate update));
        Assert.Equal(new CreditUpdate(72, 8), update);

        Assert.Null(flow.Admit(new AudioHeader(session, 1, 1, 1920, 1000), block, out admission));
        Assert.Null(flow.End(2, 2920));
        Assert.Null(flow.Commit(admission));
        Assert.True(flow.IsFinished);

        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Opus(), 1024, 64, 0, out FlowReceiver? late));
        Assert.NotNull(late);
        Assert.Null(late.Admit(new AudioHeader(session, 1, 0, 0, 100), packet, out admission));
        Assert.Null(late.Commit(admission));
        Assert.False(late.IsFinished);
        Assert.Equal(FlowError.BeyondEnd, late.Admit(new AudioHeader(session, 1, 1, 100, 960), packet, out _));
        Assert.Equal(FlowError.ConflictingEnd, late.End(2, 1060));
        Assert.Null(late.End(1, 100));
        Assert.True(late.IsFinished);

        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Opus(), 1024, 64, 0, out FlowReceiver? early));
        Assert.NotNull(early);
        Assert.Null(early.End(2, 1920));
        Assert.Equal(FlowError.InvalidPayload, early.Admit(new AudioHeader(session, 1, 0, 0, 100), packet, out _));
        Assert.Null(early.Admit(new AudioHeader(session, 1, 0, 0, 960), packet, out admission));
        Assert.Null(early.Commit(admission));
        Assert.Null(early.Admit(new AudioHeader(session, 1, 1, 960, 960), packet, out admission));
        Assert.Null(early.Commit(admission));
        Assert.True(early.IsFinished);

        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Opus(), 1024, 64, 0, out FlowReceiver? landing));
        Assert.NotNull(landing);
        Assert.Null(landing.End(1, 100));
        Assert.Null(landing.Admit(new AudioHeader(session, 1, 0, 0, 100), packet, out admission));
        Assert.False(landing.IsFinished);
        Assert.Null(landing.Commit(admission));
        Assert.True(landing.IsFinished);

        Assert.Null(FlowReceiver.Create(session, 1, WireContractTests.Opus(), 1024, 64, 0, out FlowReceiver? crossed));
        Assert.NotNull(crossed);
        Assert.Null(crossed.Admit(new AudioHeader(session, 1, 0, 0, 100), packet, out admission));
        Assert.Null(crossed.End(2, 1060));
        Assert.Equal(FlowError.InvalidPayload, crossed.Commit(admission));
        Assert.Null(crossed.Admit(new AudioHeader(session, 1, 0, 0, 960), packet, out admission));
        Assert.Null(crossed.Commit(admission));
        Assert.False(crossed.IsFinished);
    }

    /// <summary>
    /// Capabilities hold 1 to 64 distinct valid formats and a payload limit of 1 byte to 256 KiB
    /// </summary>
    [Fact]
    public void CapabilitiesBoundTheFormatsAndThePayload()
    {
        List<AudioFormat> formats = new List<AudioFormat>();
        for (uint rate = 1; rate <= 65; rate++)
            formats.Add(WireContractTests.Pcm32() with { SampleRateHz = rate });

        Assert.Null(Capabilities(formats.GetRange(0, 64).ToArray(), 256 * 1024).Validate());
        Assert.Null(Capabilities(formats.GetRange(0, 1).ToArray(), 1).Validate());
        Assert.Equal(TypeError.InvalidCapabilities, Capabilities(formats.ToArray(), 1024).Validate());
        Assert.Equal(TypeError.InvalidCapabilities, Capabilities(new AudioFormat[0], 1024).Validate());
        Assert.Equal(TypeError.InvalidCapabilities, Capabilities(formats.GetRange(0, 1).ToArray(), 0).Validate());
        Assert.Equal(TypeError.InvalidCapabilities, Capabilities(formats.GetRange(0, 1).ToArray(), 256 * 1024 + 1).Validate());
        Assert.Equal(TypeError.InvalidCapabilities, Capabilities(new AudioFormat[] { formats[0], formats[1], formats[0] }, 1024).Validate());
        Assert.Equal(TypeError.InvalidCapabilities, Capabilities(new AudioFormat[] { formats[0], WireContractTests.Pcm32() with { Channels = 0 } }, 1024).Validate());
    }

    /// <summary>
    /// The gains of a volume lie in 0 to 65536
    /// </summary>
    [Fact]
    public void GainsLieWithinUnity()
    {
        Assert.Null(Applied(0, 65_536).Validate());
        Assert.Null(Applied(65_536, 0).Validate());
        Assert.Equal(TypeError.InvalidVolume, Applied(-1, 0).Validate());
        Assert.Equal(TypeError.InvalidVolume, Applied(0, -1).Validate());
        Assert.Equal(TypeError.InvalidVolume, Applied(65_537, 0).Validate());
        Assert.Equal(TypeError.InvalidVolume, Applied(0, 65_537).Validate());
        Assert.Equal(TypeError.InvalidEpoch, (Applied(-1, 0) with { Epoch = 0 }).Validate());
    }

    /// <summary>
    /// A control result carries the error exactly when rejected and the advanced units only when completed or
    /// superseded
    /// </summary>
    [Fact]
    public void ControlResultFieldsFollowThePhase()
    {
        foreach (ControlPhase phase in Enum.GetValues<ControlPhase>())
        {
            bool takesUnits = phase == ControlPhase.Completed || phase == ControlPhase.Superseded;
            bool takesError = phase == ControlPhase.Rejected;
            foreach (bool withUnits in new bool[] { false, true })
            {
                foreach (bool withError in new bool[] { false, true })
                {
                    ControlMessage.ControlResult result = new ControlMessage.ControlResult
                    {
                        Session = WireContractTests.Session(6),
                        Epoch = 1,
                        CommandId = 2,
                        Phase = phase,
                        Position = 3,
                        PositionQuality = PositionQuality.Estimated,
                        AdvancedUnits = withUnits ? 4 : null,
                        Error = withError ? ErrorCode.InvalidState : null,
                    };
                    bool valid = withError == takesError && (!withUnits || takesUnits);
                    Assert.Equal(valid ? null : TypeError.InvalidCommand, result.Validate());
                }
            }
        }

        ControlMessage.ControlResult applied = new ControlMessage.ControlResult
        {
            Session = WireContractTests.Session(6),
            Epoch = 1,
            CommandId = 2,
            Phase = ControlPhase.Applied,
            Position = 3,
            PositionQuality = PositionQuality.Estimated,
            AdvancedUnits = null,
            Error = null,
        };
        Assert.Equal(TypeError.InvalidEpoch, (applied with { Epoch = 0, CommandId = 0 }).Validate());
        Assert.Equal(TypeError.InvalidCommand, (applied with { CommandId = 0 }).Validate());
    }

    /// <summary>
    /// An integer PCM sample fills a slot of 16, 24 or 32 bits with 16 bits or more; a float sample fills a slot of 32
    /// or 64 bits
    /// </summary>
    [Fact]
    public void PcmSlotsAndValidBitsCombine()
    {
        foreach (ushort slot in new ushort[] { 8, 16, 20, 24, 32, 64 })
        {
            for (ushort valid = 0; valid <= 64; valid++)
            {
                AudioFormat.Pcm integer = WireContractTests.Pcm32() with { SlotBits = slot, ValidBits = valid };
                bool integerValid = (slot == 16 || slot == 24 || slot == 32) && valid >= 16 && valid <= slot;
                Assert.Equal(integerValid ? null : TypeError.InvalidFormat, integer.Validate());

                AudioFormat.Pcm floating = integer with { SampleType = PcmSampleType.Float };
                bool floatValid = (slot == 32 || slot == 64) && valid == slot;
                Assert.Equal(floatValid ? null : TypeError.InvalidFormat, floating.Validate());
            }
        }

        Assert.Equal(TypeError.InvalidFormat, (WireContractTests.Pcm32() with { SampleType = (PcmSampleType)7 }).Validate());
        Assert.Equal(24, (WireContractTests.Pcm32() with { ValidBits = 17, SlotBits = 24 }).WireBits());
    }

    /// <summary>
    /// The output backend travels as its name or as a map of its name, and the external output as a map of its fields
    /// </summary>
    [Fact]
    public void OutputBackendReadsItsNameAndMapForms()
    {
        Assert.Equal(OutputBackendKind.Alsa, ReadBackend("\"alsa\"").Kind);
        Assert.Equal(OutputBackendKind.Oss, ReadBackend("\"oss\"").Kind);
        Assert.Equal(OutputBackendKind.CoreAudio, ReadBackend("\"coreaudio\"").Kind);
        Assert.Equal(OutputBackendKind.Wasapi, ReadBackend("\"wasapi\"").Kind);
        Assert.Equal(OutputBackendKind.Asio, ReadBackend("\"asio\"").Kind);
        Assert.Equal(OutputBackendKind.Stdout, ReadBackend("\"stdout\"").Kind);
        Assert.Equal(OutputBackendKind.Wasapi, ReadBackend("{\"wasapi\":null}").Kind);
        OutputBackend external = ReadBackend("{\"external\":{\"provider\":\"app\"}}");
        Assert.Equal(OutputBackend.External("app"), external);
        Assert.Equal("app", external.Provider);

        string[] invalid =
        {
            "\"external\"",
            "\"pulse\"",
            "\"Alsa\"",
            "1",
            "null",
            "{}",
            "{\"alsa\":1}",
            "{\"alsa\":null,\"oss\":null}",
            "{\"external\":null}",
            "{\"external\":\"app\"}",
            "{\"external\":{}}",
            "{\"external\":{\"name\":\"app\"}}",
            "{\"external\":{\"provider\":1}}",
            "{\"external\":{\"provider\":\"a\",\"provider\":\"b\"}}",
            "{\"pulse\":null}",
        };
        foreach (string json in invalid)
            Assert.Throws<JsonException>(() => ReadBackend(json));

        Assert.Equal("\"coreaudio\"", WriteBackend(OutputBackend.CoreAudio));
        Assert.Equal("{\"external\":{\"provider\":\"app\"}}", WriteBackend(external));
    }

    /// <summary>
    /// The enum names are the snake_case of the member names, and only those names read
    /// </summary>
    [Fact]
    public void EnumNamesAreSnakeCase()
    {
        Assert.Equal(
            new string[] { "s16_le", "s16_be", "s24_packed_le", "s24_packed_be", "s24_in32_le", "s32_le", "s32_be", "f32_le" },
            EnumNames<DeviceSample>());
        Assert.Equal(new string[] { "u8", "u16_le", "u16_be", "u32_le", "u32_be" }, EnumNames<DsdWord>());
        Assert.Equal(new string[] { "native8", "native16", "native32", "dop" }, EnumNames<DsdTransport>());
        Assert.Equal(
            new string[] { "invalid_player_id", "duplicate_player_id", "identity_collision", "invalid_capabilities", "invalid_audio_token", "handshake_timeout", "server_busy", "protocol_violation", "protocol_version_mismatch" },
            EnumNames<RejectCode>());
        Assert.Equal(new string[] { "msb_first", "lsb_first" }, EnumNames<DsdBitOrder>());

        JsonSerializerOptions options = new JsonSerializerOptions();
        options.Converters.Add(new SnakeCaseEnumConverter<DeviceSample>());
        Assert.Equal(DeviceSample.S24In32Le, JsonSerializer.Deserialize<DeviceSample>("\"s24_in32_le\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DeviceSample>("\"S24In32Le\"", options));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DeviceSample>("4", options));
    }

    /// <summary>
    /// The audio metadata holds session, epoch, sequence, position and units at their big-endian offsets
    /// </summary>
    [Fact]
    public void AudioMetadataLaysOutItsFields()
    {
        AudioHeader header = new AudioHeader(WireContractTests.Session(0x11), 0x0102030405060708, 0x1112131415161718, 0x2122232425262728, 0x31323334);
        byte[] data = new byte[] { 9, 8, 7 };
        ArrayBufferWriter<byte> frame = new ArrayBufferWriter<byte>();
        FrameWriter.WriteAudio(header, data, frame);
        byte[] bytes = frame.WrittenSpan.ToArray();

        Assert.Equal(ProtocolLimits.HeaderLength + ProtocolLimits.AudioMetadataLength + data.Length, bytes.Length);
        Assert.Equal(new byte[] { 0x4c, 0x55, 0x58, 0x48, 0, 2, 0, 0, 0, 47 }, bytes.AsSpan(0, ProtocolLimits.HeaderLength).ToArray());
        Assert.Equal(Enumerable.Repeat((byte)0x11, 16).ToArray(), bytes.AsSpan(10, 16).ToArray());
        Assert.Equal(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }, bytes.AsSpan(26, 8).ToArray());
        Assert.Equal(new byte[] { 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17, 0x18 }, bytes.AsSpan(34, 8).ToArray());
        Assert.Equal(new byte[] { 0x21, 0x22, 0x23, 0x24, 0x25, 0x26, 0x27, 0x28 }, bytes.AsSpan(42, 8).ToArray());
        Assert.Equal(new byte[] { 0x31, 0x32, 0x33, 0x34 }, bytes.AsSpan(50, 4).ToArray());
        Assert.Equal(data, bytes.AsSpan(54).ToArray());

        DecodedFrame? decoded = FrameReader.Decode(new ReadOnlySequence<byte>(bytes), out SequencePosition end);
        Assert.NotNull(decoded);
        Assert.Equal(header, decoded.Value.AudioHeader);
        Assert.Equal(data, decoded.Value.AudioData.ToArray());
        Assert.Equal(bytes.Length, new ReadOnlySequence<byte>(bytes).Slice(0, end).Length);
    }

    /// <summary>
    /// Player information bounds its strings, rates, ranges and entries
    /// </summary>
    [Fact]
    public void PlayerInfoBoundsItsFields()
    {
        PlayerInfo info = WireContractTests.Info();
        DeviceCapabilities capabilities = info.Device!.Capabilities!;
        PcmSupport pcm = capabilities.Pcm[0];

        Assert.Null(info.Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Version = info.Version with { Version = "" } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Platform = info.Platform with { Os = new string('a', 257) } }).Validate());
        Assert.Null((info with { Platform = info.Platform with { Os = new string('a', 256) } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Platform = info.Platform with { HostName = "a\u0085b" } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Device = info.Device! with { Name = "a\u007fb" } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Device = info.Device! with { Backend = OutputBackend.External("") } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Options = info.Options! with { RatesHz = [] } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Options = info.Options! with { RatesHz = [44_100, 0] } }).Validate());
        Assert.Null((info with { Options = info.Options! with { RatesHz = [44_100] } }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, (info with { Device = info.Device! with { Applied = info.Device!.Applied! with { SampleRateHz = 0 } } }).Validate());

        PcmSupport inverted = pcm with { Range = new RateRange { MinHz = 2, MaxHz = 1 } };
        PcmSupport zeroMinimum = pcm with { Range = new RateRange { MinHz = 0, MaxHz = 1 } };
        Assert.Equal(TypeError.InvalidPlayerInfo, WithCapabilities(info, capabilities with { Pcm = [inverted] }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, WithCapabilities(info, capabilities with { Pcm = [zeroMinimum] }).Validate());
        Assert.Null(WithCapabilities(info, capabilities with { Pcm = [pcm with { Range = null }] }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, WithCapabilities(info, capabilities with { Dop = [capabilities.Dop[0] with { BitRatesHz = [0] }] }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, WithCapabilities(info, capabilities with { NativeDsd = [capabilities.NativeDsd[0] with { BitRatesHz = [0] }] }).Validate());

        uint[] manyRates = Enumerable.Range(1, 65).Select(rate => (uint)rate).ToArray();
        Assert.Equal(TypeError.InvalidPlayerInfo, WithCapabilities(info, capabilities with { Pcm = [pcm with { RatesHz = ValueList.Create<uint>(manyRates) }] }).Validate());
        Assert.Null(WithCapabilities(info, capabilities with { Pcm = [pcm with { RatesHz = ValueList.Create<uint>(manyRates.AsSpan(0, 64)) }] }).Validate());

        PcmSupport[] entries = Enumerable.Repeat(pcm, 62).ToArray();
        Assert.Null(WithCapabilities(info, capabilities with { Pcm = ValueList.Create<PcmSupport>(entries) }).Validate());
        Assert.Equal(TypeError.InvalidPlayerInfo, WithCapabilities(info, capabilities with { Pcm = ValueList.Create<PcmSupport>(entries.Append(pcm).ToArray()) }).Validate());
    }

    /// <summary>
    /// The opened output declares nonzero rates: a PCM rate and a known device rate, or a DSD bit rate
    /// </summary>
    [Fact]
    public void OutputDeviceDeclaresNonzeroRates()
    {
        OutputDevice output = new OutputDevice
        {
            Format = new DeviceFormat.Pcm { SampleRateHz = 48_000, Sample = DeviceSample.S32Le, DeviceRateHz = 96_000 },
            Access = null,
            Volume = VolumeControl.Software,
            DelayUs = null,
        };
        DeviceFormat.Pcm pcm = (DeviceFormat.Pcm)output.Format;

        Assert.Null(output.Validate());
        Assert.Null((output with { Format = pcm with { DeviceRateHz = null } }).Validate());
        Assert.Equal(TypeError.InvalidFormat, (output with { Format = pcm with { DeviceRateHz = 0 } }).Validate());
        Assert.Equal(TypeError.InvalidFormat, (output with { Format = pcm with { SampleRateHz = 0 } }).Validate());
        Assert.Null((output with { Format = new DeviceFormat.Dsd { Transport = DsdTransport.Native32, BitRateHz = 1 } }).Validate());
        Assert.Equal(TypeError.InvalidFormat, (output with { Format = new DeviceFormat.Dsd { Transport = DsdTransport.Native32, BitRateHz = 0 } }).Validate());
    }

    /// <summary>
    /// The start options write the device buffer and period as a map of their unit, or null
    /// </summary>
    [Fact]
    public void StartOptionsWriteTheDeviceRequests()
    {
        PlayerInfo info = WireContractTests.Info();
        string prefix = "{\"dsd\":null,\"rates_hz\":null,\"pcm_sample\":null,\"access\":\"exclusive\",\"volume\":\"fixed\",\"follows_server\":true,\"mixer\":null,\"output_buffer_bytes\":3538944,";
        string suffix = ",\"io\":\"auto\",\"realtime_priority\":45,\"rate_change_delay_ms\":0,\"dsd_switch_delay_ms\":0}";

        Assert.Equal(prefix + "\"device_buffer\":{\"milliseconds\":40},\"device_period\":{\"count\":4}" + suffix, OptionsJson(info));
        PlayerInfo absent = info with { Options = info.Options! with { DeviceBuffer = null, DevicePeriod = null } };
        Assert.Equal(prefix + "\"device_buffer\":null,\"device_period\":null" + suffix, OptionsJson(absent));
        PlayerInfo frames = info with
        {
            Options = info.Options! with
            {
                DeviceBuffer = new BufferRequest(BufferRequestUnit.Frames, 1_764),
                DevicePeriod = new PeriodRequest(PeriodRequestUnit.Frames, 441),
            },
        };
        Assert.Equal(prefix + "\"device_buffer\":{\"frames\":1764},\"device_period\":{\"frames\":441}" + suffix, OptionsJson(frames));
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The JSON of the start options of a handshake with this player information, as it travels
    /// </summary>
    /// <param name="info">The player information</param>
    /// <returns>The JSON of the options</returns>
    private static string OptionsJson(PlayerInfo info)
    {
        ControlMessage.Hello hello = WireContractTests.Hello("options") with { Info = info };
        byte[] frame = WireContractTests.Encode(hello);
        Assert.Equal(hello, WireContractTests.DecodeControl(frame.AsSpan(ProtocolLimits.HeaderLength).ToArray()));
        using (JsonDocument json = JsonDocument.Parse(frame.AsMemory(ProtocolLimits.HeaderLength)))
            return json.RootElement.GetProperty("info").GetProperty("options").GetRawText();
    }

    /// <summary>
    /// Capabilities of these formats and this payload limit
    /// </summary>
    /// <param name="formats">The formats</param>
    /// <param name="maxAudioPayload">The payload limit</param>
    /// <returns>The capabilities</returns>
    private static Capabilities Capabilities(AudioFormat[] formats, uint maxAudioPayload)
    {
        return new Capabilities { Formats = ValueList.Create<AudioFormat>(formats), MaxAudioPayload = maxAudioPayload };
    }

    /// <summary>
    /// An applied volume of these gains
    /// </summary>
    /// <param name="left">The left gain</param>
    /// <param name="right">The right gain</param>
    /// <returns>The message</returns>
    private static ControlMessage.VolumeApplied Applied(int left, int right)
    {
        return new ControlMessage.VolumeApplied
        {
            Session = WireContractTests.Session(7),
            Epoch = 3,
            LeftGainQ16_16 = left,
            RightGainQ16_16 = right,
            Device = null,
            PlayerSilence = false,
        };
    }

    /// <summary>
    /// The player information with these device capabilities
    /// </summary>
    /// <param name="info">The player information</param>
    /// <param name="capabilities">The device capabilities</param>
    /// <returns>The player information</returns>
    private static PlayerInfo WithCapabilities(PlayerInfo info, DeviceCapabilities capabilities)
    {
        return info with { Device = info.Device! with { Capabilities = capabilities } };
    }

    /// <summary>
    /// Reads an output backend with its converter
    /// </summary>
    /// <param name="json">The JSON of the backend</param>
    /// <returns>The backend</returns>
    private static OutputBackend ReadBackend(string json)
    {
        Utf8JsonReader reader = new Utf8JsonReader(Encoding.UTF8.GetBytes(json));
        reader.Read();
        OutputBackend backend = new OutputBackend.Converter().Read(ref reader, typeof(OutputBackend), new JsonSerializerOptions());
        if (reader.Read())
            throw new JsonException("trailing tokens");
        return backend;
    }

    /// <summary>
    /// Writes an output backend with its converter
    /// </summary>
    /// <param name="backend">The backend</param>
    /// <returns>The JSON</returns>
    private static string WriteBackend(OutputBackend backend)
    {
        ArrayBufferWriter<byte> buffer = new ArrayBufferWriter<byte>();
        using (Utf8JsonWriter writer = new Utf8JsonWriter(buffer))
            new OutputBackend.Converter().Write(writer, backend, new JsonSerializerOptions());
        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary>
    /// The JSON names of every member of an enum, in declaration order
    /// </summary>
    /// <typeparam name="T">The enum type</typeparam>
    /// <returns>The names</returns>
    private static string[] EnumNames<T>() where T : struct, Enum
    {
        T[] values = Enum.GetValues<T>();
        string[] names = new string[values.Length];
        SnakeCaseEnumConverter<T> converter = new SnakeCaseEnumConverter<T>();
        for (int index = 0; index < values.Length; index++)
        {
            ArrayBufferWriter<byte> buffer = new ArrayBufferWriter<byte>();
            using (Utf8JsonWriter writer = new Utf8JsonWriter(buffer))
                converter.Write(writer, values[index], new JsonSerializerOptions());
            names[index] = JsonSerializer.Deserialize<string>(buffer.WrittenSpan)!;
        }

        return names;
    }

    #endregion
}
