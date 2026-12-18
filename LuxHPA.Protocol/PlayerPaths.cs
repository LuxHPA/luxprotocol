// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol;

/// <summary>
/// Paths of the two WebSocket connections of a player, on the HTTP port of the server
/// </summary>
/// <remarks>
/// Each connection is a binary WebSocket whose messages form one continuous byte stream of frames: a message may hold
/// several frames and a frame may span several messages. Closing the WebSocket ends
/// the stream. A 401 or 403 answer to the upgrade comes before <c>hello</c> and is fatal, as a
/// <see cref="Messages.ControlMessage.Reject"/>.
/// </remarks>
public static class PlayerPaths
{
    /// <summary>Path of the control connection</summary>
    public const string Control = "/player/control";

    /// <summary>Path of the audio connection</summary>
    public const string Audio = "/player/audio";
}
