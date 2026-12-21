// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Json;
using System.Text.Json;

namespace LuxHPA.Protocol.Messages;

public abstract partial record ControlMessage
{
    /// <summary>Player to server: answers <see cref="SetOutputConfig"/></summary>
    public sealed record OutputConfigApplied : ControlMessage
    {
        /// <summary>Session of <see cref="Welcome"/></summary>
        public required SessionId Session { get; init; }

        /// <summary>The id of the request</summary>
        public required WireU64 RequestId { get; init; }

        /// <summary>What the player did with the configuration</summary>
        public required ConfigResult Result { get; init; }

        /// <summary>Why the player rejected the configuration; present exactly with <see cref="ConfigResult.Rejected"/></summary>
        public ConfigError? Code { get; init; }

        /// <summary>Readable detail of the rejection, nonempty; present exactly with <see cref="ConfigResult.Rejected"/></summary>
        public string? Message { get; init; }

        /// <inheritdoc />
        internal override TypeError? Validate()
        {
            if (RequireOutputRequest(this.RequestId) is { } request)
                return request;

            bool rejected = this.Result == ConfigResult.Rejected;
            if (rejected != this.Code.HasValue || rejected != this.Message is not null)
                return TypeError.InvalidOutputConfig;

            return this.Message is null || PlayerInfo.IsInfoText(this.Message) ? null : TypeError.InvalidOutputConfig;
        }

        /// <inheritdoc />
        internal override void Write(Utf8JsonWriter writer)
        {
            writer.WriteStartObject();
            writer.WriteString("type"u8, "output_config_applied"u8);
            writer.Field("session"u8, this.Session);
            writer.Field("request_id"u8, this.RequestId);
            writer.Field("result"u8, this.Result);
            writer.Field("code"u8, this.Code);
            writer.Field("message"u8, this.Message);
            writer.WriteEndObject();
        }
    }
}
