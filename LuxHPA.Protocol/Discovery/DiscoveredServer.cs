// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol.Discovery;

/// <summary>
/// A LuxDSP server that answered a search
/// </summary>
/// <param name="Answer">Its answer</param>
/// <param name="Address">The IPv4 address its control lane listens on: the one of its answer, or the one it answered
/// from</param>
public sealed record DiscoveredServer(DiscoverAnswer Answer, string Address)
{
    #region Public methods

    /// <inheritdoc />
    public override string ToString()
    {
        return $"{this.Answer.Name} at {this.Address}:{this.Answer.Port}";
    }

    #endregion
}
