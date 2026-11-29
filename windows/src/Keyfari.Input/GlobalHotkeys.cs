// SPDX-License-Identifier: GPL-3.0-only

using System.ComponentModel;
using System.Runtime.InteropServices;
using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Input;

public sealed partial class GlobalHotkeys
{
    /// <summary>Windows reserves the identifiers above this one for shared DLLs.</summary>
    private const int LastId = 0xBFFF;

    private static int classCount;

    /// <summary>The window class holds only a native pointer to this delegate, so the field keeps it alive.</summary>
    private readonly WNDPROC windowProcedure;
    private readonly string className;
    private readonly HINSTANCE instance;
    private readonly HWND window;
    private readonly SynchronizationContext? context;
    private readonly Dictionary<int, (Shortcut Shortcut, Action Handler)> handlers = [];
    private int nextId = 1;
    private bool isDisposed;

    /// <summary>
    /// Creates the hidden message-only window that receives <c>WM_HOTKEY</c>. A WPF dispatcher
    /// dispatches every message of its thread, so the window needs no message loop of its own.
    /// </summary>
    public unsafe GlobalHotkeys()
    {
        context = SynchronizationContext.Current;
        windowProcedure = WindowProcedure;
        className = $"Keyfari.GlobalHotkeys.{Environment.ProcessId}.{Interlocked.Increment(ref classCount)}";
        instance = PInvoke.GetModuleHandle((PCWSTR)null);

        fixed (char* name = className)
        {
            var windowClass = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = windowProcedure,
                hInstance = instance,
                lpszClassName = name,
            };
            if (PInvoke.RegisterClassEx(windowClass) == 0) throw new Win32Exception();

            window = PInvoke.CreateWindowEx(0, name, null, 0, 0, 0, 0, 0, HWND.HWND_MESSAGE, default, instance, null);
        }
        if (window.IsNull)
        {
            var error = new Win32Exception();
            UnregisterClass();
            throw error;
        }
    }

    public partial bool Register(Shortcut shortcut, Action handler)
    {
        ArgumentNullException.ThrowIfNull(handler);
        ObjectDisposedException.ThrowIf(isDisposed, this);
        // A shortcut without Ctrl, Alt or Win would take a key away from typing everywhere.
        if (!shortcut.IsUsable || nextId > LastId) return false;
        if (VirtualKeyOf(shortcut.KeyCode) is not { } virtualKey) return false;

        var flags = HOT_KEY_MODIFIERS.MOD_NOREPEAT;
        if (shortcut.Modifiers.HasFlag(Modifiers.Shift)) flags |= HOT_KEY_MODIFIERS.MOD_SHIFT;
        if (shortcut.Modifiers.HasFlag(Modifiers.Control)) flags |= HOT_KEY_MODIFIERS.MOD_CONTROL;
        if (shortcut.Modifiers.HasFlag(Modifiers.Alt)) flags |= HOT_KEY_MODIFIERS.MOD_ALT;
        if (shortcut.Modifiers.HasFlag(Modifiers.Win)) flags |= HOT_KEY_MODIFIERS.MOD_WIN;

        var id = nextId;
        if (!PInvoke.RegisterHotKey(window, id, flags, virtualKey)) return false;
        nextId++;
        handlers[id] = (shortcut, handler);
        return true;
    }

    public partial void UnregisterAll()
    {
        if (isDisposed) return;
        foreach (var id in handlers.Keys) PInvoke.UnregisterHotKey(window, id);
        handlers.Clear();
        nextId = 1;
    }

    /// <summary>Call on the thread that created this object: only that thread can destroy the window.</summary>
    public partial void Dispose()
    {
        if (isDisposed) return;
        UnregisterAll();
        isDisposed = true;
        PInvoke.DestroyWindow(window);
        UnregisterClass();
    }

    private unsafe void UnregisterClass()
    {
        fixed (char* name = className) PInvoke.UnregisterClass(name, instance);
    }

    /// <summary>
    /// The virtual key Windows produces for a scan code. <c>RegisterHotKey</c> matches virtual keys,
    /// so the mapping goes through the keyboard layout of this thread at registration time.
    /// </summary>
    private static uint? VirtualKeyOf(ushort keyCode)
    {
        // Only plain scan codes and ones with the 0xE0 prefix are keys.
        var prefix = keyCode & 0xFF00;
        if ((prefix != 0 && prefix != KeyCode.ExtendedFlag) || (keyCode & 0xFF) == 0) return null;
        // MAPVK_VSC_TO_VK_EX takes the 0xE0 prefix in the high byte, the same form as KeyCode.
        var virtualKey = PInvoke.MapVirtualKey(keyCode, MAP_VIRTUAL_KEY_TYPE.MAPVK_VSC_TO_VK_EX);
        return virtualKey == 0 ? null : virtualKey;
    }

    private LRESULT WindowProcedure(HWND hwnd, uint message, WPARAM wParam, LPARAM lParam)
    {
        if (message != PInvoke.WM_HOTKEY || !handlers.TryGetValue((int)wParam.Value, out var entry))
        {
            return PInvoke.DefWindowProc(hwnd, message, wParam, lParam);
        }

        // The user still holds the modifiers; see SyntheticEvent.AddMask.
        if ((entry.Shortcut.Modifiers & (Modifiers.Alt | Modifiers.Win)) != 0) SyntheticEvent.MaskHeldAltOrWin();

        // An exception thrown out of a window procedure ends the process. Posting runs the handler
        // from the dispatcher instead, where unhandled exceptions are reported the usual way.
        if (context is not null)
        {
            context.Post(static state => ((Action)state!)(), entry.Handler);
        }
        else
        {
            entry.Handler();
        }
        return (LRESULT)0;
    }
}
