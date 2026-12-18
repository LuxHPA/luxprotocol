// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Text.Json;

namespace LuxHPA.Protocol.Json;

/// <summary>
/// A value of the control JSON that writes itself, with its fields in the order of the wire contract
/// </summary>
internal interface IJsonWritable
{
    /// <summary>Writes the value</summary>
    /// <param name="writer">The writer</param>
    void Write(Utf8JsonWriter writer);
}
