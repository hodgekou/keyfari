// SPDX-License-Identifier: GPL-3.0-only

using System.Windows;

namespace Keyfari.App;

/// <summary>
/// The WPF application. It has no main window: Keyfari lives in the notification area, and
/// closing the settings must not end it, so it shuts down only when asked to.
/// </summary>
internal sealed class KeyfariApplication : Application
{
    private readonly SingleInstance instance;
    private AppController? controller;

    public KeyfariApplication(SingleInstance instance)
    {
        this.instance = instance;
        ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // Fluent controls that follow the light or dark choice in the Windows settings.
        ThemeMode = ThemeMode.System;
    }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        controller = new AppController(this);
        controller.Start();
        // Another launch signals from a pool thread; the settings window belongs to this one.
        instance.Listen(() => Dispatcher.InvokeAsync(() => controller?.OpenSettings()));
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Signing out or shutting down: the hooks and the screen reader flag go before the process does.
        controller?.Dispose();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        controller?.Dispose();
        base.OnExit(e);
    }
}
