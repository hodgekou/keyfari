// SPDX-License-Identifier: GPL-3.0-only

using global::Windows.Win32;
using global::Windows.Win32.Foundation;
using global::Windows.Win32.UI.Input.KeyboardAndMouse;
using global::Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Accessibility;

public static unsafe partial class Windows
{
    /// <summary>
    /// Windows lets a process take the foreground only in a few situations, mainly when it
    /// received the last input event; otherwise SetForegroundWindow just flashes the taskbar
    /// button. Keyfari's own key presses were swallowed by its keyboard hook, so it usually does
    /// not qualify. Two steps, each checked by reading the foreground window back:
    ///
    /// 1. Send an empty mouse input: no movement, no button. Keyfari then sent the last input
    ///    event, which lifts the lock, and nothing reaches any application. PowerToys switches
    ///    windows the same way. The often-quoted trick of pressing Alt is avoided because the
    ///    Alt release lands in the newly activated window and opens its menu bar.
    /// 2. Attach to the input queue of the foreground thread for the duration of the call: a
    ///    thread that shares the foreground thread's input state may change the foreground.
    ///    This is skipped when the foreground window is hung, because sharing input state
    ///    with a hung thread can block this one.
    /// </summary>
    public static partial bool BringToFront(nint window)
    {
        var hwnd = new HWND(window);
        if (!PInvoke.IsWindow(hwnd)) return false;
        if (PInvoke.IsIconic(hwnd)) PInvoke.ShowWindow(hwnd, SHOW_WINDOW_CMD.SW_RESTORE);
        if (PInvoke.GetForegroundWindow() == hwnd) return true;

        INPUT input = default;
        input.type = INPUT_TYPE.INPUT_MOUSE;
        PInvoke.SendInput([input], sizeof(INPUT));
        if (PInvoke.SetForegroundWindow(hwnd) && PInvoke.GetForegroundWindow() == hwnd) return true;

        var foreground = PInvoke.GetForegroundWindow();
        if (foreground.IsNull || PInvoke.IsHungAppWindow(foreground)) return false;
        var foregroundThread = PInvoke.GetWindowThreadProcessId(foreground, out _);
        var ownThread = PInvoke.GetCurrentThreadId();
        if (foregroundThread == 0 || foregroundThread == ownThread) return false;

        if (!PInvoke.AttachThreadInput(ownThread, foregroundThread, true)) return false;
        try
        {
            PInvoke.BringWindowToTop(hwnd);
            PInvoke.SetForegroundWindow(hwnd);
        }
        finally
        {
            PInvoke.AttachThreadInput(ownThread, foregroundThread, false);
        }
        return PInvoke.GetForegroundWindow() == hwnd;
    }
}
