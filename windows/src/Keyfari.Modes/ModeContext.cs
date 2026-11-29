// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;
using Keyfari.Core;
using Keyfari.Input;
using Keyfari.Overlay;

namespace Keyfari.Modes;

/// <summary>What a mode acts on.</summary>
/// <param name="Window">The focused window, or null when none has the focus, as on the desktop.</param>
/// <param name="AppId">The application of <paramref name="Window"/>; empty without one.</param>
internal sealed record ModeTarget(WindowInfo? Window, string AppId);

/// <summary>One activation of a mode.</summary>
internal interface IModeController
{
    /// <summary>Returns false when the keyboard could not be intercepted, in which case nothing was started.</summary>
    bool Start();

    /// <summary>Ends the mode. Calling it again does nothing.</summary>
    void Stop();
}

/// <summary>What the coordinator hands each mode for one activation. Everything is used on the UI thread.</summary>
internal sealed class ModeContext(
    IModeHost host,
    Settings settings,
    OverlayController overlay,
    KeyInterceptor interceptor,
    ElementQuery query,
    VisionAugmenter? vision,
    ITransliterator? transliterator,
    Func<ModeTarget?> target,
    Func<KeyStroke, bool> onShortcut,
    Action<ElementSnapshot, string, ClickAction> rememberClick,
    Action<IModeController> onExit)
{
    public IModeHost Host { get; } = host;

    /// <summary>The settings in force for the application the mode started in.</summary>
    public Settings Settings { get; } = settings;

    public OverlayController Overlay { get; } = overlay;
    public KeyInterceptor Interceptor { get; } = interceptor;
    public ElementQuery Query { get; } = query;

    /// <summary>Adds on-screen text after the first labels are shown; null when text recognition is unavailable.</summary>
    public VisionAugmenter? Vision { get; } = vision;

    public ITransliterator? Transliterator { get; } = transliterator;

    /// <summary>The window to act on now, or null when no mode may act on it.</summary>
    public Func<ModeTarget?> Target { get; } = target;

    /// <summary>
    /// While a mode is active its keyboard hook sees the global shortcuts before Windows does,
    /// so they are recognised here. Returns true when the key stroke was a shortcut.
    /// </summary>
    public Func<KeyStroke, bool> OnShortcut { get; } = onShortcut;

    /// <summary>Keeps the click, so the repeat shortcut can make it again.</summary>
    public Action<ElementSnapshot, string, ClickAction> RememberClick { get; } = rememberClick;

    /// <summary>Tells the coordinator the mode ended.</summary>
    public Action<IModeController> OnExit { get; } = onExit;

    public void Warn()
    {
        if (Settings.WarningSoundEnabled) Host.PlayWarningSound();
    }

    /// <summary>Says why nothing was clicked: the warning sound, if switched on, and a toast.</summary>
    public void Refuse(string english)
    {
        Warn();
        Overlay.ShowToast(Localizer.Text(english, Host.Language));
    }

    public void Succeed(int clickCount)
    {
        if (Settings.SuccessSoundEnabled && clickCount > 0) Host.PlaySuccessSound();
    }

    public void RecordClick(string appId, int clicks, bool isNewAction) => Host.RecordUsage(appId, clicks, isNewAction);
}
