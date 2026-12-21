// SPDX-FileCopyrightText: 2026 Simone Filippini <info@simonefilippini.it>
// SPDX-License-Identifier: GPL-3.0-or-later

namespace LuxHPA.Protocol;

/// <summary>
/// What a player applies for a setting that its <see cref="Messages.OutputConfig"/> leaves empty
/// </summary>
public static class OutputDefaults
{
    /// <summary>The output buffer of the player, in KiB</summary>
    public const uint OutputBufferKib = 4096;

    /// <summary>The ALSA device buffer, in milliseconds</summary>
    public const uint AlsaBufferMs = 40;

    /// <summary>The ALSA periods per device buffer</summary>
    public const uint AlsaPeriods = 4;

    /// <summary>The OSS device buffer, in milliseconds, as four fragments</summary>
    public const uint OssBufferMs = 40;

    /// <summary>The real-time priority of the ALSA output thread on Linux</summary>
    public const uint RealtimePriority = 45;
}
