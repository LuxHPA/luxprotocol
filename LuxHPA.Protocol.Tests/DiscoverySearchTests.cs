// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using LuxHPA.Protocol.Discovery;
using System.Net;
using System.Net.Sockets;

namespace LuxHPA.Protocol.Tests;

/// <summary>
/// The search of the LuxDSP servers, against answers sent on loopback
/// </summary>
public sealed class DiscoverySearchTests
{
    #region Public methods

    /// <summary>
    /// A server that answers twice counts once, with the address of its first answer: the one it states, or the one it
    /// answered from. An IPv6 address is left out and told to the log
    /// </summary>
    [Fact]
    public async Task EachServerCountsOnceWithItsAddress()
    {
        using UdpClient server = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        DiscoverAnswer everywhere = new DiscoverAnswer("everywhere", ProtocolVersion.Current, null, 8790);
        DiscoverAnswer fixedAddress = new DiscoverAnswer("fixed", ProtocolVersion.Current, "192.0.2.10", 8791);
        DiscoverAnswer overIpv6 = new DiscoverAnswer("ipv6", ProtocolVersion.Current, "2001:db8::1", 8790);
        List<string> traced = new List<string>();
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

        Task<List<DiscoveredServer>> search = Task.Run(() => DiscoverySearch.Ask([(IPEndPoint)server.Client.LocalEndPoint!], () => false, traced.Add));
        UdpReceiveResult request = await server.ReceiveAsync(timeout.Token);
        Assert.NotNull(DiscoverRequest.Read(request.Buffer));
        foreach (DiscoverAnswer answer in new DiscoverAnswer[] { everywhere, fixedAddress, overIpv6, everywhere with { Address = "192.0.2.11" } })
            await server.SendAsync(answer.ToBytes(), request.RemoteEndPoint);

        Assert.Equal([new DiscoveredServer(everywhere, "127.0.0.1"), new DiscoveredServer(fixedAddress, "192.0.2.10")], await search);
        Assert.Contains("2001:db8::1", Assert.Single(traced));
    }

    #endregion
}
