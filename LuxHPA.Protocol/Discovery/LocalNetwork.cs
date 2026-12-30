// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Buffers.Binary;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace LuxHPA.Protocol.Discovery;

/// <summary>
/// The IPv4 networks of this machine, for the searches and the announces that go to their broadcast addresses
/// </summary>
public static class LocalNetwork
{
    #region Public methods

    /// <summary>
    /// The addresses of this machine on its networks
    /// </summary>
    /// <param name="multicast">Only on the networks that take multicast</param>
    /// <returns>The IPv4 addresses of the active interfaces, without the loopback</returns>
    public static IEnumerable<UnicastIPAddressInformation> Addresses(bool multicast) =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(network => network.OperationalStatus == OperationalStatus.Up
                && network.NetworkInterfaceType != NetworkInterfaceType.Loopback
                && (!multicast || network.SupportsMulticast))
            .SelectMany(network => network.GetIPProperties().UnicastAddresses)
            .Where(unicast => unicast.Address.AddressFamily == AddressFamily.InterNetwork);

    /// <summary>
    /// The broadcast address of a network
    /// </summary>
    /// <param name="unicast">The IPv4 address of this machine on the network</param>
    /// <returns>The broadcast address</returns>
    public static IPAddress BroadcastOf(UnicastIPAddressInformation unicast)
    {
        byte[] address = unicast.Address.GetAddressBytes();
        uint host = (uint)((ulong)uint.MaxValue >> unicast.PrefixLength);
        BinaryPrimitives.WriteUInt32BigEndian(address, BinaryPrimitives.ReadUInt32BigEndian(address) | host);
        return new IPAddress(address);
    }

    /// <summary>
    /// The broadcast addresses a search goes to
    /// </summary>
    /// <returns>Those of the networks of this machine and 255.255.255.255, without repeats</returns>
    public static IReadOnlyCollection<IPAddress> Broadcasts() =>
        new HashSet<IPAddress>(
            Addresses(false).Where(unicast => unicast.PrefixLength is > 0 and < 32).Select(BroadcastOf))
        {
            IPAddress.Broadcast,
        };

    #endregion
}
