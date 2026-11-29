// SPDX-License-Identifier: GPL-3.0-only

using Microsoft.Win32;

namespace Keyfari.App;

/// <summary>Starts Keyfari when the user signs in, through the per-user Run key. No administrator rights needed.</summary>
internal static class LaunchAtLogin
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string ValueName = "Keyfari";

    /// <summary>
    /// Writes or removes the entry. Written again at every start while it is on, so it always
    /// points at the program that runs now; Velopack keeps that path the same across updates.
    /// </summary>
    public static void Apply(bool enabled)
    {
        try
        {
            if (enabled)
            {
                var path = Environment.ProcessPath;
                // A quote inside the path would end the quoted command early; Windows paths cannot contain one.
                if (string.IsNullOrEmpty(path) || path.Contains('"') || !Path.IsPathFullyQualified(path)) return;
                using var key = Registry.CurrentUser.CreateSubKey(RunKey, writable: true);
                // Quoted, because the path may contain spaces, such as in a user name.
                key.SetValue(ValueName, $"\"{path}\"", RegistryValueKind.String);
            }
            else
            {
                Remove();
            }
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Could not change launch at login", exception);
        }
    }

    /// <summary>Removes the entry, also when the app is uninstalled.</summary>
    public static void Remove()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
            key?.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception exception) when (exception is UnauthorizedAccessException or System.Security.SecurityException or IOException)
        {
            Log.Error("Could not remove launch at login", exception);
        }
    }
}
