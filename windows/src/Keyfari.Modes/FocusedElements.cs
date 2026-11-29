// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;
using Keyfari.Core;
using TopLevelWindows = Keyfari.Accessibility.Windows;

namespace Keyfari.Modes;

/// <summary>Reads what the modes label first: the focused window, then the taskbar.</summary>
internal static class FocusedElements
{
    /// <summary>
    /// The elements of the focused window in tree order, followed by the taskbar buttons when
    /// <paramref name="includesTaskbar"/> is set, as the macOS version follows the window with the Dock.
    /// </summary>
    public static async Task<IReadOnlyList<QueriedElement>> QueryAsync(
        ElementQuery query, ModeTarget target, bool includesTaskbar, CancellationToken cancellationToken)
    {
        // Both requests are queued at once; the query thread answers them in this order.
        var windowTask = target.Window is { } window
            ? Safely.QueryAsync(() => query.QueryWindowAsync(window, query.NodeBudget, cancellationToken), "focused window")
            : Task.FromResult<IReadOnlyList<QueriedElement>>([]);
        var taskbarTask = includesTaskbar
            ? Safely.QueryAsync(() => query.QueryTaskbarAsync(cancellationToken), "taskbar")
            : Task.FromResult<IReadOnlyList<QueriedElement>>([]);
        var windowElements = await windowTask;
        var taskbarElements = await taskbarTask;

        // An auto-hiding taskbar keeps its buttons just off the edge while hidden; those get no label.
        var displays = taskbarElements.Count > 0 ? TopLevelWindows.DisplayBounds() : [];
        bool Shows(QueriedElement element) => displays.Count == 0 || ScreenGeometry.IsOnScreen(element.Snapshot.Frame, displays);

        return windowElements
            .Where(element => Safely.IsUsable(element.Snapshot.Frame))
            // An element the query could not attribute belongs to the window it was found in.
            .Select(element => element.AppId.Length > 0 ? element : element with { AppId = target.AppId })
            .Concat(taskbarElements.Where(element => Safely.IsUsable(element.Snapshot.Frame) && Shows(element)))
            .ToList();
    }
}
