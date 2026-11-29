// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.Graphics.Dwm;
using global::Windows.Win32.UI.WindowsAndMessaging;
using Keyfari.Core;

namespace Keyfari.Accessibility;

/// <summary>
/// Reads what is needed about top-level windows from the window manager. None of these calls
/// waits for the window's application, so a hung application cannot stall them.
/// </summary>
internal static unsafe class TopLevelWindows
{
    public const string FrameHostClass = "ApplicationFrameWindow";
    public const string PrimaryTaskbarClass = "Shell_TrayWnd";
    public const string SecondaryTaskbarClass = "Shell_SecondaryTrayWnd";
    private const string CoreWindowClass = "Windows.UI.Core.CoreWindow";

    /// <summary>The desktop and the taskbars: always on screen, never windows to work in.</summary>
    private static readonly HashSet<string> ShellClasses = ["Progman", "WorkerW", PrimaryTaskbarClass, SecondaryTaskbarClass];

    /// <summary>
    /// Every top-level window, front to back. EnumWindows walks the window manager's z-order list;
    /// unlike a GetWindow(GW_HWNDNEXT) loop it cannot run forever when windows are reordered meanwhile.
    /// </summary>
    public static List<HWND> InZOrder()
    {
        var handles = new List<HWND>();
        WNDENUMPROC callback = (hwnd, _) =>
        {
            handles.Add(hwnd);
            return true;
        };
        PInvoke.EnumWindows(callback, default);
        GC.KeepAlive(callback);
        return handles;
    }

    public static bool IsShell(string className) => ShellClasses.Contains(className);

    public static string ClassName(HWND hwnd)
    {
        // Window class names are at most 256 characters.
        Span<char> buffer = stackalloc char[257];
        var length = PInvoke.GetClassName(hwnd, buffer);
        return length > 0 ? new string(buffer[..length]) : "";
    }

    public static string Title(HWND hwnd)
    {
        // For a window of another process this reads the text the window manager keeps,
        // without sending WM_GETTEXT, so it does not wait for the application.
        var length = PInvoke.GetWindowTextLength(hwnd);
        if (length <= 0) return "";
        // The title is only shown, so a very long one is cut.
        var buffer = new char[Math.Min(length, 1024) + 1];
        var copied = PInvoke.GetWindowText(hwnd, buffer);
        return copied > 0 ? new string(buffer, 0, copied) : "";
    }

    /// <summary>
    /// Windows on other virtual desktops, suspended packaged applications and hidden shell surfaces
    /// stay "visible" to the window manager but are cloaked by the compositor, so nothing of them shows.
    /// </summary>
    public static bool IsCloaked(HWND hwnd)
    {
        uint cloaked = 0;
        return PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_CLOAKED, &cloaked, sizeof(uint)).Succeeded
            && cloaked != 0;
    }

    /// <summary>
    /// The frame as drawn. GetWindowRect includes the invisible resize borders that Windows 10 and 11
    /// put around every window, so the compositor's extended frame bounds are preferred.
    /// Both are physical pixels in a process that is per-monitor DPI aware.
    /// </summary>
    public static Rect Frame(HWND hwnd)
    {
        RECT rect;
        if (PInvoke.DwmGetWindowAttribute(hwnd, DWMWINDOWATTRIBUTE.DWMWA_EXTENDED_FRAME_BOUNDS, &rect, (uint)sizeof(RECT)).Succeeded)
        {
            return ToRect(rect);
        }
        return PInvoke.GetWindowRect(hwnd, out rect) ? ToRect(rect) : Rect.Empty;
    }

    public static Rect ToRect(RECT rect) => new(rect.left, rect.top, rect.right - rect.left, rect.bottom - rect.top);

    public static WINDOW_EX_STYLE ExtendedStyle(HWND hwnd) =>
        (WINDOW_EX_STYLE)(uint)PInvoke.GetWindowLong(hwnd, WINDOW_LONG_PTR_INDEX.GWL_EXSTYLE);

    public static int ProcessOf(HWND hwnd)
    {
        PInvoke.GetWindowThreadProcessId(hwnd, out var processId);
        return (int)processId;
    }

    /// <summary>
    /// The process that draws the window. A packaged application's frame belongs to
    /// ApplicationFrameHost.exe, and the application draws into a CoreWindow child of it,
    /// so the child names the application. A suspended application has no such child; its
    /// frame then stays with the host.
    /// </summary>
    public static int OwningProcess(HWND hwnd, string className)
    {
        var hostProcess = ProcessOf(hwnd);
        if (className != FrameHostClass) return hostProcess;

        var appProcess = 0;
        WNDENUMPROC callback = (child, _) =>
        {
            var childProcess = ProcessOf(child);
            if (childProcess == hostProcess || ClassName(child) != CoreWindowClass) return true;
            appProcess = childProcess;
            return false;
        };
        PInvoke.EnumChildWindows(hwnd, callback, default);
        GC.KeepAlive(callback);
        return appProcess != 0 ? appProcess : hostProcess;
    }

    /// <summary>Whether the window shows on screen at all: visible, not minimized and not cloaked.</summary>
    public static bool IsShown(HWND hwnd) => PInvoke.IsWindowVisible(hwnd) && !PInvoke.IsIconic(hwnd) && !IsCloaked(hwnd);

    /// <summary>
    /// A layered window with WS_EX_TRANSPARENT lets clicks through and is drawn as an overlay
    /// (notifications of some games, screen annotation tools). It does not hide what is behind it from the pointer.
    /// </summary>
    public static bool IsClickThrough(WINDOW_EX_STYLE style) =>
        style.HasFlag(WINDOW_EX_STYLE.WS_EX_TRANSPARENT) && style.HasFlag(WINDOW_EX_STYLE.WS_EX_LAYERED);

    /// <summary>Whether the window covers what is behind it, for occlusion.</summary>
    public static bool IsOccluder(HWND hwnd, int ownProcess, out Rect frame)
    {
        frame = Rect.Empty;
        if (!IsShown(hwnd) || IsClickThrough(ExtendedStyle(hwnd))) return false;
        // Keyfari's own overlays sit above everything and must not hide the windows they label.
        if (ProcessOf(hwnd) == ownProcess) return false;
        frame = Frame(hwnd);
        return !frame.IsEmpty;
    }

    public static WindowInfo Describe(HWND hwnd, string className, Rect frame)
    {
        var processId = OwningProcess(hwnd, className);
        return new WindowInfo((nint)hwnd.Value, processId, Windows.AppIdOf(processId), frame, Title(hwnd));
    }

    /// <summary>The taskbar of the primary display first, then the others from left to right and top to bottom.</summary>
    public static List<HWND> Taskbars()
    {
        var result = new List<HWND>();
        var primary = PInvoke.FindWindowEx(HWND.Null, HWND.Null, PrimaryTaskbarClass, null);
        if (!primary.IsNull) result.Add(primary);

        var secondary = new List<(HWND Handle, Rect Frame)>();
        var previous = HWND.Null;
        // A display can hardly have more than one taskbar; the cap only guards against a changing list.
        for (var count = 0; count < 64; count++)
        {
            previous = PInvoke.FindWindowEx(HWND.Null, previous, SecondaryTaskbarClass, null);
            if (previous.IsNull) break;
            secondary.Add((previous, Frame(previous)));
        }
        result.AddRange(secondary.OrderBy(entry => entry.Frame.X).ThenBy(entry => entry.Frame.Y).Select(entry => entry.Handle));
        return result;
    }
}
