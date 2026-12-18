// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: the gain the player now holds</summary>
    public sealed record VolumeApplied : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The epoch, nonzero</summary>
        public required WireU64 Epoch { get; init; }

        /// <summary>Left gain, Q16.16 in <c>0..=65536</c></summary>
        public required int LeftGainQ16_16 { get; init; }

        /// <summary>Right gain, Q16.16 in <c>0..=65536</c></summary>
        public required int RightGainQ16_16 { get; init; }

        /// <summary>
        /// What the hardware control holds; null when no hardware control was written: software or fixed volume, or no
        /// control available
        /// </summary>
        public DeviceVolume? Device { get; init; }

        /// <summary>
        /// The player outputs silence for gain 0: software volume, or a hardware control that does not hold a mute
        /// </summary>
        public required bool PlayerSilence { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate() =>
            RequireEpoch(this.Epoch) ?? RequireGains(this.LeftGainQ16_16, this.RightGainQ16_16) ?? this.Device?.Validate();

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "volume_applied"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("left_gain_q16_16"u8, this.LeftGainQ16_16);
            writer.Field("right_gain_q16_16"u8, this.RightGainQ16_16);
            writer.Field("device"u8, this.Device);
            writer.Field("player_silence"u8, this.PlayerSilence);
            writer.WriteEndObject();
        }
    }
}
