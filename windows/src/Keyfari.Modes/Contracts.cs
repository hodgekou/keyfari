// SPDX-License-Identifier: GPL-3.0-only
// CONTRACT: Keyfari.App implements IModeHost and owns one ModeCoordinator.
// Implementations may move into other files, but these signatures stay as they are.

using Keyfari.Core;

namespace Keyfari.Modes;

/// <summary>What the modes need from the application. Called on the UI thread.</summary>
public interface IModeHost
{
    /// <summary>The validated settings in force.</summary>
    Settings Settings { get; }

    /// <summary>The interface language, for the texts the modes show.</summary>
    Language Language { get; }

    /// <summary>The remembered labels. Call <see cref="SaveLabels"/> after changing them.</summary>
    StableLabelBook Labels { get; }

    void SaveLabels();

    /// <summary>Counts a click for the statistics, unless the user switched them off.</summary>
    void RecordUsage(string appId, int clicks, bool isNewAction);

    void PlaySuccessSound();

    void PlayWarningSound();
}

/// <summary>Owns the global shortcuts and makes sure at most one mode is active. Create and use it on the UI thread.</summary>
public sealed partial class ModeCoordinator : IDisposable
{
    private readonly IModeHost host;

    public ModeCoordinator(IModeHost host)
    {
        this.host = host;
    }

    /// <summary>Registers the shortcuts from the current settings again. Returns the shortcuts Windows refused.</summary>
    public partial IReadOnlyList<Shortcut> ApplySettings();

    /// <summary>Ends the active mode, if any.</summary>
    public partial void Cancel();

    public partial void Dispose();
}
