// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Discovery;
using LuxHPA.Protocol.Flow;
using LuxHPA.Protocol.Framing;
using LuxHPA.Protocol.Identity;
using LuxHPA.Protocol.Json;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Buffers.Binary;
using System.IO.Pipelines;
using System.Text;
using System.Text.Json;

namespace LuxHPA.Protocol.Tests;

/// <summary>
/// Contract tests of the wire format: framing, JSON of the control messages, identity and flow
/// </summary>
public sealed class WireContractTests
{
    #region Public methods

    /// <summary>
    /// A frame decodes whatever the split of its bytes, and frames joined in one write decode in order
    /// </summary>
    [Fact]
    public async Task FramingHandlesEverySplitAndCoalescedSuffix()
    {
        byte[] encoded = Encode(Hello("living-room"));
        for (int split = 0; split <= encoded.Length; split++)
        {
            Pipe pipe = NewPipe();
            FrameReader reader = new FrameReader(pipe.Reader);
            await pipe.Writer.WriteAsync(encoded.AsMemory(0, split));
            ValueTask<DecodedFrame?> pending = reader.ReadAsync();
            if (split < encoded.Length)
            {
                Assert.False(pending.IsCompleted, $"split {split} unexpectedly completed");
                await pipe.Writer.WriteAsync(encoded.AsMemory(split));
            }

            await pipe.Writer.CompleteAsync();
            Assert.IsType<ControlMessage.Hello>((await pending)?.Control);
            Assert.Null(await reader.ReadAsync());
            FrameReader segmented = new FrameReader(PipeReader.Create(SplitAt(encoded, split)));
            Assert.IsType<ControlMessage.Hello>((await segmented.ReadAsync())?.Control);
        }

        byte[] samples = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] audio = EncodeAudio(new AudioHeader(Session(8), 3, 0, 0, 1), samples);
        for (int split = 0; split <= audio.Length; split++)
        {
            Pipe pipe = NewPipe();
            FrameReader reader = new FrameReader(pipe.Reader);
            await pipe.Writer.WriteAsync(audio.AsMemory(0, split));
            ValueTask<DecodedFrame?> pending = reader.ReadAsync();
            if (split < audio.Length)
            {
                Assert.False(pending.IsCompleted);
                await pipe.Writer.WriteAsync(audio.AsMemory(split));
            }

            DecodedFrame? frame = await pending;
            Assert.Equal(FrameKind.Audio, frame?.Kind);
            Assert.Equal(samples, frame?.AudioData.ToArray());
            frame = await new FrameReader(PipeReader.Create(SplitAt(audio, split))).ReadAsync();
            Assert.Equal(samples, frame?.AudioData.ToArray());
        }

        byte[] second = Encode(new ControlMessage.Heartbeat { Session = Session(1), Nonce = 7 });
        Pipe joined = NewPipe();
        FrameReader joinedReader = new FrameReader(joined.Reader);
        await joined.Writer.WriteAsync(encoded.Concat(second).ToArray());
        await joined.Writer.CompleteAsync();
        Assert.IsType<ControlMessage.Hello>((await joinedReader.ReadAsync())?.Control);
        Assert.IsType<ControlMessage.Heartbeat>((await joinedReader.ReadAsync())?.Control);
        Assert.Null(await joinedReader.ReadAsync());
    }

    /// <summary>
    /// A read without waiting returns only complete frames, and a frame cut by the end of the connection stays latched
    /// </summary>
    [Fact]
    public async Task TryReadTakesOnlyCompleteFrames()
    {
        byte[] samples = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] audio = EncodeAudio(new AudioHeader(Session(8), 3, 0, 0, 1), samples);
        byte[] heartbeat = Encode(new ControlMessage.Heartbeat { Session = Session(1), Nonce = 7 });
        byte[] joined = audio.Concat(heartbeat).ToArray();
        for (int split = 0; split <= joined.Length; split++)
        {
            Pipe pipe = NewPipe();
            FrameReader reader = new FrameReader(pipe.Reader);
            await pipe.Writer.WriteAsync(joined.AsMemory(0, split));
            List<DecodedFrame> frames = new List<DecodedFrame>();
            while (reader.TryRead(out DecodedFrame? early))
                frames.Add(early!.Value);

            await pipe.Writer.WriteAsync(joined.AsMemory(split));
            await pipe.Writer.CompleteAsync();
            while (reader.TryRead(out DecodedFrame? late) && late.HasValue)
                frames.Add(late.Value);

            Assert.Equal(2, frames.Count);
            Assert.Equal(FrameKind.Audio, frames[0].Kind);
            Assert.IsType<ControlMessage.Heartbeat>(frames[1].Control);
            Assert.True(reader.TryRead(out DecodedFrame? ended));
            Assert.Null(ended);
        }

        Pipe truncated = NewPipe();
        FrameReader truncatedReader = new FrameReader(truncated.Reader);
        await truncated.Writer.WriteAsync(audio.AsMemory(0, audio.Length - 1));
        Assert.False(truncatedReader.TryRead(out _));
        await truncated.Writer.CompleteAsync();
        Assert.Equal(ProtocolError.Truncated, Assert.Throws<ProtocolException>(() => truncatedReader.TryRead(out _)).Error);
        Assert.Equal(ProtocolError.Truncated, Assert.Throws<ProtocolException>(() => truncatedReader.TryRead(out _)).Error);
    }

    /// <summary>
    /// A broken header fails with its error, and every later read throws it again
    /// </summary>
    [Fact]
    public async Task MalformedHeadersStayLatched()
    {
        MalformedHeader[] cases =
        [
            new MalformedHeader("XXXX"u8.ToArray(), ProtocolError.BadMagic, 0),
            new MalformedHeader([.."LUXH"u8, 0, 9], ProtocolError.UnknownKind, 9),
            new MalformedHeader(Header(FrameKind.Control, ProtocolLimits.MaxControlBody + 1), ProtocolError.FrameTooLarge, 0),
        ];
        foreach (MalformedHeader malformed in cases)
        {
            Pipe pipe = NewPipe();
            FrameReader reader = new FrameReader(pipe.Reader);
            byte[] input = new byte[ProtocolLimits.HeaderLength];
            malformed.Prefix.CopyTo(input, 0);
            await pipe.Writer.WriteAsync(input);
            ProtocolException error = await Assert.ThrowsAsync<ProtocolException>(async () => await reader.ReadAsync());
            Assert.Equal(malformed.Expected, error.Error);
            Assert.Equal(malformed.Kind, error.UnknownKind);
            await pipe.Writer.WriteAsync(new byte[] { 0 });
            Assert.Equal(malformed.Expected, await ReadError(reader));

            Pipe empty = NewPipe();
            ValueTask<DecodedFrame?> pending = new FrameReader(empty.Reader).ReadAsync();
            Assert.False(pending.IsCompleted);
            await empty.Writer.CompleteAsync();
            Assert.Null(await pending);
        }
    }

    /// <summary>
    /// Lengths out of bounds, a connection cut within a frame and invalid bodies fail with their own error
    /// </summary>
    [Fact]
    public async Task MalformedLengthsEofAndInvalidBodiesAreCausal()
    {
        Pipe shortAudio = NewPipe();
        await shortAudio.Writer.WriteAsync(Header(FrameKind.Audio, 43));
        Assert.Equal(ProtocolError.InvalidLength, await ReadError(new FrameReader(shortAudio.Reader)));

        Pipe oversizedAudio = NewPipe();
        await oversizedAudio.Writer.WriteAsync(Header(FrameKind.Audio, ProtocolLimits.MaxAudioBody + 1));
        Assert.Equal(ProtocolError.FrameTooLarge, await ReadError(new FrameReader(oversizedAudio.Reader)));

        byte[] encoded = Encode(Hello("eof"));
        Pipe truncated = NewPipe();
        FrameReader truncatedReader = new FrameReader(truncated.Reader);
        await truncated.Writer.WriteAsync(encoded.AsMemory(0, encoded.Length - 1));
        await truncated.Writer.CompleteAsync();
        Assert.Equal(ProtocolError.Truncated, await ReadError(truncatedReader));
        Assert.Equal(ProtocolError.Truncated, await ReadError(truncatedReader));
        Assert.NotNull(FrameReader.Decode(new ReadOnlySequence<byte>(encoded), out _));

        Pipe invalid = NewPipe();
        FrameReader invalidReader = new FrameReader(invalid.Reader);
        await invalid.Writer.WriteAsync(Header(FrameKind.Control, 2).Concat("{}"u8.ToArray()).ToArray());
        Assert.Equal(ProtocolError.InvalidControl, await ReadError(invalidReader));
        Assert.Equal(ProtocolError.InvalidControl, await ReadError(invalidReader));
        Assert.NotNull(FrameReader.Decode(new ReadOnlySequence<byte>(encoded), out _));

        ReadOnlySequence<byte> invalidAudio = new ReadOnlySequence<byte>(new byte[ProtocolLimits.AudioMetadataLength]);
        Assert.Equal(ProtocolError.InvalidAudio,
            Assert.Throws<ProtocolException>(() => FrameReader.DecodeAudio(invalidAudio)).Error);
    }

    /// <summary>
    /// 64-bit fields travel as canonical decimal strings and ids as lower-case hex, and other spellings fail
    /// </summary>
    [Fact]
    public void ScalarJsonIsCanonicalAndHexIsLowercaseExact()
    {
        ControlMessage.EndOfStream message = new ControlMessage.EndOfStream
        {
            Session = Session(0xab),
            Epoch = ulong.MaxValue,
            NextSequence = 0,
            EndPosition = 42,
        };
        byte[] bytes = Encode(message);
        string json = Encoding.UTF8.GetString(bytes.AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains("\"epoch\":\"18446744073709551615\"", json);
        Assert.Contains("\"next_sequence\":\"0\"", json);
        Assert.Contains("\"end_position\":\"42\"", json);
        Assert.Contains("abababababababababababababababab", json);
        DecodeControl(bytes.AsSpan(ProtocolLimits.HeaderLength));

        ControlMessage.Welcome welcome = new ControlMessage.Welcome
        {
            Session = Session(0xab),
            AudioToken = Token(0xcd),
            HeartbeatIntervalMs = 2_000,
            TimeoutMs = 10_000,
            ProtocolVersion = ProtocolVersion.Current,
            ResumeToken = new ResumeToken(Enumerable.Repeat((byte)0xef, 16).ToArray()),
            GraceMs = 60_000,
            Resumed = false,
        };
        string welcomeJson = Encoding.UTF8.GetString(Encode(welcome).AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains("\"session\":\"abababababababababababababababab\"", welcomeJson);
        Assert.Contains("\"audio_token\":\"cdcdcdcdcdcdcdcdcdcdcdcdcdcdcdcd\"", welcomeJson);

        Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("\"42\"", "42"))));
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("\"42\"", "\"042\""))));
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(json.Replace(
                "abababababababababababababababab", "ABABABABABABABABABABABABABABABAB"))));
    }

    /// <summary>
    /// The handshake carries the protocol version of both sides as <c>protocol_version</c>, required in both messages
    /// </summary>
    [Fact]
    public void HandshakeCarriesProtocolVersion()
    {
        ControlMessage.Hello hello = Hello("versioned");
        string helloJson = Encoding.UTF8.GetString(Encode(hello).AsSpan(ProtocolLimits.HeaderLength));
        Assert.EndsWith($",\"protocol_version\":{ProtocolVersion.Current},\"resume\":null}}", helloJson);
        Assert.Equal<ControlMessage>(hello, DecodeControl(Encoding.UTF8.GetBytes(helloJson)));
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(helloJson.Replace($",\"protocol_version\":{ProtocolVersion.Current}", string.Empty))));

        ControlMessage.Welcome welcome = new ControlMessage.Welcome
        {
            Session = Session(1),
            AudioToken = Token(2),
            HeartbeatIntervalMs = 2_000,
            TimeoutMs = 10_000,
            ProtocolVersion = 7,
            ResumeToken = new ResumeToken(Enumerable.Repeat((byte)3, 16).ToArray()),
            GraceMs = 60_000,
            Resumed = false,
        };
        string welcomeJson = Encoding.UTF8.GetString(Encode(welcome).AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains(",\"protocol_version\":7,", welcomeJson);
        Assert.Equal<ControlMessage>(welcome, DecodeControl(Encoding.UTF8.GetBytes(welcomeJson)));
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(welcomeJson.Replace(",\"protocol_version\":7", string.Empty))));
        Assert.DoesNotContain("audio_port", welcomeJson);
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(welcomeJson.Replace(",\"protocol_version\":7", ",\"audio_port\":8792,\"protocol_version\":7"))));
    }

    /// <summary>
    /// The <c>welcome</c> gives the resume token and the grace, and a <c>hello</c> presents them back with what the
    /// player holds of its open epoch. The token is 16 bytes in canonical unpadded base64url, the grace is above zero, and
    /// a resume without an epoch carries no figures of one
    /// </summary>
    [Fact]
    public void HandshakeResumesASession()
    {
        ResumeToken token = new ResumeToken(Enumerable.Range(0, 16).Select(value => (byte)(value * 17)).ToArray());
        ControlMessage.Welcome welcome = new ControlMessage.Welcome
        {
            Session = Session(1),
            AudioToken = Token(2),
            HeartbeatIntervalMs = 2_000,
            TimeoutMs = 10_000,
            ProtocolVersion = ProtocolVersion.Current,
            ResumeToken = token,
            GraceMs = 60_000,
            Resumed = true,
        };
        string welcomeJson = Encoding.UTF8.GetString(Encode(welcome).AsSpan(ProtocolLimits.HeaderLength));
        Assert.EndsWith(",\"resume_token\":\"ABEiM0RVZneImaq7zN3u_w\",\"grace_ms\":60000,\"resumed\":true}", welcomeJson);
        Assert.Equal("ABEiM0RVZneImaq7zN3u_w", token.ToString());
        Assert.Equal<ControlMessage>(welcome, DecodeControl(Encoding.UTF8.GetBytes(welcomeJson)));
        Assert.Equal(ProtocolError.InvalidMessage, DecodeControlError(Encoding.UTF8.GetBytes(welcomeJson.Replace("60000", "0"))));
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(welcomeJson.Replace(",\"resumed\":true", string.Empty))));

        ControlMessage.Hello hello = Hello("resuming") with
        {
            Resume = new SessionResume { Token = token, Epoch = 7, NextSequence = 12, TotalGrantedBytes = 4_194_304 },
        };
        string helloJson = Encoding.UTF8.GetString(Encode(hello).AsSpan(ProtocolLimits.HeaderLength));
        Assert.EndsWith(
            ",\"resume\":{\"token\":\"ABEiM0RVZneImaq7zN3u_w\",\"epoch\":\"7\",\"next_sequence\":\"12\",\"total_granted_bytes\":\"4194304\"}}",
            helloJson);
        Assert.Equal<ControlMessage>(hello, DecodeControl(Encoding.UTF8.GetBytes(helloJson)));
        // The last character of 16 bytes carries two unused bits: only the spelling with them zero is read
        Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(helloJson.Replace("u_w\"", "u_x\""))));
        Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(helloJson.Replace("u_w\"", "u_w=\""))));
        Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(helloJson.Replace("u_w\"", "u/w\""))));

        ControlMessage.Hello idle = hello with
        {
            Resume = new SessionResume { Token = token, Epoch = null, NextSequence = 0, TotalGrantedBytes = 0 },
        };
        string idleJson = Encoding.UTF8.GetString(Encode(idle).AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains("\"epoch\":null", idleJson);
        Assert.Equal<ControlMessage>(idle, DecodeControl(Encoding.UTF8.GetBytes(idleJson)));
        Assert.Equal(ProtocolError.InvalidMessage,
            DecodeControlError(Encoding.UTF8.GetBytes(idleJson.Replace("\"next_sequence\":\"0\"", "\"next_sequence\":\"1\""))));
    }

    /// <summary>
    /// The protocol is version 3, and the two connections of a player have fixed paths on the HTTP port
    /// </summary>
    [Fact]
    public void VersionThreeNamesThePlayerPaths()
    {
        Assert.Equal(3u, ProtocolVersion.Current);
        Assert.Equal("/player/control", PlayerPaths.Control);
        Assert.Equal("/player/audio", PlayerPaths.Audio);
    }

    /// <summary>
    /// Opus travels with its tag at 48 kHz in two channels, and <c>prepare</c> carries the codec delay exactly with Opus
    /// </summary>
    [Fact]
    public void OpusFormatAndCodecDelayTravelInPrepare()
    {
        Assert.Null(Opus().Validate());
        Assert.Equal(TypeError.InvalidFormat, (Opus() with { SampleRateHz = 44_100 }).Validate());
        Assert.Equal(TypeError.InvalidFormat, (Opus() with { Channels = 1 }).Validate());
        Assert.Equal(TypeError.InvalidFormat, Opus().DataLengthForUnits(960, out _));

        ControlMessage.Prepare opus = new ControlMessage.Prepare
        {
            Session = Session(1),
            Epoch = 2,
            Format = Opus(),
            StartPosition = 0,
            LatencyUnits = 0,
            Processing = 5,
            CodecDelayUnits = 312,
        };
        string json = Encoding.UTF8.GetString(Encode(opus).AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains("\"format\":{\"format\":\"opus\",\"sample_rate_hz\":48000,\"channels\":2}", json);
        Assert.EndsWith(",\"processing\":\"5\",\"codec_delay_units\":312}", json);
        Assert.Equal<ControlMessage>(opus, DecodeControl(Encoding.UTF8.GetBytes(json)));
        Assert.Equal(ProtocolError.InvalidMessage, DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("312", "null"))));
        Assert.Equal(ProtocolError.InvalidMessage, DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("48000", "44100"))));
        Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("\"channels\":2}", "\"channels\":2,\"bitrate_kbps\":192}"))));
        Assert.Equal(TypeError.InvalidFormat, (opus with { CodecDelayUnits = null }).Validate());

        ControlMessage.Prepare pcm = opus with { Format = Pcm32(), CodecDelayUnits = null };
        string pcmJson = Encoding.UTF8.GetString(Encode(pcm).AsSpan(ProtocolLimits.HeaderLength));
        Assert.EndsWith(",\"codec_delay_units\":null}", pcmJson);
        Assert.Equal<ControlMessage>(pcm, DecodeControl(Encoding.UTF8.GetBytes(pcmJson)));
        Assert.Equal<ControlMessage>(pcm, DecodeControl(Encoding.UTF8.GetBytes(pcmJson.Replace(",\"codec_delay_units\":null", string.Empty))));
        Assert.Equal(ProtocolError.InvalidMessage, DecodeControlError(Encoding.UTF8.GetBytes(pcmJson.Replace("null}", "0}"))));
    }

    /// <summary>
    /// The units of an Opus packet follow its TOC: the frame duration of the configuration times the frame count of
    /// the code, up to 120 ms
    /// </summary>
    [Fact]
    public void OpusPacketUnitsFollowTheToc()
    {
        // SILK 10, 20, 40, 60 ms
        Assert.Equal(480u, AudioFormat.Opus.PacketUnits([0x00]));
        Assert.Equal(960u, AudioFormat.Opus.PacketUnits([0x08]));
        Assert.Equal(1920u, AudioFormat.Opus.PacketUnits([0x10]));
        Assert.Equal(2880u, AudioFormat.Opus.PacketUnits([0x18]));
        Assert.Equal(2880u, AudioFormat.Opus.PacketUnits([0x58]));
        // Hybrid 10, 20 ms
        Assert.Equal(480u, AudioFormat.Opus.PacketUnits([0x60]));
        Assert.Equal(960u, AudioFormat.Opus.PacketUnits([0x68]));
        Assert.Equal(960u, AudioFormat.Opus.PacketUnits([0x78]));
        // CELT 2.5, 5, 10, 20 ms
        Assert.Equal(120u, AudioFormat.Opus.PacketUnits([0x80]));
        Assert.Equal(240u, AudioFormat.Opus.PacketUnits([0x88]));
        Assert.Equal(480u, AudioFormat.Opus.PacketUnits([0x90]));
        Assert.Equal(960u, AudioFormat.Opus.PacketUnits([0xF8]));

        // Codes 1 and 2 hold two frames, code 3 the count of its second byte
        Assert.Equal(1920u, AudioFormat.Opus.PacketUnits([0xF9, 0xAA]));
        Assert.Equal(1920u, AudioFormat.Opus.PacketUnits([0xFA]));
        Assert.Equal(5760u, AudioFormat.Opus.PacketUnits([0xFB, 0x06]));
        Assert.Equal(5760u, AudioFormat.Opus.PacketUnits([0xFB, 0xC6]));
        Assert.Equal(5760u, AudioFormat.Opus.PacketUnits([0x1B, 0x02]));
        Assert.Equal(120u * 48, AudioFormat.Opus.PacketUnits([0x83, 0x30]));

        Assert.Equal(0u, AudioFormat.Opus.PacketUnits([]));
        Assert.Equal(0u, AudioFormat.Opus.PacketUnits([0xFB]));
        Assert.Equal(0u, AudioFormat.Opus.PacketUnits([0xFB, 0x00]));
        Assert.Equal(0u, AudioFormat.Opus.PacketUnits([0xFB, 0x07]));
        Assert.Equal(0u, AudioFormat.Opus.PacketUnits([0x1B, 0x03]));
        Assert.Equal(0u, AudioFormat.Opus.PacketUnits([0x83, 0x31]));
    }

    /// <summary>
    /// The data of an Opus block is a sequence of length-prefixed packets whose lengths add up, at least one, none
    /// empty and each with a valid TOC, however its bytes are split
    /// </summary>
    [Fact]
    public void OpusDataIsCheckedStructurally()
    {
        byte[] data = OpusData([0xF8, 0x01, 0x02], [0x08], [0xFB, 0x03, 0x05, 0x06]);
        for (int split = 0; split <= data.Length; split++)
        {
            Assert.True(AudioFormat.Opus.TryCountUnits(SplitAt(data, split), out uint units));
            Assert.Equal(960u + 960u + 2880u, units);
        }

        Assert.False(AudioFormat.Opus.TryCountUnits(ReadOnlySequence<byte>.Empty, out _));
        Assert.False(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(data.AsMemory(0, data.Length - 1)), out _));
        Assert.False(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(data.AsMemory(0, 6)), out _));
        Assert.False(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(new byte[] { 0x00, 0x00 }), out _));
        Assert.False(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(OpusData([0xF8], [])), out _));
        Assert.False(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(OpusData([0xFB])), out _));
        Assert.False(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(OpusData([0xF8], [0xFB, 0x00, 0x01])), out _));
        Assert.True(AudioFormat.Opus.TryCountUnits(new ReadOnlySequence<byte>(OpusData([0x80])), out uint single));
        Assert.Equal(120u, single);
    }

    /// <summary>
    /// A length prefix of <c>0xFFFF</c> reads as 65 535 bytes, not as a negative length, and a prefix one byte past the
    /// data that follows it is refused, however the packet is split across segments
    /// </summary>
    [Fact]
    public void OpusLengthPrefixIsUnsignedAndBoundedByTheData()
    {
        byte[] packet = new byte[ushort.MaxValue];
        packet[0] = 0xF8;
        byte[] longest = OpusData(packet);
        Assert.Equal(0xFF, longest[0]);
        Assert.Equal(0xFF, longest[1]);
        Assert.True(AudioFormat.Opus.TryCountUnits(SplitAt(longest, 1), out uint units));
        Assert.Equal(960u, units);
        Assert.True(AudioFormat.Opus.TryCountUnits(SplitAt(longest, 3), out units));
        Assert.Equal(960u, units);

        byte[] data = OpusData([0xF8, 0x01, 0x02], [0x08, 0x03, 0x04]);
        byte[] truncated = data.AsSpan(0, data.Length - 1).ToArray();
        for (int split = 0; split <= truncated.Length; split++)
            Assert.False(AudioFormat.Opus.TryCountUnits(SplitAt(truncated, split), out _));
    }

    /// <summary>
    /// A reader of a <c>hello</c> returns a <c>hello</c> of another protocol version, or without one, as its preview,
    /// whatever fields it adds or changes; the <c>hello</c> of this version decodes strictly, and only the first frame
    /// is read so
    /// </summary>
    [Fact]
    public async Task HelloReaderPreviewsOtherVersions()
    {
        string current = Encoding.UTF8.GetString(Encode(Hello("future")).AsSpan(ProtocolLimits.HeaderLength));
        string withoutVersion = current.Replace($",\"protocol_version\":{ProtocolVersion.Current}", string.Empty);
        string future = withoutVersion.Replace("\"player_jiffies\":100", "\"player_jiffies\":{\"ms\":100},\"extra\":[1,{\"a\":null}]");

        HelloPreview newer = Assert.IsType<HelloPreview>((await ReadHello(future[..^1] + $",\"protocol_version\":{ProtocolVersion.Current + 1}}}"))?.OtherVersion);
        Assert.Equal(new HelloPreview("future", "test-player", "0.1.0", "linux", ProtocolVersion.Current + 1), newer);
        HelloPreview missing = Assert.IsType<HelloPreview>((await ReadHello(future))?.OtherVersion);
        Assert.Equal(new HelloPreview("future", "test-player", "0.1.0", "linux", null), missing);
        HelloPreview unnamed = Assert.IsType<HelloPreview>((await ReadHello("{\"protocol_version\":9,\"name\":\"\",\"type\":\"hello\"}"))?.OtherVersion);
        Assert.Equal(new HelloPreview(null, null, null, null, 9), unnamed);

        DecodedFrame decoded = (await ReadHello(current)).Value;
        Assert.Null(decoded.OtherVersion);
        Assert.IsType<ControlMessage.Hello>(decoded.Control);
        Pipe pipe = NewPipe();
        FrameReader reader = new FrameReader(pipe.Reader, hello: true);
        await pipe.Writer.WriteAsync(Frame(future[..^1] + $",\"protocol_version\":{ProtocolVersion.Current}}}"));
        await pipe.Writer.CompleteAsync();
        Assert.Equal(ProtocolError.InvalidControl, await ReadError(reader));
        Assert.Equal(ProtocolError.InvalidControl, await ReadError(new FrameReader(PipeReader.Create(new ReadOnlySequence<byte>(Frame(future))))));

        pipe = NewPipe();
        reader = new FrameReader(pipe.Reader, hello: true);
        await pipe.Writer.WriteAsync(Frame(current));
        await pipe.Writer.WriteAsync(Frame(withoutVersion));
        await pipe.Writer.CompleteAsync();
        Assert.IsType<ControlMessage.Hello>((await reader.ReadAsync())?.Control);
        Assert.Equal(ProtocolError.InvalidControl, await ReadError(reader));
    }

    /// <summary>
    /// The handshake and the playback status carry the player clock through a round trip
    /// </summary>
    [Fact]
    public void HelloAndStatusCarryPlayerJiffies()
    {
        ControlMessage.Hello hello = Hello("jiffies");
        byte[] encoded = Encode(hello);
        Assert.Equal(new byte[] { 0, (byte)FrameKind.Control }, encoded.AsSpan(4, 2).ToArray());
        int bodyLength = (int)BinaryPrimitives.ReadUInt32BigEndian(encoded.AsSpan(6));
        ControlMessage decoded = DecodeControl(encoded.AsSpan(ProtocolLimits.HeaderLength, bodyLength));
        Assert.Equal(100u, Assert.IsType<ControlMessage.Hello>(decoded).PlayerJiffies);
        Assert.Equal<ControlMessage>(hello, decoded);
        Assert.True(encoded.Length > 12);

        ControlMessage.PlaybackStatus status = new ControlMessage.PlaybackStatus
        {
            Session = Session(7),
            Epoch = 1,
            State = PlaybackState.Scheduled,
            Position = 3,
            PositionQuality = PositionQuality.Measured,
            BufferedUnits = 4,
            TotalConsumedBytes = 5,
            Underruns = 6,
            PlayerJiffies = 777,
            ObservedJiffies = 770,
        };
        byte[] statusEncoded = Encode(status);
        int statusBodyLength = (int)BinaryPrimitives.ReadUInt32BigEndian(statusEncoded.AsSpan(6));
        Assert.Equal(ProtocolLimits.HeaderLength + statusBodyLength, statusEncoded.Length);
        ControlMessage.PlaybackStatus decodedStatus = Assert.IsType<ControlMessage.PlaybackStatus>(
            DecodeControl(statusEncoded.AsSpan(ProtocolLimits.HeaderLength, statusBodyLength)));
        Assert.Equal(PlaybackState.Scheduled, decodedStatus.State);
        Assert.Equal(777u, decodedStatus.PlayerJiffies);
        Assert.Equal(770u, decodedStatus.ObservedJiffies);
    }

    /// <summary>
    /// The answer to a prepare carries the latency and the output opened, and checks its rates
    /// </summary>
    [Fact]
    public void PreparedEchoesLatencyAndDeclaresTheOpenedOutput()
    {
        OutputDevice output = new OutputDevice
        {
            Format = new DeviceFormat.Pcm
            {
                SampleRateHz = 48_000,
                Sample = DeviceSample.S24In32Le,
                DeviceRateHz = 48_000,
            },
            Access = DeviceAccess.Exclusive,
            Volume = VolumeControl.Hardware,
            DelayUs = 12_000,
        };
        ControlMessage.Prepared prepared = new ControlMessage.Prepared
        {
            Session = Session(7),
            Epoch = 3,
            Format = Pcm32(),
            LatencyUnits = 4_800,
            Output = output,
        };
        Assert.Equal(prepared, DecodeControl(Encode(prepared).AsSpan(ProtocolLimits.HeaderLength)));
        ControlMessage.Prepared dsd = prepared with
        {
            LatencyUnits = 0,
            Output = output with { Format = new DeviceFormat.Dsd { Transport = DsdTransport.Dop, BitRateHz = 0 } },
        };
        Assert.Equal(TypeError.InvalidFormat, dsd.Validate());
    }

    /// <summary>
    /// The applied volume carries the level of the device control, and its steps stay within their range
    /// </summary>
    [Fact]
    public void VolumeAppliedCarriesTheDeviceLevel()
    {
        ControlMessage.VolumeApplied applied = new ControlMessage.VolumeApplied
        {
            Session = Session(7),
            Epoch = 3,
            LeftGainQ16_16 = 32_768,
            RightGainQ16_16 = 32_768,
            Device = new DeviceVolume.Decibels { LeftCentiDb = -602, RightCentiDb = null, Muted = false },
            PlayerSilence = false,
        };
        byte[] encoded = Encode(applied);
        string body = Encoding.UTF8.GetString(encoded.AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains(
            "\"device\":{\"unit\":\"decibels\",\"left_centi_db\":-602,\"right_centi_db\":null,\"muted\":false}",
            body);
        Assert.Equal(applied, DecodeControl(encoded.AsSpan(ProtocolLimits.HeaderLength)));

        Assert.Null(AppliedSteps(100).Validate());
        Assert.Equal(TypeError.InvalidVolume, AppliedSteps(101).Validate());
    }

    /// <summary>
    /// The MAC-style identity matches its known vector, and the player id takes exactly its charset and length
    /// </summary>
    [Fact]
    public void IdentityHasKnownVectorAndExactCharsetLimits()
    {
        Assert.Null(PlayerId.Validate("A0._-z"));
        byte[] mac = new byte[6];
        Assert.Null(PlayerId.DerivePlayerMac("living-room", mac));
        Assert.Equal(new byte[] { 0x4a, 0x61, 0xb3, 0x30, 0x32, 0x78 }, mac);
        Assert.Null(PlayerId.Validate(new string('a', 128)));
        Assert.Equal(IdentityError.InvalidLength, PlayerId.Validate(""));
        Assert.Equal(IdentityError.InvalidLength, PlayerId.Validate(new string('a', 129)));
        foreach (string invalid in new string[] { "room space", "room/2", "é", "room\n" })
        {
            Assert.Equal(IdentityError.InvalidCharacter, PlayerId.Validate(invalid));
        }

        Assert.Equal(0, mac[0] & 1);
        Assert.Equal(2, mac[0] & 2);
        byte[] other = new byte[6];
        Assert.Null(PlayerId.DerivePlayerMac("Living-room", other));
        Assert.NotEqual(mac, other);
    }

    /// <summary>
    /// A credit frame written from its fields equals the frame of the message and allocates nothing
    /// </summary>
    [Fact]
    public void CreditFramesWithoutAMessageMatchTheMessageAndAllocateNothing()
    {
        SessionId session = Session(3);
        byte[] expected = Encode(new ControlMessage.Credit { Session = session, Epoch = 7, TotalGrantedBytes = 65536 });
        FrameWriter writer = new FrameWriter();
        ArrayBufferWriter<byte> frame = new ArrayBufferWriter<byte>(256);
        writer.WriteCredit(session, 7, 65536, frame);
        Assert.Equal(expected, frame.WrittenSpan.ToArray());

        frame.ResetWrittenCount();
        long before = GC.GetAllocatedBytesForCurrentThread();
        writer.WriteCredit(session, 7, 131072, frame);
        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);

        frame.ResetWrittenCount();
        Assert.Equal(ProtocolError.InvalidMessage,
            Assert.Throws<ProtocolException>(() => writer.WriteCredit(session, 0, 1, frame)).Error);
        Assert.Equal(0, frame.WrittenCount);
    }

    /// <summary>
    /// An encoder that fails writes nothing to the destination
    /// </summary>
    [Fact]
    public void EncodersAreAllOrNothing()
    {
        ArrayBufferWriter<byte> control = new ArrayBufferWriter<byte>();
        ControlMessage.Reject oversized = new ControlMessage.Reject
        {
            Code = RejectCode.ProtocolViolation,
            Message = new string('x', ProtocolLimits.MaxControlBody),
        };
        Assert.Equal(ProtocolError.FrameTooLarge,
            Assert.Throws<ProtocolException>(() => new FrameWriter().WriteControl(oversized, control)).Error);
        Assert.Equal(0, control.WrittenCount);

        ArrayBufferWriter<byte> audio = new ArrayBufferWriter<byte>();
        AudioHeader header = new AudioHeader(Session(2), 1, 0, 0, 1);
        Assert.Equal(ProtocolError.FrameTooLarge,
            Assert.Throws<ProtocolException>(() =>
                FrameWriter.WriteAudio(header, new byte[ProtocolLimits.MaxAudioData + 1], audio)).Error);
        Assert.Equal(0, audio.WrittenCount);
    }

    /// <summary>
    /// Formats check their integer slots and size their data, with DSD units aligned to bytes
    /// </summary>
    [Fact]
    public void FormatsEnforceIntegerSlotsAndDsdByteAlignment()
    {
        Assert.Null(Pcm24().Validate());
        Assert.Null(Pcm24().DataLengthForUnits(2, out long length));
        Assert.Equal(12, length);
        Assert.Equal(TypeError.InvalidFormat, (Pcm24() with { ValidBits = 25 }).Validate());
        Assert.Null(Dsd().DataLengthForUnits(8, out length));
        Assert.Equal(2, length);
        Assert.Null(Dsd().DataLengthForUnits(16, out length));
        Assert.Equal(4, length);
        Assert.Equal(TypeError.InvalidAlignment, Dsd().DataLengthForUnits(7, out _));
        AudioFormat.Dsd monoDsd = Dsd() with { Channels = 1 };
        Assert.Null(monoDsd.Validate());
        Assert.Null(monoDsd.DataLengthForUnits(8, out length));
        Assert.Equal(1, length);
        AudioFormat.Pcm multichannel = Pcm24() with { Channels = 6 };
        Assert.Null(multichannel.Validate());
        Assert.Null(multichannel.DataLengthForUnits(2, out length));
        Assert.Equal(36, length);
        Assert.Equal(TypeError.InvalidFormat, (Pcm24() with { Channels = 0 }).Validate());
        Assert.Equal(TypeError.InvalidFormat, (Dsd() with { Channels = 0 }).Validate());
        Assert.Null(Pcm32().DataLengthForUnits(uint.MaxValue, out length));
        Assert.Equal((long)uint.MaxValue * 8, length);

        Assert.Null(FlowReceiver.Create(Session(9), 1, Dsd(), 1024, 4, 0, out FlowReceiver? dsdFlow));
        Assert.Equal(FlowError.InvalidPayload, dsdFlow!.Admit(new AudioHeader(Session(9), 1, 0, 0, 7), Data(2), out _));
        Assert.Null(dsdFlow.Admit(new AudioHeader(Session(9), 1, 0, 0, 8), Data(2), out _));
    }

    /// <summary>
    /// The flow refuses a block without changing its state, and consumption returns exactly the credit consumed
    /// </summary>
    [Fact]
    public void FlowRejectsWithoutMutationAndReclaimsExactCredit()
    {
        SessionId s = Session(3);
        Assert.Null(FlowReceiver.Create(s, 1, Pcm32(), 1024, 8, 0, out FlowReceiver? flow));
        AudioHeader first = new AudioHeader(s, 1, 0, 0, 1);
        Assert.Equal(FlowError.InvalidPayload, flow!.Admit(first, Data(4), out _));
        Assert.Equal(FlowError.InvalidPayload, flow.Admit(new AudioHeader(s, 1, 0, 0, 0), Data(0), out _));
        Assert.Null(flow.Admit(first, Data(8), out _));
        AudioHeader wrong = new AudioHeader(s, 1, 1, 1, 1);
        Assert.Equal(FlowError.WrongSequence, flow.Admit(wrong, Data(8), out _));
        Assert.Null(flow.Admit(first, Data(8), out Admission admission));
        Assert.Null(flow.Commit(admission));
        Assert.Equal(FlowError.CreditExceeded, flow.Admit(wrong, Data(8), out _));
        Assert.Null(flow.Consume(7, out CreditUpdate update));
        Assert.Equal(new CreditUpdate(15, 7), update);
        Assert.Equal(FlowError.ConsumeExceeded, flow.Consume(2, out _));
        Assert.Null(flow.Consume(1, out update));
        Assert.Equal(new CreditUpdate(16, 8), update);
        Assert.Null(flow.Admit(new AudioHeader(s, 1, 1, 1, 1), Data(8), out admission));
        Assert.Null(flow.Commit(admission));
        Assert.Null(flow.Consume(8, out update));
        Assert.Equal(new CreditUpdate(24, 16), update);
    }

    /// <summary>
    /// An end of stream ahead of the audio waits for the last block, and admission and commit act as one step
    /// </summary>
    [Fact]
    public void EosOvertakingAudioIsDeferredAndAdmitCommitIsAtomic()
    {
        SessionId s = Session(4);
        Assert.Null(FlowReceiver.Create(s, 9, Pcm32(), 1024, 16, 100, out FlowReceiver? flow));
        Assert.Null(flow!.Admit(new AudioHeader(s, 9, 0, 100, 1), Data(8), out Admission admission));
        Assert.Null(flow.End(2, 102));
        Assert.False(flow.IsFinished);
        Assert.Null(flow.Commit(admission));
        Assert.Null(flow.Admit(new AudioHeader(s, 9, 1, 101, 1), Data(8), out admission));
        Assert.Null(flow.End(2, 102));
        Assert.False(flow.IsFinished);
        Assert.Null(flow.Commit(admission));
        Assert.True(flow.IsFinished);
        Assert.Equal(FlowError.AlreadyFinished, flow.Admit(new AudioHeader(s, 9, 2, 102, 1), Data(8), out _));

        s = Session(5);
        Assert.Null(FlowReceiver.Create(s, 1, Pcm32(), 1024, 16, 0, out flow));
        Assert.Null(flow!.Admit(new AudioHeader(s, 1, 0, 0, 1), Data(8), out admission));
        Assert.Null(flow.End(1, 1));
        Assert.False(flow.IsFinished);
        Assert.Null(flow.Commit(admission));
        Assert.True(flow.IsFinished);
    }

    /// <summary>
    /// A second commit of an admission already applied is refused and the stream continues
    /// </summary>
    [Fact]
    public void StaleAdmissionCommitIsRejectedWithoutChangingContinuity()
    {
        SessionId s = Session(7);
        Assert.Null(FlowReceiver.Create(s, 1, Pcm32(), 1024, 16, 0, out FlowReceiver? flow));
        AudioHeader first = new AudioHeader(s, 1, 0, 0, 1);
        Assert.Null(flow!.Admit(first, Data(8), out Admission firstAdmission));
        Assert.Null(flow.Admit(first, Data(8), out Admission duplicateAdmission));
        Assert.Null(flow.Commit(firstAdmission));
        Assert.Equal(FlowError.StaleAdmission, flow.Commit(duplicateAdmission));
        Assert.Null(flow.Admit(new AudioHeader(s, 1, 1, 1, 1), Data(8), out _));
    }

    /// <summary>
    /// The flow refuses a barrier reaching only one bound, a block of another epoch and a position overflow
    /// </summary>
    [Fact]
    public void FlowRejectsCrossedBarriersStaleEpochAndOverflow()
    {
        SessionId s = Session(6);
        Assert.Null(FlowReceiver.Create(s, 1, Pcm32(), 1024, ulong.MaxValue, ulong.MaxValue - 1, out FlowReceiver? flow));
        Assert.Equal(FlowError.ConflictingEnd, flow!.End(1, ulong.MaxValue - 1));
        Assert.Equal(FlowError.StaleEpoch, flow.Admit(new AudioHeader(s, 2, 0, ulong.MaxValue - 1, 1), Data(8), out _));
        Assert.Null(flow.Admit(new AudioHeader(s, 1, 0, ulong.MaxValue - 1, 1), Data(8), out _));
        Assert.Equal(FlowError.ConsumeExceeded, flow.Consume(ulong.MaxValue, out _));
        Assert.Null(FlowReceiver.Create(s, 1, Pcm32(), 1024, ulong.MaxValue, ulong.MaxValue, out FlowReceiver? positionOverflow));
        Assert.Equal(FlowError.Overflow,
            positionOverflow!.Admit(new AudioHeader(s, 1, 0, ulong.MaxValue, 1), Data(8), out _));
        Assert.Equal(FlowError.InvalidEpoch, FlowReceiver.Create(s, 0, Pcm32(), 1024, 1, 0, out _));
    }

    /// <summary>
    /// The log messages travel with canonical JSON and read back equal
    /// </summary>
    [Fact]
    public void LogMessagesRoundTripWithCanonicalJson()
    {
        ControlMessage.LogLines lines = new ControlMessage.LogLines
        {
            Session = Session(4),
            Dropped = 3,
            Lines = [Line("connected"), Line("prepared epoch 1")],
        };
        byte[] encoded = Encode(lines);
        string json = Encoding.UTF8.GetString(encoded.AsSpan(ProtocolLimits.HeaderLength));
        Assert.StartsWith("{\"type\":\"log_lines\",\"session\":\"04040404040404040404040404040404\",\"dropped\":\"3\",\"lines\":[", json);
        Assert.Contains("{\"player_jiffies\":7,\"level\":\"info\",\"component\":\"middleware\",\"message\":\"connected\"}", json);
        Assert.Equal<ControlMessage>(lines, DecodeControl(encoded.AsSpan(ProtocolLimits.HeaderLength)));

        foreach (LogLevel level in Enum.GetValues<LogLevel>())
        {
            foreach (ControlMessage message in new ControlMessage[]
                     {
                         new ControlMessage.SetLogLevel { Session = Session(4), RequestId = 2, Level = level },
                         new ControlMessage.LogLevelApplied { Session = Session(4), RequestId = 2, Level = level },
                     })
            {
                Assert.Equal(message, DecodeControl(Encode(message).AsSpan(ProtocolLimits.HeaderLength)));
            }
        }

        Assert.Equal([LogLevel.Error, LogLevel.Warn, LogLevel.Info, LogLevel.Debug], Enum.GetValues<LogLevel>());
        Assert.Equal("\"error\"", JsonSerializer.Serialize(LogLevel.Error, ProtocolJsonContext.Default.LogLevel));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("\"trace\"", ProtocolJsonContext.Default.LogLevel));
        Assert.Throws<ProtocolException>(() => DecodeControl(Encoding.UTF8.GetBytes(
            "{\"type\":\"log_request\",\"session\":\"04040404040404040404040404040404\",\"request_id\":\"1\",\"after_sequence\":\"0\",\"max_lines\":32}")));
    }

    /// <summary>
    /// The log messages bound their ids, strings and batch bytes, and the widest batch still fits a control frame
    /// </summary>
    [Fact]
    public void LogMessagesEnforceBounds()
    {
        Assert.Equal(TypeError.InvalidLog,
            new ControlMessage.SetLogLevel { Session = Session(4), RequestId = 0, Level = LogLevel.Debug }.Validate());

        Assert.Null(LogBatch([]).Validate());
        Assert.Null(LogBatch([Line(new string('x', ProtocolLimits.MaxLogMessage))]).Validate());
        Assert.Equal(TypeError.InvalidLog, LogBatch([Line(new string('x', ProtocolLimits.MaxLogMessage + 1))]).Validate());
        Assert.Equal(TypeError.InvalidLog, LogBatch([Line("two\nlines")]).Validate());
        Assert.Equal(TypeError.EmptyString, LogBatch([Line("")]).Validate());
        LogLine longComponent = Line("a") with { Component = new string('c', ProtocolLimits.MaxLogComponent + 1) };
        Assert.Equal(TypeError.InvalidLog, LogBatch([longComponent]).Validate());

        LogLine small = Line("line");
        int fitting = ProtocolLimits.MaxLogBatch / LogLine.BatchBytes(small.Component, small.Message);
        Assert.Null(LogBatch(ValueList.Create(Enumerable.Repeat(small, fitting).ToArray())).Validate());
        Assert.Equal(TypeError.InvalidLog, LogBatch(ValueList.Create(Enumerable.Repeat(small, fitting + 1).ToArray())).Validate());

        // Every character of these escapes to six bytes or more per byte of UTF-8, the worst JSON makes of text
        foreach (string escaped in new[] { "\"", "<", "\u00e9" })
        {
            LogLine widest = new LogLine
            {
                PlayerJiffies = uint.MaxValue,
                Level = LogLevel.Debug,
                Component = new string('<', ProtocolLimits.MaxLogComponent),
                Message = "",
            };
            List<LogLine> batch = new List<LogLine>();
            int bytes = 0;
            int messageBytes = Encoding.UTF8.GetByteCount(escaped);
            widest = widest with
            {
                Message = string.Concat(Enumerable.Repeat(escaped, ProtocolLimits.MaxLogMessage / messageBytes)),
            };
            while (bytes + LogLine.BatchBytes(widest.Component, widest.Message) <= ProtocolLimits.MaxLogBatch)
            {
                batch.Add(widest);
                bytes += LogLine.BatchBytes(widest.Component, widest.Message);
            }
            LogLine shortest = widest with { Component = "c", Message = escaped };
            while (bytes + LogLine.BatchBytes(shortest.Component, shortest.Message) <= ProtocolLimits.MaxLogBatch)
            {
                batch.Add(shortest);
                bytes += LogLine.BatchBytes(shortest.Component, shortest.Message);
            }
            ControlMessage.LogLines full = LogBatch(ValueList.Create(batch.ToArray())) with { Dropped = ulong.MaxValue };
            Assert.Null(full.Validate());
            Assert.True(Encode(full).Length <= ProtocolLimits.HeaderLength + ProtocolLimits.MaxControlBody);
        }
    }

    /// <summary>
    /// A change of the device volume carries the neutral volume and refuses the fields of other forms
    /// </summary>
    [Fact]
    public void DeviceVolumeChangedCarriesTheNeutralVolumeWithoutAnEpoch()
    {
        const string session = "\"session\":\"07070707070707070707070707070707\"";
        const string device = "\"device\":{\"unit\":\"steps\",\"left\":3,\"right\":3,\"minimum\":0,\"maximum\":15,\"muted\":false}";
        ControlMessage.DeviceVolumeChanged changed = DeviceVolumeChanged(20);
        byte[] encoded = Encode(changed);
        Assert.Equal(
            $@"{{""type"":""device_volume_changed"",{session},""neutral_volume"":20,{device}}}",
            Encoding.UTF8.GetString(encoded.AsSpan(ProtocolLimits.HeaderLength)));
        Assert.Equal(changed, DecodeControl(encoded.AsSpan(ProtocolLimits.HeaderLength)));

        Assert.Null(DeviceVolumeChanged(0).Validate());
        Assert.Null(DeviceVolumeChanged(ProtocolLimits.MaxVolume).Validate());
        Assert.Equal(TypeError.InvalidVolume, DeviceVolumeChanged(101).Validate());
        Assert.Equal(TypeError.InvalidVolume, DeviceVolumeChanged(-1).Validate());
        Assert.Equal(
            TypeError.InvalidVolume,
            (DeviceVolumeChanged(20) with { Device = new DeviceVolume.Steps { Left = 16, Right = 3, Minimum = 0, Maximum = 15, Muted = false } }).Validate());
        string[] invalid =
        [
            $@"{{""type"":""device_volume_changed"",{session},""left_gain_q16_16"":20642,""right_gain_q16_16"":20642,{device}}}",
            $@"{{""type"":""device_volume_changed"",{session},""level"":{{""unit"":""neutral"",""volume"":20}},{device}}}",
            $@"{{""type"":""device_volume_changed"",{session},{device}}}",
            $@"{{""type"":""device_volume_changed"",{session},""neutral_volume"":null,{device}}}",
        ];
        foreach (string json in invalid)
        {
            Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(json)));
        }

        Assert.Equal(
            ProtocolError.InvalidMessage,
            DecodeControlError(Encoding.UTF8.GetBytes(
                $@"{{""type"":""device_volume_changed"",{session},""neutral_volume"":101,{device}}}")));
    }

    /// <summary>
    /// The volume carries the gains and the neutral volume, and a fixed level holds unity
    /// </summary>
    [Fact]
    public void VolumeCarriesTheGainsAndTheNeutralVolume()
    {
        const string session = "\"session\":\"07070707070707070707070707070707\"";
        ControlMessage.Volume volume = Volume(32_768, 75, false, true);
        byte[] encoded = Encode(volume);
        Assert.Equal(
            $@"{{""type"":""volume"",{session},""epoch"":""3"",""left_gain_q16_16"":32768,""right_gain_q16_16"":32768,""neutral_volume"":75,""fixed"":false,""reported"":true}}",
            Encoding.UTF8.GetString(encoded.AsSpan(ProtocolLimits.HeaderLength)));
        Assert.Equal(volume, DecodeControl(encoded.AsSpan(ProtocolLimits.HeaderLength)));
        Assert.Null(Volume(65_536, 100, true, false).Validate());
        Assert.Null(Volume(0, 0, false, false).Validate());
        Assert.Equal(TypeError.InvalidVolume, Volume(32_768, 101, false, false).Validate());
        Assert.Equal(TypeError.InvalidVolume, Volume(32_768, -1, false, false).Validate());
        Assert.Equal(TypeError.InvalidVolume, Volume(32_768, 100, true, false).Validate());
        Assert.Equal(TypeError.InvalidVolume, Volume(65_536, 99, true, false).Validate());
        Assert.Equal(TypeError.InvalidVolume, Volume(65_536, 100, true, true).Validate());
        Assert.Equal(
            ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(
                $@"{{""type"":""volume"",{session},""epoch"":""3"",""left_gain_q16_16"":32768,""right_gain_q16_16"":32768,""fixed"":false}}")));
    }

    /// <summary>
    /// An infrared code travels with the player clock
    /// </summary>
    [Fact]
    public void IrCarriesTheCodeAndThePlayerClockWithoutAnEpoch()
    {
        ControlMessage.Ir ir = new ControlMessage.Ir { Session = Session(7), PlayerJiffies = 0x0102_0304, Code = 0x7689_20df };
        Assert.Equal(ir, DecodeControl(Encode(ir).AsSpan(ProtocolLimits.HeaderLength)));
    }

    /// <summary>
    /// The volume of the music server carries whether it returns, with the type at any position
    /// </summary>
    [Fact]
    public void MusicServerVolumeCarriesWhetherTheVolumeReturns()
    {
        const string session = "\"session\":\"07070707070707070707070707070707\"";
        foreach (bool returns in new bool[] { true, false })
        {
            ControlMessage.MusicServerVolume message = new ControlMessage.MusicServerVolume { Session = Session(7), Returns = returns };
            byte[] encoded = Encode(message);
            string returnsJson = returns ? "true" : "false";
            string expected = $@"{{""type"":""server_volume"",{session},""returns"":{returnsJson}}}";
            Assert.Equal(Header(FrameKind.Control, expected.Length), encoded.AsSpan(0, ProtocolLimits.HeaderLength).ToArray());
            Assert.Equal(expected, Encoding.UTF8.GetString(encoded.AsSpan(ProtocolLimits.HeaderLength)));
            Assert.Equal(message, DecodeControl(encoded.AsSpan(ProtocolLimits.HeaderLength)));
        }

        Assert.Equal(new ControlMessage.MusicServerVolume { Session = Session(7), Returns = true },
            DecodeControl(Encoding.UTF8.GetBytes($@"{{""returns"":true,{session},""type"":""server_volume""}}")));
        string[] invalid =
        [
            $@"{{""type"":""server_volume"",{session}}}",
            $@"{{""type"":""server_volume"",{session},""returns"":null}}",
            $@"{{""type"":""server_volume"",{session},""returns"":1}}",
            $@"{{""type"":""server_volume"",{session},""returns"":true,""web"":null}}",
            $@"{{""type"":""lms_server"",{session},""web"":null}}",
        ];
        foreach (string json in invalid)
        {
            Assert.Equal(ProtocolError.InvalidControl, DecodeControlError(Encoding.UTF8.GetBytes(json)));
        }
    }

    /// <summary>
    /// A player the server configures says so in <c>hello</c>, which carries no name, options, device or formats, and
    /// declares them on the resume of a session where its configuration applies. A <c>hello</c> of version 2, which
    /// has no configuration source, is still read for its preview
    /// </summary>
    [Fact]
    public async Task HelloCarriesItsConfigurationSource()
    {
        PlayerInfo info = Info();
        ControlMessage.Hello configured = Hello("configured") with
        {
            ConfigSource = ConfigSource.Server,
            Name = null,
            Info = info with { Options = null, Device = null },
            Capabilities = null,
        };
        string json = Encoding.UTF8.GetString(Encode(configured).AsSpan(ProtocolLimits.HeaderLength));
        Assert.StartsWith("{\"type\":\"hello\",\"player_id\":\"configured\",\"config_source\":\"server\",\"name\":null,", json);
        Assert.Contains("\"options\":null,\"device\":null},\"capabilities\":null,", json);
        Assert.Equal<ControlMessage>(configured, DecodeControl(Encoding.UTF8.GetBytes(json)));
        Assert.Equal<ControlMessage>(configured,
            DecodeControl(Encoding.UTF8.GetBytes(json.Replace("\"name\":null,", string.Empty).Replace(",\"capabilities\":null", string.Empty))));
        Assert.Equal(ProtocolError.InvalidControl,
            DecodeControlError(Encoding.UTF8.GetBytes(json.Replace("\"config_source\":\"server\",", string.Empty))));

        ControlMessage.Hello resumed = Hello("configured") with { ConfigSource = ConfigSource.Server, Name = null };
        Assert.Equal<ControlMessage>(resumed, DecodeControl(Encode(resumed).AsSpan(ProtocolLimits.HeaderLength)));

        string previous = Encoding.UTF8.GetString(Encode(Hello("previous")).AsSpan(ProtocolLimits.HeaderLength))
            .Replace("\"config_source\":\"player\",", string.Empty)
            .Replace($"\"protocol_version\":{ProtocolVersion.Current}", "\"protocol_version\":2");
        HelloPreview preview = Assert.IsType<HelloPreview>((await ReadHello(previous))?.OtherVersion);
        Assert.Equal(new HelloPreview("previous", "test-player", "0.1.0", "linux", 2), preview);
    }

    /// <summary>
    /// The device list, the read of a device, the output configuration and its answer, and the missing device travel
    /// with their snake_case fields and read back equal
    /// </summary>
    [Fact]
    public void OutputConfigurationMessagesRoundTrip()
    {
        OutputConfig full = new OutputConfig
        {
            Device = new DeviceRef { Backend = OutputBackend.Alsa, Id = "hw:CARD=DAC,DEV=0" },
            Volume = VolumeControl.Hardware,
            Mixer = new MixerChoice { Name = "PCM", Index = 1, Id = null },
            Dsd = DsdChoice.U16le,
            Access = DeviceAccess.Exclusive,
            MaxRateHz = null,
            RatesHz = [44_100, 96_000],
            OutputBufferKib = 2048,
            DeviceBuffer = new BufferRequest(BufferRequestUnit.Frames, 4096),
            DevicePeriod = new PeriodRequest(PeriodRequestUnit.Count, 4),
            PcmSample = DeviceSample.S24In32Le,
            Io = OutputIo.MemoryMapped,
            AlsaDoubleOpen = true,
            AlsaPcmBridge = false,
            RealtimePriority = 45,
            RateChangeDelayMs = 250,
            DsdSwitchDelayMs = 500,
            IdleCloseSeconds = 30,
        };
        ControlMessage.SetOutputConfig set = new ControlMessage.SetOutputConfig { Session = Session(5), RequestId = 3, Config = full };
        string setJson = Encoding.UTF8.GetString(Encode(set).AsSpan(ProtocolLimits.HeaderLength));
        Assert.Equal(
            "{\"type\":\"set_output_config\",\"session\":\"05050505050505050505050505050505\",\"request_id\":\"3\",\"config\":{" +
            "\"device\":{\"backend\":\"alsa\",\"id\":\"hw:CARD=DAC,DEV=0\"},\"volume\":\"hardware\"," +
            "\"mixer\":{\"name\":\"PCM\",\"index\":1,\"id\":null},\"dsd\":\"u16le\",\"access\":\"exclusive\",\"max_rate_hz\":null," +
            "\"rates_hz\":[44100,96000],\"output_buffer_kib\":2048,\"device_buffer\":{\"frames\":4096},\"device_period\":{\"count\":4}," +
            "\"pcm_sample\":\"s24_in32_le\",\"io\":\"memory_mapped\",\"alsa_double_open\":true,\"alsa_pcm_bridge\":false," +
            "\"realtime_priority\":45,\"rate_change_delay_ms\":250,\"dsd_switch_delay_ms\":500,\"idle_close_seconds\":30}}",
            setJson);
        Assert.Equal<ControlMessage>(set, DecodeControl(Encoding.UTF8.GetBytes(setJson)));
        Assert.Equal("[\"dop\",\"dop24\",\"dop24_3\",\"native\",\"u8\",\"u16le\",\"u16be\",\"u32le\",\"u32be\"]",
            "[" + string.Join(",", Enum.GetValues<DsdChoice>().Select(choice => JsonSerializer.Serialize(choice, ProtocolJsonContext.Default.DsdChoice))) + "]");
        OutputConfig plain = full with
        {
            Device = new DeviceRef { Backend = OutputBackend.Stdout, Id = null }, Volume = VolumeControl.Software, Mixer = null,
            Dsd = null, MaxRateHz = 192_000, RatesHz = null, OutputBufferKib = null, DeviceBuffer = null, DevicePeriod = null,
            PcmSample = null, Io = null, RealtimePriority = null, IdleCloseSeconds = null,
        };
        ControlMessage plainSet = set with { Config = plain };
        Assert.Equal(plainSet, DecodeControl(Encode(plainSet).AsSpan(ProtocolLimits.HeaderLength)));

        ControlMessage[] messages =
        [
            new ControlMessage.ListDevices { Session = Session(5), RequestId = 1 },
            new ControlMessage.Devices
            {
                Session = Session(5), RequestId = 1, Backends = [OutputBackend.Alsa],
                Listed =
                [
                    new ListedDevice
                    {
                        Backend = OutputBackend.Alsa, Id = "hw:CARD=DAC,DEV=0", Name = "hw:CARD=DAC,DEV=0", Description = "USB DAC",
                        Mixers = [new MixerChoice { Name = "PCM", Index = 0 }],
                    },
                    new ListedDevice
                    {
                        Backend = OutputBackend.Asio, Id = "{0001}", Name = "ASIO DAC", Description = null,
                        Mixers = [new MixerChoice { Name = "Speakers", Id = "{0.0.0.00000000}.{guid}" }],
                    },
                ],
                Error = null,
            },
            new ControlMessage.Devices { Session = Session(5), RequestId = 2, Backends = [], Listed = [], Error = "no devices" },
            new ControlMessage.QueryDevice { Session = Session(5), RequestId = 3, Device = new DeviceRef { Backend = OutputBackend.Wasapi } },
            new ControlMessage.DeviceQueried
            {
                Session = Session(5), RequestId = 3, Device = new DeviceRef { Backend = OutputBackend.Alsa, Id = "hw:AUDIO" },
                Capabilities = Info().Device!.Capabilities, HardwareVolume = true, Error = null,
            },
            new ControlMessage.DeviceQueried
            {
                Session = Session(5), RequestId = 4, Device = new DeviceRef { Backend = OutputBackend.Alsa, Id = "hw:AUDIO" },
                Capabilities = null, HardwareVolume = false, Error = "busy",
            },
            new ControlMessage.OutputConfigApplied { Session = Session(5), RequestId = 3, Result = ConfigResult.Applied },
            new ControlMessage.OutputConfigApplied
            {
                Session = Session(5), RequestId = 3, Result = ConfigResult.Rejected, Code = ConfigError.MixerAbsent, Message = "no PCM control",
            },
            new ControlMessage.OutputConfigApplied { Session = Session(5), RequestId = 3, Result = ConfigResult.DeviceAbsent },
            new ControlMessage.DeviceAbsent { Session = Session(5), Device = new DeviceRef { Backend = OutputBackend.CoreAudio, Id = "uid" } },
        ];
        foreach (ControlMessage message in messages)
            Assert.Equal(message, DecodeControl(Encode(message).AsSpan(ProtocolLimits.HeaderLength)));

        string devicesJson = Encoding.UTF8.GetString(Encode(messages[1]).AsSpan(ProtocolLimits.HeaderLength));
        Assert.Contains("\"backends\":[\"alsa\"],\"devices\":[{\"backend\":\"alsa\",\"id\":\"hw:CARD=DAC,DEV=0\",\"name\":\"hw:CARD=DAC,DEV=0\"," +
                        "\"description\":\"USB DAC\",\"mixers\":[{\"name\":\"PCM\",\"index\":0,\"id\":null}]}", devicesJson);
        Assert.EndsWith("\"result\":\"rejected\",\"code\":\"mixer_absent\",\"message\":\"no PCM control\"}",
            Encoding.UTF8.GetString(Encode(messages[7]).AsSpan(ProtocolLimits.HeaderLength)));
        Assert.Contains("\"result\":\"device_absent\"", Encoding.UTF8.GetString(Encode(messages[8]).AsSpan(ProtocolLimits.HeaderLength)));
    }

    /// <summary>
    /// The widest device list within <see cref="ProtocolLimits.MaxDeviceList"/>, with texts that JSON escapes into two
    /// bytes each, fits a control frame with the rest of its message; one byte more is refused
    /// </summary>
    [Fact]
    public void WidestDeviceListFitsAControlFrame()
    {
        string widest = new string('"', ProtocolLimits.MaxInfoText);
        MixerChoice mixer = new MixerChoice { Name = widest, Index = uint.MaxValue, Id = widest };
        List<ListedDevice> devices = new List<ListedDevice>();
        int bytes = 0;
        while (devices.Count < ProtocolLimits.MaxListedDevices)
        {
            ListedDevice device = new ListedDevice
            {
                Backend = OutputBackend.CoreAudio, Id = widest, Name = widest, Description = widest, Mixers = [],
            };
            List<MixerChoice> mixers = new List<MixerChoice>();
            while (mixers.Count < ProtocolLimits.MaxDeviceMixers
                   && bytes + device.ListBytes + (mixers.Count + 1) * mixer.ListBytes <= ProtocolLimits.MaxDeviceList)
                mixers.Add(mixer);
            device = device with { Mixers = ValueList.Create(mixers.ToArray()) };
            if (bytes + device.ListBytes > ProtocolLimits.MaxDeviceList)
                break;
            devices.Add(device);
            bytes += device.ListBytes;
        }
        ListedDevice shortest = new ListedDevice { Backend = OutputBackend.CoreAudio, Id = "\"", Name = "\"", Mixers = [] };
        while (devices.Count < ProtocolLimits.MaxListedDevices && bytes + shortest.ListBytes <= ProtocolLimits.MaxDeviceList)
        {
            devices.Add(shortest);
            bytes += shortest.ListBytes;
        }
        ControlMessage.Devices full = new ControlMessage.Devices
        {
            Session = Session(6), RequestId = ulong.MaxValue,
            Backends = [OutputBackend.Alsa, OutputBackend.Oss, OutputBackend.CoreAudio, OutputBackend.Wasapi, OutputBackend.Asio],
            Listed = ValueList.Create(devices.ToArray()), Error = widest,
        };

        Assert.Null(full.Validate());
        Assert.True(Encode(full).Length <= ProtocolLimits.HeaderLength + ProtocolLimits.MaxControlBody);
        ControlMessage.Devices over = full with
        {
            Listed = ValueList.Create(devices.Append(shortest with { Id = new string('"', ProtocolLimits.MaxDeviceList - bytes) }).ToArray()),
        };
        Assert.Equal(TypeError.InvalidDevice, over.Validate());
    }

    /// <summary>
    /// The question of the discovery is <c>{"type":"discover"}</c>, and the answer of a server carries its name, its
    /// protocol version, its address when it has one and its port. A datagram that is not JSON, or lacks a field of
    /// the answer, reads as nothing
    /// </summary>
    [Fact]
    public void DiscoveryReadsOnlyItsDatagrams()
    {
        Assert.Equal("{\"type\":\"discover\"}", Encoding.UTF8.GetString(new DiscoverRequest().ToBytes()));
        Assert.NotNull(DiscoverRequest.Read("{\"extra\":[1],\"type\":\"discover\"}"u8));
        Assert.Null(DiscoverRequest.Read("{\"type\":\"luxdsp\"}"u8));
        Assert.Null(DiscoverRequest.Read("discover"u8));

        DiscoverAnswer answer = new DiscoverAnswer("studio", ProtocolVersion.Current, "192.168.1.10", 8790);
        string json = Encoding.UTF8.GetString(answer.ToBytes());
        Assert.Equal($"{{\"type\":\"luxdsp\",\"name\":\"studio\",\"protocol_version\":{ProtocolVersion.Current},\"address\":\"192.168.1.10\",\"port\":8790}}", json);
        Assert.Equal(answer, DiscoverAnswer.Read(Encoding.UTF8.GetBytes(json)));
        Assert.Equal(answer with { Address = null },
            DiscoverAnswer.Read("{\"port\":8790,\"name\":\"studio\",\"protocol_version\":3,\"type\":\"luxdsp\",\"future\":{}}"u8));
        Assert.Equal(
            $"{{\"type\":\"luxdsp\",\"name\":\"studio\",\"protocol_version\":{ProtocolVersion.Current},\"port\":8790}}",
            Encoding.UTF8.GetString((answer with { Address = null }).ToBytes()));
        string[] ignored =
        [
            "",
            "[]",
            "{\"type\":\"luxdsp\"",
            json.Replace("\"luxdsp\"", "\"discover\""),
            json.Replace("\"name\":\"studio\",", string.Empty),
            json.Replace("\"name\":\"studio\"", "\"name\":\"\""),
            json.Replace($"\"protocol_version\":{ProtocolVersion.Current},", string.Empty),
            json.Replace("8790", "0"),
            json.Replace("8790", "70000"),
            json.Replace("192.168.1.10", "lounge"),
        ];
        foreach (string datagram in ignored)
            Assert.Null(DiscoverAnswer.Read(Encoding.UTF8.GetBytes(datagram)));
    }

    #endregion

    #region Internal methods

    /// <summary>
    /// Valid information of a player with every optional part filled
    /// </summary>
    /// <returns>The player information</returns>
    internal static PlayerInfo Info()
    {
        return new PlayerInfo
        {
            Version = new PlayerVersion { Version = "0.1.0" },
            Platform = new PlayerPlatform { Os = "linux", OsVersion = "6.12.0", Arch = "x86_64", HostName = "player" },
            Options = new StartOptions
            {
                Dsd = null,
                RatesHz = null,
                PcmSample = null,
                Access = DeviceAccess.Exclusive,
                Volume = VolumeControl.Fixed,
                FollowsMusicServer = true,
                Mixer = null,
                OutputBufferBytes = 3_538_944,
                DeviceBuffer = new BufferRequest(BufferRequestUnit.Milliseconds, 40),
                DevicePeriod = new PeriodRequest(PeriodRequestUnit.Count, 4),
                Io = OutputIo.Auto,
                RealtimePriority = 45,
                RateChangeDelayMs = 0,
                DsdSwitchDelayMs = 0,
            },
            Device = new DeviceInfo
            {
                Backend = OutputBackend.Alsa,
                Id = "hw:AUDIO",
                Name = "SMSL USB AUDIO",
                Capabilities = new DeviceCapabilities
                {
                    Pcm =
                    [
                        new PcmSupport
                        {
                            Sample = DeviceSample.S32Le,
                            Access = null,
                            RatesHz = [44_100, 48_000],
                            Range = new RateRange { MinHz = 44_100, MaxHz = 768_000 },
                        },
                    ],
                    NativeDsd = [new NativeDsdSupport { Word = DsdWord.U32Be, Access = null, BitRatesHz = [2_822_400] }],
                    Dop = [new DopSupport { Carrier = DeviceSample.S32Le, Access = null, BitRatesHz = [2_822_400] }],
                },
                QueryError = null,
                Applied = new AppliedBuffer
                {
                    SampleRateHz = 44_100,
                    BufferFrames = 1_764,
                    PeriodFrames = 441,
                    DelayUs = 40_000,
                },
            },
        };
    }

    /// <summary>
    /// A valid handshake of a player
    /// </summary>
    /// <param name="playerId">The id of the player</param>
    /// <returns>The message</returns>
    internal static ControlMessage.Hello Hello(string playerId)
    {
        return new ControlMessage.Hello
        {
            PlayerId = playerId,
            ConfigSource = ConfigSource.Player,
            Name = "test-player",
            Info = Info(),
            Capabilities = new Capabilities { Formats = [Pcm32()], MaxAudioPayload = 16 * 1024 },
            PlayerJiffies = 100,
            ProtocolVersion = ProtocolVersion.Current,
        };
    }

    /// <summary>
    /// A session id of 16 equal bytes
    /// </summary>
    /// <param name="value">The byte</param>
    /// <returns>The session id</returns>
    internal static SessionId Session(byte value)
    {
        return new SessionId(Enumerable.Repeat(value, 16).ToArray());
    }

    /// <summary>
    /// A 32-bit stereo integer PCM format at 48 kHz
    /// </summary>
    /// <returns>The format</returns>
    internal static AudioFormat.Pcm Pcm32()
    {
        return new AudioFormat.Pcm
        {
            SampleType = PcmSampleType.SignedInteger,
            ValidBits = 32,
            SlotBits = 32,
            Endianness = Endianness.Little,
            SampleRateHz = 48_000,
            Channels = 2,
        };
    }

    /// <summary>
    /// The Opus format at 48 kHz in two channels
    /// </summary>
    /// <returns>The format</returns>
    internal static AudioFormat.Opus Opus()
    {
        return new AudioFormat.Opus { SampleRateHz = 48_000, Channels = 2 };
    }

    /// <summary>The data of an Opus block: each packet after its length as a big-endian <c>u16</c></summary>
    /// <param name="packets">The packets</param>
    /// <returns>The data</returns>
    internal static byte[] OpusData(params byte[][] packets)
    {
        ArrayBufferWriter<byte> data = new ArrayBufferWriter<byte>();
        foreach (byte[] packet in packets)
        {
            BinaryPrimitives.WriteUInt16BigEndian(data.GetSpan(2), (ushort)packet.Length);
            data.Advance(2);
            data.Write(packet);
        }

        return data.WrittenSpan.ToArray();
    }

    /// <summary>Audio data of <paramref name="length"/> zero bytes</summary>
    /// <param name="length">The bytes</param>
    /// <returns>The data</returns>
    internal static ReadOnlySequence<byte> Data(int length)
    {
        return new ReadOnlySequence<byte>(new byte[length]);
    }

    /// <summary>The complete frame of a control message</summary>
    /// <param name="message">The message</param>
    /// <returns>The frame</returns>
    internal static byte[] Encode(ControlMessage message)
    {
        ArrayBufferWriter<byte> frame = new ArrayBufferWriter<byte>();
        new FrameWriter().WriteControl(message, frame);
        return frame.WrittenSpan.ToArray();
    }

    /// <summary>Decodes a control body</summary>
    /// <param name="body">The JSON</param>
    /// <returns>The message</returns>
    internal static ControlMessage DecodeControl(ReadOnlySpan<byte> body)
    {
        return FrameReader.DecodeControl(new ReadOnlySequence<byte>(body.ToArray()));
    }

    /// <summary>The error of decoding a control body</summary>
    /// <param name="body">The JSON</param>
    /// <returns>The error</returns>
    internal static ProtocolError DecodeControlError(ReadOnlySpan<byte> body)
    {
        byte[] bytes = body.ToArray();
        return Assert.Throws<ProtocolException>(() => FrameReader.DecodeControl(new ReadOnlySequence<byte>(bytes))).Error;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// An audio token of 16 equal bytes
    /// </summary>
    /// <param name="value">The byte</param>
    /// <returns>The token</returns>
    private static AudioToken Token(byte value)
    {
        return new AudioToken(Enumerable.Repeat(value, 16).ToArray());
    }

    /// <summary>
    /// A 24-bit stereo big-endian integer PCM format at 44.1 kHz
    /// </summary>
    /// <returns>The format</returns>
    private static AudioFormat.Pcm Pcm24()
    {
        return new AudioFormat.Pcm
        {
            SampleType = PcmSampleType.SignedInteger,
            ValidBits = 24,
            SlotBits = 24,
            Endianness = Endianness.Big,
            SampleRateHz = 44_100,
            Channels = 2,
        };
    }

    /// <summary>
    /// A stereo DSD64 format
    /// </summary>
    /// <returns>The format</returns>
    private static AudioFormat.Dsd Dsd()
    {
        return new AudioFormat.Dsd
        {
            Packing = DsdPacking.Raw,
            Layout = DsdLayout.Interleaved,
            BitRateHz = 2_822_400,
            Channels = 2,
            BitOrder = DsdBitOrder.MsbFirst,
        };
    }

    /// <summary>
    /// A log line at info level
    /// </summary>
    /// <param name="message">The text of the line</param>
    /// <returns>The line</returns>
    private static LogLine Line(string message)
    {
        return new LogLine
        {
            PlayerJiffies = 7,
            Level = LogLevel.Info,
            Component = "middleware",
            Message = message,
        };
    }

    /// <summary>
    /// A batch of log lines of session 4, with none dropped
    /// </summary>
    /// <param name="batchLines">The lines</param>
    /// <returns>The message</returns>
    private static ControlMessage.LogLines LogBatch(ValueList<LogLine> batchLines)
    {
        return new ControlMessage.LogLines
        {
            Session = Session(4),
            Dropped = 0,
            Lines = batchLines,
        };
    }

    /// <summary>
    /// An applied volume of zero gains on a muted control of steps 0 to 100
    /// </summary>
    /// <param name="left">The left step</param>
    /// <returns>The message</returns>
    private static ControlMessage.VolumeApplied AppliedSteps(int left)
    {
        return new ControlMessage.VolumeApplied
        {
            Session = Session(7),
            Epoch = 3,
            LeftGainQ16_16 = 0,
            RightGainQ16_16 = 0,
            Device = new DeviceVolume.Steps { Left = left, Right = 0, Minimum = 0, Maximum = 100, Muted = true },
            PlayerSilence = false,
        };
    }

    /// <summary>
    /// A change of the device volume on a control at step 3 of 0 to 15
    /// </summary>
    /// <param name="neutralVolume">The neutral volume</param>
    /// <returns>The message</returns>
    private static ControlMessage.DeviceVolumeChanged DeviceVolumeChanged(int neutralVolume)
    {
        return new ControlMessage.DeviceVolumeChanged
        {
            Session = Session(7),
            NeutralVolume = neutralVolume,
            Device = new DeviceVolume.Steps { Left = 3, Right = 3, Minimum = 0, Maximum = 15, Muted = false },
        };
    }

    /// <summary>
    /// A volume of epoch 3 with the same gain on both channels
    /// </summary>
    /// <param name="gain">The gain of each channel</param>
    /// <param name="neutral">The neutral volume</param>
    /// <param name="isFixed">Whether the music server holds the level fixed</param>
    /// <param name="reported">Whether the volume answers a report of the player</param>
    /// <returns>The message</returns>
    private static ControlMessage.Volume Volume(int gain, int neutral, bool isFixed, bool reported)
    {
        return new ControlMessage.Volume
        {
            Session = Session(7),
            Epoch = 3,
            LeftGainQ16_16 = gain,
            RightGainQ16_16 = gain,
            NeutralVolume = neutral,
            Fixed = isFixed,
            Reported = reported,
        };
    }

    /// <summary>The complete frame of an audio block</summary>
    /// <param name="header">The metadata of the block</param>
    /// <param name="data">The audio data</param>
    /// <returns>The frame</returns>
    private static byte[] EncodeAudio(AudioHeader header, byte[] data)
    {
        ArrayBufferWriter<byte> frame = new ArrayBufferWriter<byte>();
        FrameWriter.WriteAudio(header, data, frame);
        return frame.WrittenSpan.ToArray();
    }

    /// <summary>A pipe that holds a whole audio frame before pausing its writer</summary>
    /// <returns>The pipe</returns>
    private static Pipe NewPipe()
    {
        return new Pipe(new PipeOptions(pauseWriterThreshold: 1 << 20, resumeWriterThreshold: 1 << 19));
    }

    /// <summary>The control frame of <paramref name="json"/></summary>
    /// <param name="json">The body</param>
    /// <returns>The frame</returns>
    private static byte[] Frame(string json)
    {
        byte[] body = Encoding.UTF8.GetBytes(json);
        byte[] frame = new byte[ProtocolLimits.HeaderLength + body.Length];
        Encode(Hello("header")).AsSpan(0, 6).CopyTo(frame);
        BinaryPrimitives.WriteUInt32BigEndian(frame.AsSpan(6), (uint)body.Length);
        body.CopyTo(frame.AsSpan(ProtocolLimits.HeaderLength));
        return frame;
    }

    /// <summary>The first frame of <paramref name="json"/>, read by a reader of a <c>hello</c></summary>
    /// <param name="json">The body</param>
    /// <returns>The frame</returns>
    private static async Task<DecodedFrame?> ReadHello(string json)
    {
        return await new FrameReader(PipeReader.Create(new ReadOnlySequence<byte>(Frame(json))), hello: true).ReadAsync();
    }

    /// <summary>The error the next read of <paramref name="reader"/> throws</summary>
    /// <param name="reader">The reader</param>
    /// <returns>The error</returns>
    private static async Task<ProtocolError> ReadError(FrameReader reader)
    {
        ProtocolException error = await Assert.ThrowsAsync<ProtocolException>(async () => await reader.ReadAsync());
        return error.Error;
    }

    /// <summary>The bytes as a sequence of two segments that meet at <paramref name="split"/></summary>
    /// <param name="bytes">The bytes</param>
    /// <param name="split">The offset of the second segment</param>
    /// <returns>The sequence</returns>
    private static ReadOnlySequence<byte> SplitAt(byte[] bytes, int split)
    {
        Segment first = new Segment(bytes.AsMemory(0, split), null);
        Segment second = new Segment(bytes.AsMemory(split), first);
        return new ReadOnlySequence<byte>(first, 0, second, second.Memory.Length);
    }

    /// <summary>A frame header with the magic, <paramref name="kind"/> and <paramref name="bodyLength"/></summary>
    /// <param name="kind">The frame type</param>
    /// <param name="bodyLength">The body length</param>
    /// <returns>The header</returns>
    private static byte[] Header(FrameKind kind, int bodyLength)
    {
        byte[] header = new byte[ProtocolLimits.HeaderLength];
        "LUXH"u8.CopyTo(header);
        BinaryPrimitives.WriteUInt16BigEndian(header.AsSpan(4), (ushort)kind);
        BinaryPrimitives.WriteUInt32BigEndian(header.AsSpan(6), (uint)bodyLength);
        return header;
    }

    #endregion

    #region Nested types

    /// <summary>
    /// A segment of a <see cref="ReadOnlySequence{T}"/> over part of an array
    /// </summary>
    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        /// <summary>
        /// Creates the segment and links it after <paramref name="previous"/>
        /// </summary>
        /// <param name="memory">The bytes of the segment</param>
        /// <param name="previous">The segment before, or null for the first</param>
        public Segment(ReadOnlyMemory<byte> memory, Segment? previous)
        {
            this.Memory = memory;
            if (previous is not null)
            {
                this.RunningIndex = previous.Memory.Length;
                previous.Next = this;
            }
        }
    }

    /// <summary>
    /// A header that starts with <paramref name="Prefix"/> and fails with <paramref name="Expected"/>
    /// </summary>
    /// <param name="Prefix">The first bytes of the header</param>
    /// <param name="Expected">The error</param>
    /// <param name="Kind">The frame type the error reports</param>
    private sealed record MalformedHeader(byte[] Prefix, ProtocolError Expected, ushort Kind);

    #endregion
}
