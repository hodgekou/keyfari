// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;

namespace Keyfari.App;

/// <summary>
/// Notes for a developer, visible in a debugger or DebugView. Nothing is written to disk:
/// a log file would be one more place where application names could end up.
/// </summary>
internal static class Log
{
    public static void Info(string message) => Trace.WriteLine($"Keyfari: {message}");

    public static void Error(string message, Exception exception) =>
        Trace.WriteLine($"Keyfari: {message}: {exception.GetType().Name}: {exception.Message}");
}
