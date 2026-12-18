// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Security.Cryptography;
using System.Text;

namespace LuxHPA.Protocol.Identity;

/// <summary>
/// Player ids and the MAC-style identity derived from them, for ingress protocols that address players by MAC
/// </summary>
public static class PlayerId
{
    #region Public methods

    /// <summary>
    /// Stable MAC-style identity of a player: the first six bytes of SHA-256 over the namespace
    /// <c>luxhpa-player-v1:</c> and the id, with the multicast bit cleared and the locally administered bit set
    /// </summary>
    /// <param name="playerId">The id of the player</param>
    /// <param name="mac">Receives the six bytes of the identity</param>
    /// <returns><see langword="null"/> when the id is valid, otherwise why it is not</returns>
    /// <exception cref="ArgumentException"><paramref name="mac"/> is shorter than six bytes</exception>
    public static IdentityError? DerivePlayerMac(string playerId, Span<byte> mac)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(mac.Length, 6, nameof(mac));
        IdentityError? error = Validate(playerId);
        if (error.HasValue)
            return error;

        ReadOnlySpan<byte> prefix = "luxhpa-player-v1:"u8;
        Span<byte> input = stackalloc byte[prefix.Length + ProtocolLimits.MaxPlayerId];
        prefix.CopyTo(input);
        int length = prefix.Length + Encoding.ASCII.GetBytes(playerId, input.Slice(prefix.Length));
        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        SHA256.HashData(input.Slice(0, length), digest);
        digest.Slice(0, 6).CopyTo(mac);
        mac[0] = (byte)((mac[0] & 0xfe) | 0x02);
        return null;
    }

    #endregion

    #region Internal methods

    /// <summary>Checks that a player id is 1 to 128 ASCII letters, digits, <c>.</c>, <c>_</c> or <c>-</c></summary>
    /// <param name="playerId">The id</param>
    /// <returns><see langword="null"/> when the id is valid, otherwise why it is not</returns>
    internal static IdentityError? Validate(string playerId)
    {
        // The length counts UTF-8 bytes, as the id travels
        int length = Encoding.UTF8.GetByteCount(playerId);
        if (length == 0 || length > ProtocolLimits.MaxPlayerId)
            return IdentityError.InvalidLength;

        foreach (char character in playerId)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '.' && character != '_' && character != '-')
                return IdentityError.InvalidCharacter;
        }

        return null;
    }

    #endregion
}

/// <summary>
/// Why a player id is invalid
/// </summary>
public enum IdentityError
{
    /// <summary>The id is empty or longer than 128 bytes</summary>
    InvalidLength,

    /// <summary>The id holds a byte other than an ASCII letter, a digit, <c>.</c>, <c>_</c> or <c>-</c></summary>
    InvalidCharacter,
}
