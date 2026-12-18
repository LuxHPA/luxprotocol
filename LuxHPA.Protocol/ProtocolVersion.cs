// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol;

/// <summary>
/// Version of the LuxHPA wire contract, exchanged in the handshake
/// </summary>
/// <remarks>
/// The player sends its version in <see cref="Messages.ControlMessage.Hello"/> and the server sends its own in
/// <see cref="Messages.ControlMessage.Welcome"/>. The server accepts only a player of its own version and refuses any
/// other, and a <c>hello</c> without the version, with <see cref="Messages.RejectCode.ProtocolVersionMismatch"/>.
/// </remarks>
public static class ProtocolVersion
{
    /// <summary>The version this build of the contract speaks</summary>
    public const uint Current = 2;
}
