// SPDX-License-Identifier: GPL-3.0-only

using System.Windows.Threading;
using Keyfari.Core;
using Microsoft.Win32;

namespace Keyfari.Overlay;

public sealed partial class OverlayController
{
    private readonly Dispatcher dispatcher;
    private readonly OverlayScene scene = new();
    private readonly List<OverlayWindow> windows = [];
    private ToastWindow? toast;
    private bool isShowing;
    /// <summary>Counts hides and shows, so a deferred hide can tell it was overtaken.</summary>
    private int visibilityGeneration;
    private bool refreshPending;
    private bool isDisposed;

    /// <summary>Create it on the UI thread; every call has to come from that thread.</summary>
    public OverlayController()
    {
        dispatcher = Dispatcher.CurrentDispatcher;
        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
    }

    // MARK: Hint mode

    public partial void ShowHints(IReadOnlyList<HintItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        Begin(clear: true);
        foreach (var item in items) scene.Add(item.Label, item.Point, focused: false, typedCount: 0);
        Present();
    }

    /// <remarks>The ring stays on top of whatever is shown until the next full redraw.</remarks>
    public partial void MarkDragStart(Point point)
    {
        Begin(clear: false);
        scene.DragMarks.Add(point);
        Present();
    }

    /// <remarks>Labels that do not start with <paramref name="typedPrefix"/> stay hidden, as after <see cref="Update"/>.</remarks>
    public partial void AppendHints(IReadOnlyList<HintItem> items, string typedPrefix)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(typedPrefix);
        Begin(clear: false);
        foreach (var item in items)
        {
            var matches = item.Label.StartsWith(typedPrefix, StringComparison.Ordinal);
            var entry = scene.Add(item.Label, item.Point, focused: false, typedCount: matches ? typedPrefix.Length : 0);
            entry.Hidden = !matches;
        }
        Present();
    }

    public partial void Update(string prefix)
    {
        ArgumentNullException.ThrowIfNull(prefix);
        VerifyUsable();
        if (!isShowing) return;
        foreach (var entry in scene.Labels)
        {
            var matches = entry.Label.StartsWith(prefix, StringComparison.Ordinal);
            entry.Hidden = !matches;
            if (matches) entry.TypedCount = prefix.Length;
        }
        Redraw();
    }

    public partial void Rotate()
    {
        VerifyUsable();
        if (!isShowing) return;
        scene.Reversed = !scene.Reversed;
        Redraw();
    }

    // MARK: Scroll mode

    public partial void ShowScrollArea(Rect frame, int? index)
    {
        Begin(clear: true);
        scene.ScrollArea = (frame, index);
        Present();
    }

    // MARK: Search mode

    /// <remarks>The search bar goes on the display of the foreground window.</remarks>
    public partial void ShowSearch(string query, IReadOnlyList<HintItem> matches, int? focused, string labelPrefix, Rect? focusFrame)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(labelPrefix);
        Begin(clear: true);
        scene.FocusFrame = focusFrame;
        for (var index = 0; index < matches.Count; index++)
        {
            var item = matches[index];
            if (!item.Label.StartsWith(labelPrefix, StringComparison.Ordinal)) continue;
            scene.Add(item.Label, item.Point, focused: index == focused, typedCount: labelPrefix.Length);
        }
        var isEmpty = query.Length == 0;
        scene.SearchBar = new SearchBarState(
            isEmpty ? SearchPlaceholder : query,
            isEmpty,
            isEmpty ? null : MatchCountText(matches.Count),
            matches.Count > 0,
            Displays.ForegroundMonitor());
        Present();
    }

    public partial void ShowToast(string message)
    {
        ArgumentNullException.ThrowIfNull(message);
        VerifyUsable();
        toast ??= new ToastWindow();
        toast.Present(message);
    }

    public partial void Hide()
    {
        VerifyUsable();
        if (!isShowing) return;
        isShowing = false;
        scene.Clear();
        Redraw();
        var generation = ++visibilityGeneration;
        // The windows are hidden only after they have rendered empty. A layered window shows its last
        // frame again when it reappears, and that would flash the previous labels on the next activation.
        dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, () =>
        {
            if (isDisposed || isShowing || generation != visibilityGeneration) return;
            foreach (var window in windows) window.Hide();
            scene.Trim();
        });
    }

    public partial void Dispose()
    {
        if (isDisposed) return;
        isDisposed = true;
        SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;
        foreach (var window in windows) window.Close();
        windows.Clear();
        toast?.Dismiss();
        toast?.Close();
        toast = null;
    }

    // MARK: Windows

    private void VerifyUsable()
    {
        ObjectDisposedException.ThrowIf(isDisposed, this);
        dispatcher.VerifyAccess();
    }

    /// <summary>Gets the windows ready for drawing: on the first call after a hide, it also reads the displays and the pointer.</summary>
    private void Begin(bool clear)
    {
        VerifyUsable();
        scene.SetStyle(Style);
        if (!isShowing)
        {
            isShowing = true;
            visibilityGeneration++;
            scene.Clear();
            // Where the pointer is now; labels it would cover step aside for the whole session.
            scene.PointerTip = Displays.CursorPosition();
            RefreshDisplays();
        }
        if (clear) scene.Clear();
    }

    /// <summary>Shows every window above everything else and draws the scene.</summary>
    private void Present()
    {
        foreach (var window in windows)
        {
            if (!window.IsVisible) window.Show();
            window.BringToFront();
            window.Redraw();
        }
    }

    private void Redraw()
    {
        foreach (var window in windows) window.Redraw();
    }

    /// <summary>
    /// Matches the windows to the displays: one per display, each covering it exactly. Labels are laid out
    /// again, since a display's position or scale may have changed under them.
    /// </summary>
    private void RefreshDisplays()
    {
        var displays = Displays.Enumerate();
        if (displays.SequenceEqual(scene.Displays) && windows.Count == displays.Count) return;
        scene.SetDisplays(displays);
        while (windows.Count > displays.Count)
        {
            windows[^1].Close();
            windows.RemoveAt(windows.Count - 1);
        }
        for (var index = 0; index < displays.Count; index++)
        {
            if (index == windows.Count) windows.Add(new OverlayWindow(scene, index, ScheduleRefresh));
            windows[index].Place(displays[index].Bounds);
        }
    }

    // SystemEvents may raise this on its own thread.
    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        dispatcher.BeginInvoke(DispatcherPriority.Normal, ScheduleRefresh);

    /// <summary>
    /// Re-reads the displays soon, once however many notifications arrive. A display was added, removed,
    /// moved or rescaled; while hidden nothing needs doing, since the next activation reads them anyway.
    /// </summary>
    private void ScheduleRefresh()
    {
        if (refreshPending) return;
        refreshPending = true;
        dispatcher.BeginInvoke(DispatcherPriority.Normal, () =>
        {
            refreshPending = false;
            if (isDisposed || !isShowing) return;
            RefreshDisplays();
            Present();
        });
    }
}
