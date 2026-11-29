// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;

namespace Keyfari.App;

/// <summary>A change of the settings in force, and who made it.</summary>
/// <param name="Old">The settings before.</param>
/// <param name="New">The settings now.</param>
/// <param name="Origin">The object that made the change, so it can skip refreshing itself.</param>
internal sealed record SettingsChange(Settings Old, Settings New, object? Origin);

/// <summary>What became of a change offered to <see cref="SettingsStore.TryUpdate"/>.</summary>
internal enum SettingsUpdate
{
    /// <summary>The change is in force and saved, or there was nothing to change.</summary>
    Applied,

    /// <summary>Refused because validation would have to alter it. Nothing changed.</summary>
    Invalid,

    /// <summary>Valid, but the settings file could not be written; the reason is logged. Nothing changed.</summary>
    NotSaved,
}

/// <summary>Loads and saves the user's settings.</summary>
/// <remarks>
/// The macOS store keeps the values as edited, which may be invalid while the user types, and acts
/// on their validated copy. Here the controls keep what is being typed and show what is wrong with
/// it next to the field; only a valid result reaches the store. So the settings in force, the ones
/// saved and the ones the modes see are always the same valid values.
/// </remarks>
internal sealed class SettingsStore
{
    /// <summary>Far above any real settings file; a larger one is not ours.</summary>
    private const int MaximumFileSize = 1_000_000;

    private SettingsStore(Settings settings, bool hadStoredSettings)
    {
        Settings = settings;
        HadStoredSettings = hadStoredSettings;
    }

    /// <summary>The validated settings in force.</summary>
    public Settings Settings { get; private set; }

    /// <summary>Whether a settings file existed at start-up, readable or not: someone used the app before.</summary>
    public bool HadStoredSettings { get; }

    /// <summary>Raised on the UI thread after the settings changed and were saved.</summary>
    public event Action<SettingsChange>? Changed;

    /// <summary>Reads the settings file. A missing, oversized or broken file gives the defaults.</summary>
    public static SettingsStore Load()
    {
        var path = FilePath;
        var exists = File.Exists(path);
        var text = AtomicFile.Read(path, MaximumFileSize);
        // The reader goes field by field, so one unreadable field costs only that field.
        var settings = text is null ? new Settings() : SettingsJson.Read(text).Validated();
        return new SettingsStore(settings, exists);
    }

    /// <summary>
    /// Applies <paramref name="change"/> when its result is valid as it stands and could be saved.
    /// Changes nothing when validation would have to alter it, such as a shortcut that is taken, or
    /// when the file could not be written.
    /// </summary>
    public SettingsUpdate TryUpdate(Func<Settings, Settings> change, object? origin = null)
    {
        var next = change(Settings);
        if (!next.Validated().Equals(next)) return SettingsUpdate.Invalid;
        return Set(next, origin) ? SettingsUpdate.Applied : SettingsUpdate.NotSaved;
    }

    /// <summary>Whether <paramref name="change"/> would be accepted by <see cref="TryUpdate"/>.</summary>
    public bool Accepts(Func<Settings, Settings> change)
    {
        var next = change(Settings);
        return next.Validated().Equals(next);
    }

    public static string FilePath => DataFolder.PathOf(DataFolder.SettingsFile);

    /// <summary>The text of the settings file for <paramref name="settings"/>.</summary>
    public static string Encoded(Settings settings) => SettingsJson.Write(settings).ToJsonString(Json.Indented);

    /// <summary>
    /// Puts in force settings that the caller has already written to <see cref="FilePath"/>, as an
    /// import does, which writes the settings and the labels together.
    /// </summary>
    public void Adopt(Settings written, object? origin = null)
    {
        if (written.Equals(Settings)) return;
        var old = Settings;
        Settings = written;
        Changed?.Invoke(new SettingsChange(old, written, origin));
    }

    /// <summary>
    /// Saves first and puts in force after, so the settings in force are always the ones on disk:
    /// after a failed write the app goes on with the previous settings, which a restart would load too.
    /// </summary>
    private bool Set(Settings next, object? origin)
    {
        if (next.Equals(Settings)) return true;
        if (!AtomicFile.Write(FilePath, Encoded(next))) return false;
        Adopt(next, origin);
        return true;
    }
}
