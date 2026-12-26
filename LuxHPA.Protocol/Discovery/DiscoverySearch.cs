// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace LuxHPA.Protocol.Discovery;

/// <summary>
/// Looks for the LuxDSP servers of the local network: a request goes to the broadcast address of each active IPv4
/// interface and to 255.255.255.255, and the servers answer the sender
/// </summary>
public static class DiscoverySearch
{
    #region Static fields

    /// <summary>How long the answers to a request are collected</summary>
    private static readonly TimeSpan s_collect = TimeSpan.FromSeconds(1);

    /// <summary>The longest a wait for an answer goes without asking whether to stop</summary>
    private static readonly TimeSpan s_poll = TimeSpan.FromMilliseconds(100);

    #endregion

    #region Public methods

    /// <summary>
    /// Sends a request and collects the answers for 1 s, one for each server, known by its name and its port: a server
    /// reached through several interfaces answers each request, from the address of each, and the first one counts
    /// </summary>
    /// <param name="stopping">Whether the search ends before its time, asked every 100 ms</param>
    /// <param name="trace">Takes the requests that failed and the answers left out, for the log</param>
    /// <returns>The servers that answered</returns>
    public static List<DiscoveredServer> Ask(Func<bool> stopping, Action<string> trace)
    {
        return Ask(Broadcasts().Select(address => new IPEndPoint(address, DiscoverRequest.Port)), stopping, trace);
    }

    #endregion

    #region Internal methods

    /// <summary>
    /// Sends a request to <paramref name="targets"/> and collects the answers, as
    /// <see cref="Ask(Func{bool}, Action{string})"/>
    /// </summary>
    /// <param name="targets">Where the request goes</param>
    /// <param name="stopping">Whether the search ends before its time, asked every 100 ms</param>
    /// <param name="trace">Takes the requests that failed and the answers left out, for the log</param>
    /// <returns>The servers that answered</returns>
    internal static List<DiscoveredServer> Ask(IEnumerable<IPEndPoint> targets, Func<bool> stopping, Action<string> trace)
    {
        using Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp) { EnableBroadcast = true };
        byte[] request = new DiscoverRequest().ToBytes();
        byte[] buffer = new byte[2048];
        List<DiscoveredServer> found = new List<DiscoveredServer>();
        long start = Stopwatch.GetTimestamp();

        socket.Bind(new IPEndPoint(IPAddress.Any, 0));
        foreach (IPEndPoint target in targets)
        {
            try
            {
                socket.SendTo(request, target);
            }
            catch (SocketException failed)
            {
                trace($"discovery request to {target.Address}: {failed.Message}");
            }
        }
        while (!stopping() && Stopwatch.GetElapsedTime(start) < s_collect)
        {
            EndPoint sender = new IPEndPoint(IPAddress.Any, 0);
            int received;

            if (!socket.Poll(s_poll, SelectMode.SelectRead))
                continue;
            try
            {
                received = socket.ReceiveFrom(buffer, ref sender);
            }
            catch (SocketException failed)
            {
                // An ICMP refusal of one of the requests, on the platforms that report it on the socket
                trace($"discovery answer: {failed.Message}");
                continue;
            }
            if (DiscoverAnswer.Read(buffer.AsSpan(0, received)) is not { } answer)
                continue;
            // The control lane of a server found by IPv4 broadcast listens on IPv4
            if (answer.Address is { } given && IPAddress.Parse(given).AddressFamily != AddressFamily.InterNetwork)
            {
                trace($"discovery answer of {answer.Name} with the address {given} left out: not IPv4");
                continue;
            }
            string address = answer.Address ?? ((IPEndPoint)sender).Address.ToString();
            if (!found.Any(known => known.Answer.Name == answer.Name && known.Answer.Port == answer.Port))
                found.Add(new DiscoveredServer(answer, address));
        }
        return found;
    }

    #endregion

    #region Private methods

    /// <summary>
    /// The broadcast addresses of the active IPv4 interfaces, and 255.255.255.255
    /// </summary>
    /// <returns>The addresses, without repeats</returns>
    private static IEnumerable<IPAddress> Broadcasts()
    {
        HashSet<IPAddress> broadcasts = new HashSet<IPAddress> { IPAddress.Broadcast };

        foreach (NetworkInterface network in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (network.OperationalStatus != OperationalStatus.Up || network.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                continue;
            foreach (UnicastIPAddressInformation unicast in network.GetIPProperties().UnicastAddresses)
            {
                if (unicast.Address.AddressFamily != AddressFamily.InterNetwork || unicast.PrefixLength is <= 0 or >= 32)
                    continue;
                byte[] address = unicast.Address.GetAddressBytes();
                BinaryPrimitives.WriteUInt32BigEndian(address,
                    BinaryPrimitives.ReadUInt32BigEndian(address) | (uint.MaxValue >> unicast.PrefixLength));
                broadcasts.Add(new IPAddress(address));
            }
        }
        return broadcasts;
    }

    #endregion
}
