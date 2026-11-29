// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>
/// Records a shortcut for the recorder buttons of one window, one recorder at a time.
/// </summary>
/// <remarks>
/// The keys are read from the window messages rather than from WPF's key events, because the
/// shortcuts are stored as scan codes and WPF does not pass those on. Bits 16–23 of a key
/// message carry the scan code and bit 24 marks the keys that send the 0xE0 prefix.
/// </remarks>
internal sealed class ShortcutCapture : IDisposable
{
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_CHAR = 0x0102;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int WM_SYSCHAR = 0x0106;

    /// <summary>Shift, Ctrl, Alt and the Windows keys, left and right. They are held, not recorded.</summary>
    private static readonly HashSet<ushort> ModifierKeys =
    [
        0x2A, 0x36, 0x1D, 0xE01D, 0x38, 0xE038, 0xE05B, 0xE05C,
        // The prefix some keyboards send before the arrows and the navigation keys.
        0xE02A, 0xE036,
    ];

    private readonly Window window;
    private HwndSource? source;
    private Action<Shortcut>? onRecorded;
    /// <summary>
    /// After a shortcut is recorded, the keys are still held. Their release would reach the
    /// window, and releasing Alt alone opens the window menu, so it is swallowed too.
    /// </summary>
    private bool swallowUntilReleased;

    public ShortcutCapture(Window window)
    {
        this.window = window;
        window.SourceInitialized += (_, _) =>
        {
            source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
            source?.AddHook(Hook);
        };
        // A recording left running while the user is elsewhere would catch the next key in this window by surprise.
        window.Deactivated += (_, _) => Stop();
    }

    /// <summary>The recorder that is recording, or null.</summary>
    public object? ActiveRecorder { get; private set; }

    /// <summary>Raised when recording starts or stops, so the buttons can show it.</summary>
    public event Action? StateChanged;

    public void Start(object recorder, Action<Shortcut> recorded)
    {
        Stop();
        ActiveRecorder = recorder;
        onRecorded = recorded;
        StateChanged?.Invoke();
    }

    public void Stop()
    {
        if (ActiveRecorder is null) return;
        ActiveRecorder = null;
        onRecorded = null;
        StateChanged?.Invoke();
    }

    private nint Hook(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (ActiveRecorder is null)
        {
            if (swallowUntilReleased && message is WM_KEYUP or WM_SYSKEYUP or WM_CHAR or WM_SYSCHAR)
            {
                handled = true;
                if (message is WM_KEYUP or WM_SYSKEYUP && CurrentModifiers() == Modifiers.None) swallowUntilReleased = false;
            }
            return 0;
        }

        switch (message)
        {
            case WM_KEYDOWN or WM_SYSKEYDOWN:
                handled = true;
                var code = ScanCode(lParam);
                if (code == 0 || ModifierKeys.Contains(code)) return 0;
                var modifiers = CurrentModifiers();
                var callback = onRecorded;
                Stop();
                swallowUntilReleased = true;
                // Esc on its own cancels, as on macOS.
                if (code == KeyCode.Escape && modifiers == Modifiers.None) return 0;
                callback?.Invoke(new Shortcut(code, modifiers));
                return 0;
            case WM_KEYUP or WM_SYSKEYUP or WM_CHAR or WM_SYSCHAR:
                // Typed characters must not reach a text field, and a lone Alt must not open the window menu.
                handled = true;
                return 0;
            default:
                return 0;
        }
    }

    private static ushort ScanCode(nint lParam)
    {
        var bits = (long)lParam;
        var scan = (ushort)((bits >> 16) & 0xFF);
        var extended = ((bits >> 24) & 1) != 0;
        return extended ? (ushort)(KeyCode.ExtendedFlag | scan) : scan;
    }

    private static Modifiers CurrentModifiers()
    {
        var modifiers = Modifiers.None;
        if (Keyboard.IsKeyDown(Key.LeftShift) || Keyboard.IsKeyDown(Key.RightShift)) modifiers |= Modifiers.Shift;
        if (Keyboard.IsKeyDown(Key.LeftCtrl) || Keyboard.IsKeyDown(Key.RightCtrl)) modifiers |= Modifiers.Control;
        if (Keyboard.IsKeyDown(Key.LeftAlt) || Keyboard.IsKeyDown(Key.RightAlt)) modifiers |= Modifiers.Alt;
        if (Keyboard.IsKeyDown(Key.LWin) || Keyboard.IsKeyDown(Key.RWin)) modifiers |= Modifiers.Win;
        return modifiers;
    }

    public void Dispose()
    {
        Stop();
        source?.RemoveHook(Hook);
        source = null;
    }
}
