// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Accessibility;
using Keyfari.Core;
using Keyfari.Input;
using Keyfari.Overlay;
using Keyfari.Vision;
using TopLevelWindows = Keyfari.Accessibility.Windows;

namespace Keyfari.Modes;

public sealed partial class ModeCoordinator
{
    private enum Mode
    {
        Hint,
        Search,
        Scroll,
    }

    /// <summary>What a global shortcut triggers.</summary>
    private enum Command
    {
        Hint,
        Search,
        Scroll,
        PreviousDesktop,
        NextDesktop,
        RepeatClick,
    }

    private readonly record struct Binding(Command Command, Shortcut Shortcut);

    /// <summary>Why a mode does not start, and what to tell the user when they would otherwise not know.</summary>
    private sealed record Refusal(string Reason, string? Message = null);

    // The constructor is fixed by the contract, so everything is set up by field initializers, which
    // run on the thread that calls it: the UI thread.

    /// <summary>
    /// The UI thread's context. Every await in the modes resumes on it, because every mode starts
    /// from a shortcut or a key handler, which run on that thread.
    /// </summary>
    private SynchronizationContext? uiContext = SynchronizationContext.Current;
    private readonly GlobalHotkeys hotkeys = new();
    private readonly OverlayController overlay = new();
    private readonly KeyInterceptor interceptor = new();
    private readonly ElementQuery query = new();
    private readonly CachingTransliterator transliterator = new(new IcuTransliterator());

    /// <summary>The global shortcuts, from the settings in force.</summary>
    private List<Binding> bindings = [];
    private List<Shortcut> refused = [];
    /// <summary>The last click made through a label, for the shortcut that repeats it. Kept in memory only.</summary>
    private LastClick? lastClick;
    private CancellationTokenSource? repeatCancellation;
    private (Mode Mode, IModeController Controller)? active;
    /// <summary>Whether the screen reader flag is set because compatibility mode is on for every application.</summary>
    private bool holdsGeneralFlag;
    /// <summary>Whether the screen reader flag is set only for the active mode, because its application asks for it.</summary>
    private bool holdsModeFlag;
    private bool hasWarmedUpRecognition;
    private bool isDisposed;

    public partial IReadOnlyList<Shortcut> ApplySettings()
    {
        ObjectDisposedException.ThrowIf(isDisposed, this);
        uiContext ??= SynchronizationContext.Current;
        var settings = host.Settings;
        ApplyCompatibilityFlag(settings);
        WarmUpRecognition();

        var wanted = WantedBindings(settings);
        // A shortcut another application owned may be free by now, so a refusal is worth another try.
        if (wanted.SequenceEqual(bindings) && refused.Count == 0) return [];

        hotkeys.UnregisterAll();
        bindings = wanted;
        refused = [];
        foreach (var binding in wanted)
        {
            var command = binding.Command;
            if (hotkeys.Register(binding.Shortcut, () => Run(command)))
            {
                Log.Notice("mode", $"Registered {binding.Shortcut.DisplayString}");
            }
            else
            {
                Log.Notice("mode", $"Could not register {binding.Shortcut.DisplayString}; another application may own it");
                refused.Add(binding.Shortcut);
            }
        }
        return [.. refused];
    }

    public partial void Cancel()
    {
        repeatCancellation?.Cancel();
        repeatCancellation = null;
        active?.Controller.Stop();
    }

    public partial void Dispose()
    {
        if (isDisposed) return;
        // Each step runs even when one before it fails: a keyboard hook or a system-wide flag left
        // behind would outlive the application.
        Safely.Run("Ending the active mode", Cancel);
        isDisposed = true;
        Safely.Run("Releasing the shortcuts", hotkeys.Dispose);
        Safely.Run("Releasing the keyboard", interceptor.Dispose);
        Safely.Run("Closing the overlay", overlay.Dispose);
        Safely.Run("Closing the element query", query.Dispose);
        holdsGeneralFlag = false;
        holdsModeFlag = false;
        Safely.Run("Clearing the screen reader flag", ScreenReaderFlag.RestoreIfSet);
    }

    private static List<Binding> WantedBindings(Settings settings)
    {
        var wanted = new List<Binding>
        {
            new(Command.Hint, settings.HintShortcut),
            new(Command.Search, settings.SearchShortcut),
            new(Command.Scroll, settings.ScrollShortcut),
        };
        // Keyfari changes desktops by pressing the system's shortcut. Owning the same keys would
        // catch that press, and Windows handles them already.
        Shortcut[] systemShortcuts = [DesktopSwitcher.Previous, DesktopSwitcher.Next];
        void AddUnlessSystem(Command command, Shortcut? shortcut)
        {
            if (shortcut is not { } value) return;
            if (systemShortcuts.Contains(value))
            {
                Log.Notice("mode", $"Leaving {value.DisplayString} to Windows");
                return;
            }
            wanted.Add(new Binding(command, value));
        }
        AddUnlessSystem(Command.PreviousDesktop, settings.PreviousDesktopShortcut);
        AddUnlessSystem(Command.NextDesktop, settings.NextDesktopShortcut);
        AddUnlessSystem(Command.RepeatClick, settings.RepeatClickShortcut);
        return wanted;
    }

    /// <summary>Runs what a shortcut stands for. Called on the UI thread, from a hotkey or a key handler.</summary>
    private void Run(Command command)
    {
        if (isDisposed) return;
        // The handlers run on the UI thread; make sure the awaits in the modes come back to it.
        if (SynchronizationContext.Current is null && uiContext is not null) SynchronizationContext.SetSynchronizationContext(uiContext);
        try
        {
            switch (command)
            {
                case Command.Hint:
                    Toggle(Mode.Hint);
                    break;
                case Command.Search:
                    Toggle(Mode.Search);
                    break;
                case Command.Scroll:
                    Toggle(Mode.Scroll);
                    break;
                case Command.PreviousDesktop:
                case Command.NextDesktop:
                    // Labels drawn for this desktop mean nothing on the next one, and neither does a
                    // repeated click that is still looking for its element.
                    active?.Controller.Stop();
                    repeatCancellation?.Cancel();
                    DesktopSwitcher.Switch(next: command == Command.NextDesktop);
                    break;
                case Command.RepeatClick:
                    active?.Controller.Stop();
                    RepeatLastClick();
                    break;
            }
        }
        catch (Exception exception)
        {
            // An exception here would reach the message loop and end the application.
            Log.Error("mode", "Running a shortcut failed", exception);
            Safely.Run("Ending the mode after a failure", () => active?.Controller.Stop());
        }
    }

    /// <summary>Activates <paramref name="mode"/>, or leaves it when it is already active. Another active mode is replaced.</summary>
    private void Toggle(Mode mode)
    {
        // A repeated click still looking for its element must not land on top of a new mode.
        repeatCancellation?.Cancel();
        if (active is { } current)
        {
            current.Controller.Stop();
            if (current.Mode == mode) return;
        }
        Activate(mode);
    }

    private void Activate(Mode mode)
    {
        var needsWindow = mode == Mode.Scroll;
        if (CurrentTarget(needsWindow, out var refusal) is not { } target)
        {
            Refuse(refusal);
            return;
        }

        // The application in front may do some things its own way.
        var settings = host.Settings.ResolvedFor(target.AppId.Length > 0 ? target.AppId : null);
        BeginCompatibility(settings);

        if (mode != Mode.Scroll) ApplyStyle(settings);
        var context = new ModeContext(
            host,
            settings,
            overlay,
            interceptor,
            query,
            mode == Mode.Scroll ? null : VisionAugmenter.CreateIfAvailable(),
            transliterator,
            target: () => CurrentTargetForRunningMode(needsWindow),
            onShortcut: HandleShortcut,
            rememberClick: RememberClick,
            onExit: OnExit);
        IModeController controller = mode switch
        {
            Mode.Hint => new HintModeController(context),
            Mode.Search => new SearchModeController(context),
            _ => new ScrollModeController(context, target.Window!),
        };

        // Active before it starts: a mode that finds nothing to do may end inside Start.
        active = (mode, controller);
        bool started;
        try
        {
            started = controller.Start();
        }
        catch (Exception exception)
        {
            Log.Error("mode", "Starting a mode failed", exception);
            Safely.Run("Ending the mode after a failure", controller.Stop);
            started = false;
        }
        if (started) return;
        if (active is { } current && ReferenceEquals(current.Controller, controller)) active = null;
        EndCompatibility();
        Refuse(new Refusal("the keyboard could not be intercepted"));
    }

    private void OnExit(IModeController controller)
    {
        if (active is { } current && ReferenceEquals(current.Controller, controller)) active = null;
        EndCompatibility();
    }

    private void RememberClick(ElementSnapshot element, string appId, ClickAction action)
    {
        // A click that cannot be repeated leaves the earlier one in place.
        if (LastClick.Create(element, appId, action) is { } click) lastClick = click;
    }

    /// <summary>
    /// Recognises the global shortcuts while a mode's keyboard hook has them. Returns true when the
    /// key stroke was one. The command runs once the key handler has returned, so a mode is never
    /// stopped and another started from inside the keyboard hook's own callback.
    /// </summary>
    private bool HandleShortcut(KeyStroke stroke)
    {
        var index = bindings.FindIndex(binding => binding.Shortcut.Matches(stroke));
        if (index < 0) return false;
        if (!stroke.IsRepeat)
        {
            var command = bindings[index].Command;
            if (uiContext is { } context)
            {
                context.Post(_ => Run(command), null);
            }
            else
            {
                Run(command);
            }
        }
        return true;
    }

    /// <summary>Finds the element of the last click again in the window in front and clicks it the same way.</summary>
    private void RepeatLastClick()
    {
        if (lastClick is not { } click)
        {
            Refuse(new Refusal("nothing was clicked through a label yet", Localizer.Text("There is no click to repeat yet.", host.Language)));
            return;
        }
        if (CurrentTarget(needsWindow: false, out var refusal) is not { } target)
        {
            Refuse(refusal);
            return;
        }
        // The screen reader flag is not set for a repeat: it is set for modes, which last long
        // enough for applications to notice it.
        var settings = host.Settings.ResolvedFor(target.AppId.Length > 0 ? target.AppId : null);

        repeatCancellation?.Cancel();
        var cancellation = repeatCancellation = new CancellationTokenSource();
        RepeatAsync(click, target, settings, cancellation.Token).Forget("mode");
    }

    private async Task RepeatAsync(LastClick click, ModeTarget target, Settings settings, CancellationToken cancellationToken)
    {
        var found = await FocusedElements.QueryAsync(query, target, settings.HintTaskbar, cancellationToken);
        if (cancellationToken.IsCancellationRequested || isDisposed) return;
        var elements = found.Select(element => element.Snapshot).ToList();
        var owners = found.Select(element => element.AppId).ToList();
        if (click.IndexIn(elements, owners) is not { } index)
        {
            Refuse(new Refusal(
                "the element of the last click is not on screen",
                Localizer.Text("The element you clicked last is not on screen.", host.Language)));
            return;
        }
        var point = elements[index].ClickPoint;
        if (!IsSameTarget(target, elements[index], point))
        {
            Refuse(new Refusal(
                "the window changed while the element was looked up",
                Localizer.Text("The window changed before the click, so nothing was clicked.", host.Language)));
            return;
        }
        MouseSynthesizer.Perform(click.Action, point);
        if (settings.SuccessSoundEnabled && click.Action.ClickCount() > 0) host.PlaySuccessSound();
        host.RecordUsage(owners[index], click.Action.ClickCount(), true);
    }

    /// <summary>
    /// Whether the click decided on for <paramref name="target"/> may still be sent: the same window
    /// has the focus as when the shortcut was pressed, and <see cref="ClickGuard"/> finds that a click at
    /// <paramref name="point"/> still reaches the element. The query takes a moment,
    /// in which the user can switch windows or desktops.
    /// </summary>
    private static bool IsSameTarget(ModeTarget target, ElementSnapshot element, Point point)
    {
        if (TopLevelWindows.Foreground()?.Handle != target.Window?.Handle) return false;
        return ClickGuard.MayClick(target.Window, element, point);
    }

    private void ApplyStyle(Settings settings)
    {
        var language = host.Language;
        overlay.Style = new HintStyle(settings.HintTheme, settings.HintFontSize, settings.HintCornerRadius);
        overlay.SearchPlaceholder = Localizer.Text("Type to search", language);
        overlay.MatchCountText = count => count == 1
            ? Localizer.Text("1 match", language)
            : Localizer.Text("{0} matches", language, count);
    }

    // Target

    /// <summary>
    /// The window a mode may act on, or null with the reason it may not: Keyfari's own windows,
    /// ignored applications and windows of elevated processes are left alone.
    /// </summary>
    /// <param name="needsWindow">
    /// False lets label and search modes start with no window focused, as on the desktop: the
    /// taskbar and the other windows still get labels, like the Dock does on macOS.
    /// </param>
    /// <param name="refusal">Why there is no target; only meaningful when the result is null.</param>
    private ModeTarget? CurrentTarget(bool needsWindow, out Refusal refusal)
    {
        var window = TopLevelWindows.Foreground();
        if (window is null)
        {
            refusal = new Refusal("no window has the focus");
            return needsWindow ? null : new ModeTarget(null, "");
        }
        if (window.ProcessId == Environment.ProcessId)
        {
            refusal = new Refusal("the window in front is Keyfari's own");
            return null;
        }
        var appId = window.AppId.Length > 0 ? window.AppId : TopLevelWindows.AppIdOf(window.ProcessId);
        if (host.Settings.IgnoredApps.Contains(appId, StringComparer.OrdinalIgnoreCase))
        {
            refusal = new Refusal("the application in front is ignored");
            return null;
        }
        // Windows drops input that a process sends to one running at a higher integrity level, so
        // every key and click would be lost. Better to say so than to swallow the keyboard.
        if (TopLevelWindows.IsElevated(window.ProcessId))
        {
            refusal = new Refusal(
                "the window in front runs as administrator",
                Localizer.Text("This window runs as administrator, so Keyfari cannot control it.", host.Language));
            return null;
        }
        refusal = new Refusal("");
        return new ModeTarget(window, appId);
    }

    /// <summary>
    /// The target for a mode that queries again, as a click chain does. When it is refused the
    /// mode stops itself, quietly as on macOS, unless there is something to tell: that message is
    /// shown afterwards, so hiding the labels does not take it along.
    /// </summary>
    private ModeTarget? CurrentTargetForRunningMode(bool needsWindow)
    {
        var target = CurrentTarget(needsWindow, out var refusal);
        if (target is not null) return target;
        Log.Notice("mode", $"Stopping: {refusal.Reason}");
        if (refusal.Message is { } message && uiContext is { } context)
        {
            context.Post(_ => Safely.Run("Showing a message", () => overlay.ShowToast(message)), null);
        }
        return null;
    }

    private void Refuse(Refusal refusal)
    {
        if (isDisposed) return;
        Log.Notice("mode", $"Not activating: {refusal.Reason}");
        if (host.Settings.WarningSoundEnabled) host.PlayWarningSound();
        if (refusal.Message is { } message) overlay.ShowToast(message);
    }

    // Compatibility mode

    /// <summary>
    /// On macOS compatibility mode is a property of one application. On Windows it is the
    /// system-wide screen reader flag, which every application sees. Switched on for every
    /// application, the flag stays set for as long as the setting is on, so applications can
    /// build their accessibility trees ahead of the first activation. Otherwise it is cleared,
    /// including after an earlier run that ended without clearing it.
    /// </summary>
    private void ApplyCompatibilityFlag(Settings settings)
    {
        if (settings.CompatibilityMode)
        {
            if (!holdsGeneralFlag) Safely.Run("Setting the screen reader flag", ScreenReaderFlag.Enable);
            holdsGeneralFlag = true;
        }
        else
        {
            holdsGeneralFlag = false;
            if (!holdsModeFlag) Safely.Run("Clearing the screen reader flag", ScreenReaderFlag.RestoreIfSet);
        }
    }

    /// <summary>
    /// An application with compatibility mode switched on for it alone gets the flag only while a
    /// mode runs in it, which is as close to "this application only" as a system-wide flag allows.
    /// An application with it switched off while it is on for every other one cannot be spared
    /// the flag. The coordinator is the only code that sets or clears the flag, so the general
    /// setting is never undone by a per-application one.
    /// </summary>
    private void BeginCompatibility(Settings resolved)
    {
        if (!resolved.CompatibilityMode || holdsGeneralFlag || holdsModeFlag) return;
        Safely.Run("Setting the screen reader flag", ScreenReaderFlag.Enable);
        holdsModeFlag = true;
    }

    private void EndCompatibility()
    {
        if (!holdsModeFlag) return;
        holdsModeFlag = false;
        if (!holdsGeneralFlag) Safely.Run("Clearing the screen reader flag", ScreenReaderFlag.RestoreIfSet);
    }

    private void WarmUpRecognition()
    {
        if (hasWarmedUpRecognition) return;
        hasWarmedUpRecognition = true;
        try
        {
            // The first recognition otherwise pays for creating the recognizer.
            if (ScreenTextDetector.IsAvailable) ScreenTextDetector.WarmUpAsync().Forget("vision");
        }
        catch (Exception exception)
        {
            Log.Error("vision", "Warming up text recognition failed", exception);
        }
    }
}
