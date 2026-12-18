// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>
    /// Server to player: the volume of the music server, as the gain per channel the music server sends for it and as
    /// the neutral volume. A player that follows the music server takes from the gains only gain 0, the music server
    /// muting, and otherwise applies the level of the neutral volume on its device scale; an application that owns the
    /// volume applies its own gains.
    /// </summary>
    public sealed record Volume : ControlMessage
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
        /// The neutral volume, <c>0..=100</c>: where the volume of the music server lies on its scale, from its lowest
        /// volume at 0 to its highest at 100
        /// </summary>
        public required int NeutralVolume { get; init; }

        /// <summary>
        /// The music server holds the output level fixed: the gains are unity and the neutral volume 100, and a player
        /// that follows the music server goes back to unity from any level of its own
        /// </summary>
        public required bool Fixed { get; init; }

        /// <summary>
        /// The volume is the one the music server took for the latest neutral volume the player reported with
        /// <see cref="DeviceVolumeChanged"/>: the player keeps the level it holds
        /// </summary>
        public required bool Reported { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            TypeError? error = RequireEpoch(this.Epoch) ?? RequireGains(this.LeftGainQ16_16, this.RightGainQ16_16);
            if (error.HasValue)
                return error;

            if (this.NeutralVolume < 0 || this.NeutralVolume > ProtocolLimits.MaxVolume)
                return TypeError.InvalidVolume;

            // A fixed level is unity at the highest neutral volume, and the music server holds it without a report
            bool atUnity = this.LeftGainQ16_16 == ProtocolLimits.UnityGainQ16_16
                           && this.RightGainQ16_16 == ProtocolLimits.UnityGainQ16_16
                           && this.NeutralVolume == ProtocolLimits.MaxVolume;
            if (this.Fixed && (!atUnity || this.Reported))
                return TypeError.InvalidVolume;

            return null;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "volume"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("epoch"u8, this.Epoch);
            writer.Field("left_gain_q16_16"u8, this.LeftGainQ16_16);
            writer.Field("right_gain_q16_16"u8, this.RightGainQ16_16);
            writer.Field("neutral_volume"u8, this.NeutralVolume);
            writer.Field("fixed"u8, this.Fixed);
            writer.Field("reported"u8, this.Reported);
            writer.WriteEndObject();
        }
    }
}
