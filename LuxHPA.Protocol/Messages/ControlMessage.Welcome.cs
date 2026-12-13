using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Server to player: accepts the handshake and tells where to attach audio</summary>
    public sealed record Welcome : ControlMessage
    {
        /// <summary>The session; every later message carries it</summary>
        public required SessionId Session { get; init; }

        /// <summary>The token <see cref="AttachAudio"/> presents</summary>
        public required AudioToken AudioToken { get; init; }

        /// <summary>Port of the audio connection, on the host of the control connection</summary>
        public required ushort AudioPort { get; init; }

        /// <summary>Interval of <see cref="Heartbeat"/>, in milliseconds</summary>
        public required uint HeartbeatIntervalMs { get; init; }

        /// <summary>Silence after which the session closes, in milliseconds, above the interval</summary>
        public required uint TimeoutMs { get; init; }

        /// <summary>The <see cref="LuxHPA.Protocol.ProtocolVersion"/> the server speaks</summary>
        public required uint ProtocolVersion { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (this.AudioPort == 0 || this.HeartbeatIntervalMs == 0 || this.TimeoutMs <= this.HeartbeatIntervalMs)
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
            writer.Field("audio_port"u8, this.AudioPort);
            writer.Field("heartbeat_interval_ms"u8, this.HeartbeatIntervalMs);
            writer.Field("timeout_ms"u8, this.TimeoutMs);
            writer.Field("protocol_version"u8, this.ProtocolVersion);
            writer.WriteEndObject();
        }
    }
}
