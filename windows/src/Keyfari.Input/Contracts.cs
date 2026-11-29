// SPDX-License-Identifier: GPL-3.0-only
// CONTRACT: the public signatures in this file are what Keyfari.Modes and Keyfari.App code against.
// Implementations may move into other files, but these signatures stay as they are.

using Keyfari.Core;

namespace Keyfari.Input;

/// <summary>
/// System-wide shortcuts registered with <c>RegisterHotKey</c> on a hidden message-only window.
/// Create and use it on the UI thread; handlers run on that thread.
/// </summary>
public sealed partial class GlobalHotkeys : IDisposable
{
    /// <summary>Registers a shortcut. Returns false when Windows rejects it, for example because another application owns it.</summary>
    public partial bool Register(Shortcut shortcut, Action handler);

    public partial void UnregisterAll();

    public partial void Dispose();
}

/// <summary>
/// Swallows the keyboard while a mode is active and reports each key, through a low-level keyboard hook
/// installed only for the duration of the mode. The hook callback only queues the key and returns at once,
/// because Windows silently removes a hook that is slow to answer. Handlers run on the thread that called
/// <see cref="Start"/>, which must have a dispatcher or a message loop.
/// </summary>
public sealed partial class KeyInterceptor : IDisposable
{
    /// <summary>When set, only these key codes are swallowed and reported; every other key reaches the application.</summary>
    public IReadOnlySet<ushort>? SwallowOnly { get; set; }

    /// <summary>Starts swallowing keys. Returns false when the hook could not be installed.</summary>
    /// <param name="keyDown">Each key that went down, with the modifiers held. Repeats have <see cref="KeyStroke.IsRepeat"/> set.</param>
    /// <param name="keyUp">The scan code of each key that went up.</param>
    public partial bool Start(Action<KeyStroke> keyDown, Action<ushort> keyUp);

    /// <summary>
    /// Stops reporting keys. The hook stays until every swallowed key has been released,
    /// so the target application never sees a key-up without its key-down.
    /// </summary>
    public partial void Stop();

    public partial void Dispose();
}

/// <summary>Posts synthesized mouse input with <c>SendInput</c>. Points are screen coordinates.</summary>
public static partial class MouseSynthesizer
{
    public static partial void Perform(ClickAction action, Point point);

    /// <summary>The second click of a double click whose first click was already posted.</summary>
    public static partial void SecondClick(Point point);

    /// <summary>Drags from one point to another: press, move across in steps, release.</summary>
    public static partial Task DragAsync(Point start, Point end);

    public static partial void Move(Point point);

    /// <summary>Where the pointer is, or null when Windows does not say.</summary>
    public static partial Point? PointerPosition();
}

/// <summary>Posts synthesized key presses. <see cref="KeyInterceptor"/> lets them through.</summary>
public static partial class KeySynthesizer
{
    /// <summary>Presses and releases one key with exactly these modifiers.</summary>
    public static partial void Press(ushort keyCode, Modifiers modifiers);
}

/// <summary>Posts wheel input that lands on whatever is under the pointer.</summary>
public sealed partial class ScrollSynthesizer : IDisposable
{
    /// <summary>Scrolls <paramref name="pixelsPerTick"/> in <paramref name="direction"/> sixty times a second until <see cref="Stop"/>.</summary>
    public partial void Start(ScrollDirection direction, int pixelsPerTick, bool reverseHorizontal, bool reverseVertical);

    /// <summary>Scrolls <paramref name="pixels"/> in total, spread over a few frames so the motion is visible.</summary>
    public partial void Scroll(ScrollDirection direction, int pixels, bool reverseHorizontal, bool reverseVertical);

    public partial void ScrollToTop();

    public partial void ScrollToBottom();

    public partial void Stop();

    public partial void Dispose();
}
