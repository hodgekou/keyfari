// SPDX-License-Identifier: GPL-3.0-only

using System.Diagnostics;
using Keyfari.Core;

namespace Keyfari.Modes;

/// <summary>Diagnostic messages. They name counts and reasons, never what an element says.</summary>
internal static class Log
{
    public static void Notice(string category, string message) => Trace.WriteLine(message, $"Keyfari.{category}");

    public static void Error(string category, string message, Exception exception) =>
        Trace.WriteLine($"{message}: {exception.GetType().Name}: {exception.Message}", $"Keyfari.{category}");
}

internal static class TaskExtensions
{
    /// <summary>
    /// Runs <paramref name="task"/> to its end without anyone waiting for it. A cancelled task is the
    /// normal end of an abandoned query. Any other failure goes to <paramref name="onFailure"/>
    /// instead of the dispatcher, where it would end the application.
    /// </summary>
    public static async void Forget(this Task task, string category, Action? onFailure = null)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            Log.Error(category, "A mode task failed", exception);
            try
            {
                onFailure?.Invoke();
            }
            catch (Exception cleanup)
            {
                Log.Error(category, "Cleaning up after a failure failed too", cleanup);
            }
        }
    }
}

internal static class Safely
{
    /// <summary>
    /// The result of a UI Automation request, or nothing when it failed. One application that does
    /// not answer, or answers with nonsense, must not take the mode down with it.
    /// </summary>
    public static async Task<IReadOnlyList<T>> QueryAsync<T>(Func<Task<IReadOnlyList<T>>> query, string what)
    {
        try
        {
            return await query();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception exception)
        {
            Log.Error("query", $"Reading the {what} failed", exception);
            return [];
        }
    }

    /// <summary>Calls <paramref name="action"/> and only logs what it throws, so the steps after it still run.</summary>
    public static void Run(string what, Action action)
    {
        try
        {
            action();
        }
        catch (Exception exception)
        {
            Log.Error("mode", $"{what} failed", exception);
        }
    }

    /// <summary>
    /// Frames come from other processes. A frame with an infinite or missing coordinate would send
    /// the pointer nowhere, so such elements are dropped.
    /// </summary>
    public static bool IsUsable(Rect frame) =>
        double.IsFinite(frame.X) && double.IsFinite(frame.Y) && double.IsFinite(frame.Width) && double.IsFinite(frame.Height);
}

/// <summary>Remembers romanizations, because search romanizes every element again each time a window joins it.</summary>
internal sealed class CachingTransliterator(ITransliterator inner) : ITransliterator
{
    /// <summary>Beyond this the cache starts over, so it cannot grow without bound over a long session.</summary>
    private const int Capacity = 20_000;

    private readonly Dictionary<string, string?> cache = new(StringComparer.Ordinal);

    public string? ToLatin(string text)
    {
        if (cache.TryGetValue(text, out var latin)) return latin;
        if (cache.Count >= Capacity) cache.Clear();
        try
        {
            latin = inner.ToLatin(text);
        }
        catch (Exception exception)
        {
            // Search still finds the text by its own characters.
            Log.Error("search", "Romanizing failed", exception);
            latin = null;
        }
        cache[text] = latin;
        return latin;
    }
}
