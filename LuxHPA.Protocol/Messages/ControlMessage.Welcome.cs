// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: accepts the handshake and gives the token of the audio connection</summary>
    public sealed record Welcome : ControlMessage
    {
        /// <summary>The session; every later message carries it</summary>
        public required SessionId Session { get; init; }

        /// <summary>The token <see cref="AttachAudio"/> presents</summary>
        public required AudioToken AudioToken { get; init; }

        /// <summary>Interval of <see cref="Heartbeat"/>, in milliseconds</summary>
        public required uint HeartbeatIntervalMs { get; init; }

        /// <summary>Silence after which the server suspends the session, in milliseconds, above the interval</summary>
        public required uint TimeoutMs { get; init; }

        /// <summary>The <see cref="LuxHPA.Protocol.ProtocolVersion"/> the server speaks</summary>
        public required uint ProtocolVersion { get; init; }

        /// <summary>The secret a later <see cref="Hello.Resume"/> presents to resume the session</summary>
        public required ResumeToken ResumeToken { get; init; }

        /// <summary>How long the server keeps the session once it suspended it, in milliseconds, above zero</summary>
        public required uint GraceMs { get; init; }

        /// <summary>The session is the one the <see cref="Hello.Resume"/> asked for</summary>
        public required bool Resumed { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (this.HeartbeatIntervalMs == 0 || this.TimeoutMs <= this.HeartbeatIntervalMs || this.GraceMs == 0)
                return TypeError.InvalidHandshake;

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "welcome"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("audio_token"u8, this.AudioToken);
            writer.Field("heartbeat_interval_ms"u8, this.HeartbeatIntervalMs);
            writer.Field("timeout_ms"u8, this.TimeoutMs);
            writer.Field("protocol_version"u8, this.ProtocolVersion);
            writer.Field("resume_token"u8, this.ResumeToken);
            writer.Field("grace_ms"u8, this.GraceMs);
            writer.Field("resumed"u8, this.Resumed);
            writer.WriteEndObject();
        }
    }
}
