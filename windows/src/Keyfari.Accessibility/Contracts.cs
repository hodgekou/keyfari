// SPDX-License-Identifier: GPL-3.0-only
// CONTRACT: the public signatures in this file are what Keyfari.Modes codes against.
// Implementations may move into other files, but these signatures stay as they are.

using Keyfari.Core;

namespace Keyfari.Accessibility;

/// <summary>A top-level window on screen. <see cref="Frame"/> is in screen coordinates (physical pixels).</summary>
public sealed record WindowInfo(nint Handle, int ProcessId, string AppId, Rect Frame, string Title);

/// <summary>An element that gets a label, with what is needed to act on it later.</summary>
public sealed record QueriedElement(ElementSnapshot Snapshot, int ProcessId, string AppId);

/// <summary>
/// Reads elements through UI Automation. Every request is a blocking cross-process call, so all of
/// them run on a dedicated MTA thread owned by this object; the async methods never block the caller.
/// </summary>
public sealed partial class ElementQuery : IDisposable
{
    /// <summary>How long one UI Automation request may wait for an application, as <c>IUIAutomation2</c> timeouts.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromMilliseconds(250);

    /// <summary>The most nodes one window query may visit, so a huge tree cannot stall activation.</summary>
    public int NodeBudget { get; set; } = 5000;

    /// <summary>The elements of <paramref name="window"/> that get a label, in depth-first tree order.</summary>
    public partial Task<IReadOnlyList<QueriedElement>> QueryWindowAsync(WindowInfo window, int nodeBudget, CancellationToken cancellationToken);

    /// <summary>The buttons on the taskbar of every display.</summary>
    public partial Task<IReadOnlyList<QueriedElement>> QueryTaskbarAsync(CancellationToken cancellationToken);

    /// <summary>Frames of the scroll areas in <paramref name="window"/>, largest first; the window itself when it has none.</summary>
    public partial Task<IReadOnlyList<Rect>> QueryScrollAreasAsync(WindowInfo window, int maximumAreas, CancellationToken cancellationToken);

    public partial void Dispose();
}

/// <summary>Finds and arranges top-level windows.</summary>
public static partial class Windows
{
    /// <summary>The window with the keyboard focus, or null when there is none (the desktop, for instance).</summary>
    public static partial WindowInfo? Foreground();

    /// <summary>
    /// Visible top-level windows other than <paramref name="except"/>, front to back, at most <paramref name="limit"/>.
    /// Cloaked windows (on other virtual desktops), tool windows and windows of <paramref name="excludedProcessIds"/> are left out.
    /// </summary>
    public static partial IReadOnlyList<WindowInfo> VisibleWindows(nint except, IReadOnlySet<int> excludedProcessIds, int limit);

    /// <summary>Frames of the windows in front of <paramref name="window"/>, for <see cref="WindowOcclusion"/>.</summary>
    public static partial IReadOnlyList<Rect> FramesInFrontOf(nint window);

    /// <summary>The window's frame now, or null when the window no longer exists.</summary>
    public static partial Rect? FrameOf(nint window);

    /// <summary>
    /// The top-level window a click at <paramref name="point"/> would reach, or zero. Click-through windows,
    /// such as Keyfari's overlay, are passed over, as they are by a real click.
    /// </summary>
    public static partial nint WindowAt(Point point);

    /// <summary>Whether <paramref name="window"/> is a taskbar, on the main display or another one.</summary>
    public static partial bool IsTaskbar(nint window);

    /// <summary>Brings the window to the front and gives it the focus. Returns false when Windows refused.</summary>
    public static partial bool BringToFront(nint window);

    /// <summary>Whether the process runs elevated. A process that cannot be opened counts as elevated.</summary>
    public static partial bool IsElevated(int processId);

    /// <summary>The id <see cref="AppIdentity"/> gives the process, or an empty string.</summary>
    public static partial string AppIdOf(int processId);

    /// <summary>The bounds of every display, in screen coordinates.</summary>
    public static partial IReadOnlyList<Rect> DisplayBounds();
}

/// <summary>The system-wide <c>SPI_SETSCREENREADER</c> flag that compatibility mode sets.</summary>
public static partial class ScreenReaderFlag
{
    /// <summary>Sets the flag and records that Keyfari did, so it can be cleared after a crash.</summary>
    public static partial void Enable();

    /// <summary>Clears the flag if Keyfari set it, including in an earlier run that ended without clearing it.</summary>
    public static partial void RestoreIfSet();
}
