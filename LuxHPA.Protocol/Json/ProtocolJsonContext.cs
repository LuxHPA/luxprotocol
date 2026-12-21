// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Messages;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace LuxHPA.Protocol.Json;

/// <summary>
/// The JSON contract of the control messages: snake_case names, unknown and duplicate fields refused, absent or null
/// optional fields read as null, required fields present and non-null, the message tag accepted at any position
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.SnakeCaseLower,
    UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    RespectNullableAnnotations = true,
    AllowOutOfOrderMetadataProperties = true,
    AllowDuplicateProperties = false)]
[JsonSerializable(typeof(ControlMessage))]
[JsonSerializable(typeof(LogLine))]
[JsonSerializable(typeof(PcmSupport))]
[JsonSerializable(typeof(NativeDsdSupport))]
[JsonSerializable(typeof(DopSupport))]
[JsonSerializable(typeof(OutputConfig))]
[JsonSerializable(typeof(DeviceRef))]
[JsonSerializable(typeof(MixerChoice))]
[JsonSerializable(typeof(ListedDevice))]
[JsonSerializable(typeof(uint))]
[JsonSerializable(typeof(DeviceFormat.Pcm), TypeInfoPropertyName = "DevicePcm")]
[JsonSerializable(typeof(DeviceFormat.Dsd), TypeInfoPropertyName = "DeviceDsd")]
[JsonSerializable(typeof(DeviceVolume.Decibels), TypeInfoPropertyName = "DeviceDecibels")]
internal sealed partial class ProtocolJsonContext : JsonSerializerContext;
