// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Net.WebSockets;

namespace LuxHPA.Protocol;

/// <summary>
/// How a side closes the WebSocket connections of a player
/// </summary>
/// <remarks>
/// A player that gives its session up closes its connections with <see cref="Leaving"/>, and the server ends the
/// session at once. Any other end of a connection is a lost link: the session waits for the player to resume it.
/// </remarks>
public static class PlayerClose
{
    #region Constants

    /// <summary>The close status of a player that gives its session up: 1001, going away</summary>
    public const WebSocketCloseStatus Leaving = WebSocketCloseStatus.EndpointUnavailable;

    #endregion

    #region Public methods

    /// <summary>
    /// Sends the close of the WebSocket while the connection takes it; a connection already aborted or closed ends
    /// as it is
    /// </summary>
    /// <param name="socket">The connection</param>
    /// <param name="status">The status of the close</param>
    /// <param name="cancellation">Cancels the close, which aborts the connection</param>
    /// <returns>The close</returns>
    public static async Task SendAsync(WebSocket socket, WebSocketCloseStatus status, CancellationToken cancellation)
    {
        if (socket.State != WebSocketState.Open && socket.State != WebSocketState.CloseReceived)
            return;
        try
        {
            await socket.CloseOutputAsync(status, null, cancellation).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            // The connection broke or the close took too long: it ends aborted
            if (!(error is IOException || error is WebSocketException || error is OperationCanceledException))
                throw;
        }
    }

    #endregion
}
