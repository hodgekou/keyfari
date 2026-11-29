// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;
using Windows.Win32;
using Windows.Win32.Foundation;
using Windows.Win32.UI.Input.KeyboardAndMouse;
using Windows.Win32.UI.WindowsAndMessaging;

namespace Keyfari.Input;

/// <remarks>
/// <para>
/// The hook runs on a thread of its own that does nothing but pump messages. Windows calls a
/// low-level hook through the message queue of the thread that installed it, and silently removes
/// a hook that misses <c>LowLevelHooksTimeout</c>; on the UI thread, any long layout pass or
/// UI Automation call would risk that, and the keyboard would stop being swallowed mid-mode.
/// </para>
/// <para>
/// <see cref="SwallowOnly"/> is read on the hook thread. Assign a new set instead of changing the
/// one already assigned.
/// </para>
/// </remarks>
public sealed partial class KeyInterceptor
{
    /// <summary>
    /// Windows starts repeating a held key at most a second after it went down and then repeats it
    /// several times a second. A key-down for a key that is still down after a longer silence is
    /// a new press whose key-up never arrived, for example because it was released on the secure
    /// desktop after Ctrl+Alt+Del; treating it as a repeat would swallow that key once more.
    /// </summary>
    private const uint StaleKeyMilliseconds = 2000;

    private readonly Lock gate = new();
    /// <summary>Keys that are down, as far as the hook has seen, with the time of their last key-down.</summary>
    private readonly Dictionary<ushort, uint> pressed = [];
    /// <summary>Keys whose key-down was swallowed and whose key-up is still to come.</summary>
    private readonly HashSet<ushort> swallowed = [];
    private HookThread? hook;
    private bool isActive;
    private SynchronizationContext? context;
    private Action<KeyStroke>? onKeyDown;
    private Action<ushort>? onKeyUp;
    /// <summary>Changed by every Start and Stop, so keys queued before them are dropped.</summary>
    private int generation;

    public partial bool Start(Action<KeyStroke> keyDown, Action<ushort> keyUp)
    {
        ArgumentNullException.ThrowIfNull(keyDown);
        ArgumentNullException.ThrowIfNull(keyUp);
        var current = SynchronizationContext.Current
            ?? throw new InvalidOperationException("KeyInterceptor.Start needs a thread with a dispatcher or a message loop.");

        // The modifiers of the shortcut that started the mode may still be down, and every key the user
        // types from now on is swallowed, so letting go of them would be a bare tap; see SyntheticEvent.AddMask.
        SyntheticEvent.MaskHeldAltOrWin();

        HookThread newHook;
        lock (gate)
        {
            SwallowOnly = null;
            context = current;
            onKeyDown = keyDown;
            onKeyUp = keyUp;
            generation++;
            isActive = true;
            if (hook is not null) return true; // Still draining the last mode: the hook is in place.

            pressed.Clear();
            swallowed.Clear();
            RecordKeysHeldNow();
            newHook = new HookThread(this);
            hook = newHook;
        }

        if (newHook.Install()) return true;
        lock (gate)
        {
            if (hook == newHook) hook = null;
            isActive = false;
            onKeyDown = null;
            onKeyUp = null;
            context = null;
            generation++;
        }
        return false;
    }

    public partial void Stop()
    {
        lock (gate)
        {
            SwallowOnly = null;
            onKeyDown = null;
            onKeyUp = null;
            generation++;
            if (!isActive) return;
            isActive = false;
            if (swallowed.Count == 0) RemoveHook();
        }
    }

    /// <summary>Removes the hook at once. Keys still held reach the application when they go up.</summary>
    public partial void Dispose()
    {
        Stop();
        lock (gate)
        {
            RemoveHook();
            swallowed.Clear();
        }
    }

    /// <summary>
    /// Keys held when the mode starts, typically the shortcut that started it. Their repeats are
    /// swallowed, and their key-ups go to the application that saw them go down.
    /// </summary>
    private void RecordKeysHeldNow()
    {
        var now = unchecked((uint)Environment.TickCount);
        for (var virtualKey = 0x07; virtualKey <= 0xFE; virtualKey++)
        {
            // The generic Shift, Ctrl and Alt duplicate their left and right variants.
            if (virtualKey is (int)VIRTUAL_KEY.VK_SHIFT or (int)VIRTUAL_KEY.VK_CONTROL or (int)VIRTUAL_KEY.VK_MENU) continue;
            if (PInvoke.GetAsyncKeyState(virtualKey) >= 0) continue;
            if (KeyCodeOfVirtualKey((uint)virtualKey) is { } keyCode) pressed[keyCode] = now;
        }
    }

    /// <summary>Called on the hook thread, under the lock. Returns true to swallow the key.</summary>
    private bool KeyDown(ushort keyCode, uint time)
    {
        var isRepeat = pressed.TryGetValue(keyCode, out var last) && unchecked(time - last) < StaleKeyMilliseconds;
        pressed[keyCode] = time;

        if (swallowed.Contains(keyCode))
        {
            if (isRepeat)
            {
                if (isActive && IsReported(keyCode)) Report(keyCode, isRepeat: true);
                return true;
            }
            swallowed.Remove(keyCode);
        }

        if (!isActive)
        {
            // Only repeats of keys already swallowed are still ours.
            RemoveHookIfDrained();
            return false;
        }

        if (!IsReported(keyCode)) return false;

        // A key that went down before the mode started, or while it let keys through.
        // Its key-up belongs to the application, so its repeats are swallowed but not reported.
        if (isRepeat) return true;

        swallowed.Add(keyCode);
        Report(keyCode, isRepeat: false);
        return true;
    }

    /// <summary>Called on the hook thread, under the lock. Returns true to swallow the key.</summary>
    private bool KeyUp(ushort keyCode)
    {
        pressed.Remove(keyCode);
        // A key whose key-down the application saw gets its key-up too.
        if (!swallowed.Remove(keyCode)) return false;

        if (isActive && ModifierKeys.Of(keyCode) == Modifiers.None && onKeyUp is { } handler)
        {
            Post(handler, keyCode);
        }
        RemoveHookIfDrained();
        return true;
    }

    /// <summary>Whether the mode wants this key: all of them unless <see cref="SwallowOnly"/> says otherwise.</summary>
    private bool IsReported(ushort keyCode) => SwallowOnly is not { } only || only.Contains(keyCode);

    /// <summary>Queues a key-down for the mode. Modifier keys are swallowed but, as on macOS, not reported.</summary>
    private void Report(ushort keyCode, bool isRepeat)
    {
        if (ModifierKeys.Of(keyCode) != Modifiers.None || onKeyDown is not { } handler) return;
        Post(handler, new KeyStroke(keyCode, CurrentModifiers(), isRepeat));
    }

    private void Post<T>(Action<T> handler, T value)
    {
        if (context is null) return;
        var posted = generation;
        context.Post(_ =>
        {
            // Read on the UI thread, which is also where Start and Stop change it.
            if (posted == Volatile.Read(ref generation)) handler(value);
        }, null);
    }

    private Modifiers CurrentModifiers()
    {
        var modifiers = Modifiers.None;
        foreach (var keyCode in pressed.Keys) modifiers |= ModifierKeys.Of(keyCode);
        return modifiers;
    }

    private void RemoveHookIfDrained()
    {
        if (!isActive && swallowed.Count == 0) RemoveHook();
    }

    private void RemoveHook()
    {
        hook?.Quit();
        hook = null;
    }

    /// <summary>Called on the hook thread for every key event. Returns true to swallow it.</summary>
    private bool Handle(HookThread source, in KBDLLHOOKSTRUCT key, uint message)
    {
        // Keys this app synthesized belong to the focused application, not the active mode.
        if (SyntheticEvent.IsOurs(key)) return false;
        var isUp = message is PInvoke.WM_KEYUP or PInvoke.WM_SYSKEYUP;
        var keyCode = KeyCodeOf(key);

        lock (gate)
        {
            // A hook on its way out, while its replacement is already installed.
            if (source != hook) return false;

            if (keyCode is null) return false;
            if (keyCode is ModifierKeys.FakeLeftShift or ModifierKeys.FakeRightShift)
            {
                // Follow the navigation key they wrap, without counting them as a Shift press.
                return isActive && IsReported(ModifierKeys.LeftShift);
            }
            return isUp ? KeyUp(keyCode.Value) : KeyDown(keyCode.Value, key.time);
        }
    }

    private static ushort? KeyCodeOf(in KBDLLHOOKSTRUCT key)
    {
        // Bits above the low byte mark keys synthesized by the layout, such as the Ctrl that AltGr sends.
        var scanCode = (ushort)(key.scanCode & 0xFF);
        if (scanCode == 0) return KeyCodeOfVirtualKey(key.vkCode);
        return (key.flags & KBDLLHOOKSTRUCT_FLAGS.LLKHF_EXTENDED) != 0 ? (ushort)(KeyCode.ExtendedFlag | scanCode) : scanCode;
    }

    /// <summary>For input that carries only a virtual key, as some on-screen keyboards and remote tools send.</summary>
    private static ushort? KeyCodeOfVirtualKey(uint virtualKey)
    {
        // MAPVK_VK_TO_VSC_EX puts the 0xE0 prefix of an extended key in the high byte, the same form as KeyCode.
        var scanCode = PInvoke.MapVirtualKey(virtualKey, MAP_VIRTUAL_KEY_TYPE.MAPVK_VK_TO_VSC_EX);
        if ((scanCode & 0xFF) == 0) return null;
        return (scanCode & 0xFF00) == 0xE000 ? (ushort)scanCode : (ushort)(scanCode & 0xFF);
    }

    /// <summary>A thread that owns one <c>WH_KEYBOARD_LL</c> hook and pumps messages until told to quit.</summary>
    private sealed class HookThread
    {
        private readonly KeyInterceptor owner;
        /// <summary>
        /// Windows holds only a native pointer to this delegate; the field and the KeepAlive at the end
        /// of <see cref="Run"/> keep it alive for as long as the hook is installed.
        /// </summary>
        private readonly HOOKPROC procedure;
        private readonly Thread thread;
        private readonly ManualResetEventSlim installed = new();
        private uint threadId;
        private bool isInstalled;

        public HookThread(KeyInterceptor owner)
        {
            this.owner = owner;
            procedure = Callback;
            thread = new Thread(Run)
            {
                Name = "Keyfari keyboard hook",
                IsBackground = true,
                Priority = ThreadPriority.AboveNormal,
            };
        }

        /// <summary>Starts the thread and waits for the hook. Returns false when Windows refused it.</summary>
        public bool Install()
        {
            thread.Start();
            installed.Wait();
            installed.Dispose();
            return isInstalled;
        }

        /// <summary>Ends the message loop, which removes the hook. Safe to call from any thread.</summary>
        public void Quit()
        {
            if (threadId == PInvoke.GetCurrentThreadId())
            {
                PInvoke.PostQuitMessage(0);
            }
            else
            {
                PInvoke.PostThreadMessage(threadId, PInvoke.WM_QUIT, 0, 0);
            }
        }

        private void Run()
        {
            threadId = PInvoke.GetCurrentThreadId();
            // Creates the message queue before anyone can post WM_QUIT to it.
            PInvoke.PeekMessage(out _, default, 0, 0, PEEK_MESSAGE_REMOVE_TYPE.PM_NOREMOVE);

            using var handle = PInvoke.SetWindowsHookEx(
                WINDOWS_HOOK_ID.WH_KEYBOARD_LL, procedure, PInvoke.GetModuleHandle((string?)null), 0);
            isInstalled = !handle.IsInvalid;
            installed.Set();
            if (!isInstalled) return;

            // Nothing to dispatch: Windows calls the hook from inside GetMessage.
            while (PInvoke.GetMessage(out _, default, 0, 0).Value > 0)
            {
            }
            GC.KeepAlive(procedure);
        }

        private unsafe LRESULT Callback(int code, WPARAM wParam, LPARAM lParam)
        {
            if (code >= 0)
            {
                try
                {
                    var key = (KBDLLHOOKSTRUCT*)lParam.Value;
                    if (owner.Handle(this, *key, (uint)wParam.Value)) return (LRESULT)1;
                }
                catch (Exception)
                {
                    // An exception thrown back into Windows ends the process; letting the key through is safer.
                }
            }
            return PInvoke.CallNextHookEx(default(HHOOK), code, wParam, lParam);
        }
    }
}
