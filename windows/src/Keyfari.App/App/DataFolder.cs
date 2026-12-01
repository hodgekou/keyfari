// SPDX-License-Identifier: GPL-3.0-only

namespace Keyfari.App;

/// <summary>
/// The folder that holds the settings, the remembered labels and the statistics.
/// It is under Local, not Roaming, application data: a domain profile would copy Roaming to
/// other computers, and the README promises that this data stays on the device.
/// </summary>
internal static class DataFolder
{
    public const string SettingsFile = "settings.json";
    public const string LabelsFile = "labels.json";
    public const string UsageFile = "usage.json";
    /// <summary>Present once the welcome guide was offered; its contents do not matter.</summary>
    public const string WelcomeMarkerFile = "welcome-shown";
    /// <summary>Present once Keyfari was starred via the GitHub CLI; its contents do not matter.</summary>
    public const string StarredSelfMarkerFile = "starred-self";

    public static string Root { get; } = Path.GetFullPath(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData, Environment.SpecialFolderOption.DoNotVerify),
        "Keyfari",
        "data"));

    /// <summary>
    /// The full path of a file directly in the folder. Only plain file names are accepted, so no
    /// caller can reach outside the folder by accident.
    /// </summary>
    /// <exception cref="ArgumentException">The name contains a folder or is not a plain file name.</exception>
    public static string PathOf(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)
            || fileName != Path.GetFileName(fileName)
            || fileName is "." or ".."
            || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            throw new ArgumentException("Not a plain file name.", nameof(fileName));
        }
        var path = Path.GetFullPath(Path.Combine(Root, fileName));
        if (!string.Equals(Path.GetDirectoryName(path), Root, StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The file would be outside the data folder.", nameof(fileName));
        }
        return path;
    }
}
