// SPDX-License-Identifier: GPL-3.0-only

using System.Text;
using Keyfari.Core;

namespace Keyfari.App;

/// <summary>Reads and writes the small text files in the data folder.</summary>
internal static class AtomicFile
{
    /// <summary>
    /// The text of the file, or null when it is missing, larger than <paramref name="maximumBytes"/> or cannot be read.
    /// The callers fall back to defaults then, so a broken file never keeps the app from starting.
    /// </summary>
    public static string? Read(string path, int maximumBytes)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (stream.Length > maximumBytes)
            {
                Log.Info($"{Path.GetFileName(path)} is larger than {maximumBytes} bytes and is ignored");
                return null;
            }
            using var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            return reader.ReadToEnd();
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Could not read {Path.GetFileName(path)}", exception);
            return null;
        }
    }

    /// <summary>
    /// Replaces the file in one step: the text goes to a temporary file next to it first, so a crash
    /// or a full disk midway leaves the old file as it was, never half of the new one.
    /// </summary>
    /// <returns>False when the file could not be written; the reason is logged.</returns>
    public static bool Write(string path, string text) => WriteAll([(path, text)]);

    /// <summary>
    /// Replaces several files in one folder together: either all of them take the new text, or none
    /// changes, even when the app is ended midway. See <see cref="AtomicFiles"/>.
    /// </summary>
    /// <returns>False when the files could not be written; the reason is logged and no file changed.</returns>
    public static bool WriteAll(IReadOnlyList<(string Path, string Text)> files) => AtomicFiles.WriteAll(files, Log.Error);

    public static void Delete(string path) => TryDelete(path);

    /// <summary>
    /// Completes a write of several files that the app was ended in the middle of, and removes the
    /// temporary files writes left behind. Runs before any file in the folder is read.
    /// </summary>
    public static void Recover(string folder) => AtomicFiles.Recover(folder, Log.Error);

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            Log.Error($"Could not delete {Path.GetFileName(path)}", exception);
        }
    }
}
