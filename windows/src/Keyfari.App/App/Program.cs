// SPDX-License-Identifier: GPL-3.0-only

using Velopack;

namespace Keyfari.App;

internal static class Program
{
    [STAThread]
    private static int Main()
    {
        // First of all: the installer and the updater start the program with arguments of their
        // own, and Velopack handles those runs and exits before any window or mutex exists.
        VelopackApp.Build()
            .OnBeforeUninstallFastCallback(_ =>
            {
                // Uninstalling must not leave a Run entry that points at a deleted program.
                LaunchAtLogin.Remove();
                Cleanup.RestoreScreenReaderFlag();
            })
            .Run();

        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            SingleInstance.SignalRunning();
            return 0;
        }

        var application = new KeyfariApplication(instance);
        return application.Run();
    }
}
