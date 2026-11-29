// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;

namespace Keyfari.App;

/// <summary>What has to be undone when Keyfari starts, ends or is uninstalled.</summary>
internal static class Cleanup
{
    /// <summary>
    /// Clears the system-wide screen reader flag if Keyfari set it. Called at start-up too,
    /// because a run that crashed could not clear it, and other applications behave differently
    /// while it is set.
    /// </summary>
    public static void RestoreScreenReaderFlag() => ScreenReaderFlag.RestoreIfSet();
}
