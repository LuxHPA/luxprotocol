// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol;

/// <summary>
/// Frame type carried in the header
/// </summary>
public enum FrameKind : ushort
{
    /// <summary>JSON <see cref="Messages.ControlMessage"/></summary>
    Control = 1,

    /// <summary>Audio metadata followed by audio data</summary>
    Audio = 2,
}
