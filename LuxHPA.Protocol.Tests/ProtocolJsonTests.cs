// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Framing;
using LuxHPA.Protocol.Json;
using LuxHPA.Protocol.Messages;
using System.Buffers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace LuxHPA.Protocol.Tests;

/// <summary>
/// Tests of <see cref="ProtocolJson.TypeInfoResolver"/> combined with a source-generated context of another assembly
/// </summary>
public sealed class ProtocolJsonTests
{
    #region Public methods

    /// <summary>
    /// A consumer context combined with the resolver writes the protocol records as the wire does, and reads them back
    /// </summary>
    [Fact]
    public void ConsumerContextWritesTheWireJsonOfProtocolRecords()
    {
        ControlMessage.Hello hello = WireContractTests.Hello("resolver") with
        {
            Capabilities = new Capabilities { Formats = [WireContractTests.Pcm32(), WireContractTests.Opus()], MaxAudioPayload = 16 * 1024 },
            Info = WireContractTests.Info() with
            {
                Platform = new PlayerPlatform { Os = "linux", OsVersion = null, Arch = "x86_64", HostName = "Café \"q\" <>&" },
            },
        };
        ArrayBufferWriter<byte> frame = new ArrayBufferWriter<byte>();
        new FrameWriter().WriteControl(hello, frame);
        using JsonDocument wire = JsonDocument.Parse(frame.WrittenMemory.Slice(ProtocolLimits.HeaderLength));
        string info = wire.RootElement.GetProperty("info").GetRawText();
        string capabilities = wire.RootElement.GetProperty("capabilities").GetRawText();

        JsonSerializerOptions options = new JsonSerializerOptions(ConsumerContext.Default.Options)
        {
            TypeInfoResolver = JsonTypeInfoResolver.Combine(ProtocolJson.TypeInfoResolver, ConsumerContext.Default),
        };
        PlayerView view = new PlayerView(hello.Info, hello.Capabilities);
        string json = JsonSerializer.Serialize(view, options);

        Assert.Equal(info, JsonSerializer.Serialize(hello.Info, options));
        Assert.Equal(capabilities, JsonSerializer.Serialize(hello.Capabilities, options));
        Assert.Contains("{\"format\":\"opus\",\"sample_rate_hz\":48000,\"channels\":2}", capabilities);
        Assert.Equal($@"{{""info"":{info},""capabilities"":{capabilities}}}", json);
        Assert.Equal(view, JsonSerializer.Deserialize<PlayerView>(json, options));
        Assert.Equal(Encoding.UTF8.GetString(frame.WrittenSpan.Slice(ProtocolLimits.HeaderLength)), JsonSerializer.Serialize<ControlMessage>(hello, options));
    }

    #endregion
}

/// <summary>A record of the consumer that holds protocol records</summary>
/// <param name="Info">The player</param>
/// <param name="Capabilities">The formats of the player</param>
public sealed record PlayerView(PlayerInfo Info, Capabilities Capabilities);

/// <summary>A source-generated context of the consumer, with its own naming and escaping</summary>
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(PlayerView))]
internal sealed partial class ConsumerContext : JsonSerializerContext;
