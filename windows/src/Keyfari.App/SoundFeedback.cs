// SPDX-License-Identifier: GPL-3.0-only

using System.Media;

namespace Keyfari.App;

/// <summary>Plays the two sounds the macOS version plays, from the same files.</summary>
internal static class SoundFeedback
{
    private static readonly Dictionary<string, SoundPlayer?> Players = [];

    public static void Success() => Play("Success");

    public static void Warning() => Play("Warning");

    private static void Play(string name)
    {
        if (!Players.TryGetValue(name, out var player))
        {
            player = Load(name);
            // A missing or broken file is remembered too, so it is not tried on every click.
            Players[name] = player;
        }
        try
        {
            // Play returns at once; a sound still playing is cut off by the next, as on macOS.
            player?.Play();
        }
        catch (Exception exception) when (exception is InvalidOperationException or TimeoutException)
        {
            Log.Error($"Could not play {name}", exception);
        }
    }

    private static SoundPlayer? Load(string name)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Sounds", name + ".wav");
        try
        {
            var player = new SoundPlayer(path);
            // Loading up front means the first click is not delayed, and a broken file shows here.
            player.Load();
            return player;
        }
        catch (Exception exception) when (exception is IOException or InvalidOperationException or TimeoutException or UnauthorizedAccessException)
        {
            Log.Error($"Could not load {name}.wav", exception);
            return null;
        }
    }
}
