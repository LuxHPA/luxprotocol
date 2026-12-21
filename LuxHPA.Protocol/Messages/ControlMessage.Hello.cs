// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: opens the handshake</summary>
    public sealed record Hello : ControlMessage
    {
        /// <summary>Stable id of the player: 1 to 128 ASCII letters, digits, <c>.</c>, <c>_</c> or <c>-</c></summary>
        public required string PlayerId { get; init; }

        /// <summary>Who configures the output of the player</summary>
        public required ConfigSource ConfigSource { get; init; }

        /// <summary>
        /// Name of the player, 1 to 256 bytes without control characters: present for a player that configures
        /// itself, absent for a player the server configures, whose name the server keeps
        /// </summary>
        public string? Name { get; init; }

        /// <summary>
        /// What the player is and how its output is set up. A player the server configures declares its options and
        /// its device only on the resume of a session where its configuration applies
        /// </summary>
        public required PlayerInfo Info { get; init; }

        /// <summary>
        /// The formats the player accepts. A player the server configures declares them only on the resume of a
        /// session where its configuration applies
        /// </summary>
        public Capabilities? Capabilities { get; init; }

        /// <summary>Player clock when the message is sent</summary>
        public required uint PlayerJiffies { get; init; }

        /// <summary>
        /// The <see cref="LuxHPA.Protocol.ProtocolVersion"/> the player speaks. A server reads the <c>hello</c> of
        /// another version, or without one, as a <see cref="HelloPreview"/>
        /// </summary>
        public required uint ProtocolVersion { get; init; }

        /// <summary>The session the player resumes, or null to open a new one</summary>
        public new SessionResume? Resume { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (Identity.PlayerId.Validate(this.PlayerId) is not null)
                return TypeError.InvalidPlayerId;

            if (this.ConfigSource == ConfigSource.Player)
            {
                if (this.Name is null || !PlayerInfo.IsInfoText(this.Name) || this.Info.Options is null || this.Info.Device is null)
                    return TypeError.InvalidPlayerInfo;

                if (this.Capabilities is null)
                    return TypeError.InvalidCapabilities;
            }
            else if (this.Name is not null)
            {
                return TypeError.InvalidPlayerInfo;
            }

            return this.Info.Validate() ?? this.Capabilities?.Validate() ?? this.Resume?.Validate();
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "hello"u8);
            writer.Field("player_id"u8, this.PlayerId);
            writer.Field("config_source"u8, this.ConfigSource);
            writer.Field("name"u8, this.Name);
            writer.Field("info"u8, this.Info);
            writer.Field("capabilities"u8, this.Capabilities);
            writer.Field("player_jiffies"u8, this.PlayerJiffies);
            writer.Field("protocol_version"u8, this.ProtocolVersion);
            writer.Field("resume"u8, this.Resume);
            writer.WriteEndObject();
        }
    }
}
