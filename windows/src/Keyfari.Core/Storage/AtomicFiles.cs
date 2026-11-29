// SPDX-License-Identifier: GPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Keyfari.Core;

/// <summary>Replaces files so that a crash, a full disk or a locked file never leaves half of a change behind.</summary>
/// <remarks>
/// <para>One file is replaced with one rename from a temporary file next to it.</para>
/// <para>
/// Several files that only make sense together, such as the settings and the labels of an imported
/// backup, are replaced under a journal in their folder. Every new text is written to its temporary
/// file first; then the journal is written, naming the files; only then are the files swapped in.
/// The journal is the point of no return: a crash before it leaves every file as it was, and a crash
/// after it is completed by <see cref="Recover"/> at the next start, which swaps in the temporaries
/// still there. When a swap fails while the app runs, the files swapped so far are put back from
/// backups; the journal is turned into a rollback first, so a crash meanwhile is undone the same way.
/// </para>
/// <para>
/// The journal records a hash of every new text, and <see cref="Recover"/> only moves or deletes a file
/// whose content has that hash. A journal that outlived its write, or a temporary file that a later
/// crash left half written, is never mistaken for the write the journal describes.
/// </para>
/// </remarks>
public static class AtomicFiles
{
    /// <summary>Ends the name of every file a write leaves behind, so <see cref="Recover"/> can remove them.</summary>
    public const string TemporarySuffix = ".writing";

    private const string BackupSuffix = ".previous" + TemporarySuffix;

    /// <summary>Records a write of several files that was decided but may not have finished.</summary>
    public const string JournalFile = "pending-write.journal";

    private const int MaximumJournalBytes = 64 * 1024;

    /// <summary>
    /// For tests: called before each step of a write with the step's name (<c>swap</c> or <c>undo</c>) and
    /// the file's position. Throwing an <see cref="IOException"/> makes the step fail; throwing
    /// <see cref="Abandoned"/> stops the write there and leaves the files as a process that ended would.
    /// </summary>
    [ThreadStatic]
    internal static Action<string, int>? BeforeStep;

    /// <summary>For tests: thrown from <see cref="BeforeStep"/> to stop a write as if the process ended.</summary>
    internal sealed class Abandoned : Exception;

    private const string CommitState = "commit";
    private const string RollbackState = "rollback";

    /// <summary>What finishing a rollback does to one file.</summary>
    private enum Undo
    {
        /// <summary>The file had an old version, kept as the backup, that goes back.</summary>
        Restore,
        /// <summary>The file did not exist before, so the new one goes.</summary>
        Delete,
    }

    /// <summary>Replaces the files: either all of them take the new text, or none changes.</summary>
    /// <param name="files">Several files must share one folder, where the journal goes.</param>
    /// <param name="logError">Receives what went wrong; the write never throws for a file system error.</param>
    /// <returns>False when the files could not be written; then no file changed.</returns>
    /// <exception cref="ArgumentException">Several files are not in one folder, or one is named twice.</exception>
    public static bool WriteAll(IReadOnlyList<(string Path, string Text)> files, Action<string, Exception> logError)
    {
        if (files.Count == 0) return true;
        var paths = files.Select(file => Path.GetFullPath(file.Path)).ToList();
        var contents = files.Select(file => Utf8.GetBytes(file.Text)).ToList();
        var hashes = contents.Select(Hash).ToList();
        var journal = files.Count > 1 ? Path.Combine(SharedFolder(paths), JournalFile) : null;
        var temporaries = paths.Select(path => path + TemporarySuffix).ToList();
        var backups = paths.Select(path => path + BackupSuffix).ToList();
        // What undoes each file swapped in so far, in order.
        var swapped = new List<Undo>();
        var current = 0;
        var isSwapping = false;
        // Set when a rollback could not finish; the journal and the backups then stay for Recover.
        var keepForRecovery = false;
        var isAbandoned = false;
        try
        {
            for (current = 0; current < files.Count; current++)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(paths[current])!);
                WriteDurably(temporaries[current], contents[current]);
            }
            if (journal is not null)
            {
                WriteJournal(journal, CommitState, paths.Select((path, index) => new Entry(Path.GetFileName(path), hashes[index], null)));
            }

            isSwapping = true;
            for (current = 0; current < files.Count; current++)
            {
                var path = paths[current];
                // The last file needs no backup: nothing after it can fail and ask for it back.
                var isLast = current == files.Count - 1;
                BeforeStep?.Invoke("swap", current);
                if (File.Exists(path))
                {
                    File.Replace(temporaries[current], path, isLast ? null : backups[current], ignoreMetadataErrors: true);
                    swapped.Add(Undo.Restore);
                }
                else
                {
                    File.Move(temporaries[current], path);
                    swapped.Add(Undo.Delete);
                }
            }
            // Every file is in; a journal that cannot be removed only makes the next start look for temporaries that are gone.
            if (journal is not null) TryDelete(journal, logError);
            return true;
        }
        catch (Abandoned)
        {
            isAbandoned = true;
            throw;
        }
        catch (Exception exception) when (IsFileSystemError(exception))
        {
            logError($"Could not write {Path.GetFileName(paths[Math.Min(current, paths.Count - 1)])}", exception);
            if (isSwapping)
            {
                try
                {
                    keepForRecovery = !RollBack(paths, backups, hashes, swapped, current, journal, logError);
                }
                catch (Abandoned)
                {
                    // A sibling catch does not see what a catch block throws.
                    isAbandoned = true;
                    throw;
                }
            }
            else if (journal is not null)
            {
                // The journal may have been written before the failure; without the temporaries it must not be finished.
                TryDelete(journal, logError);
            }
            return false;
        }
        finally
        {
            // The temporaries that were not swapped in are of no use. The backups are only needed
            // while a rollback is unfinished. Only existing ones, so a folder that could not be
            // created does not add an error per name to the log.
            if (!isAbandoned)
            {
                var leftovers = keepForRecovery ? temporaries : temporaries.Concat(backups);
                foreach (var leftover in leftovers.Where(File.Exists)) TryDelete(leftover, logError);
            }
        }
    }

    /// <summary>
    /// Completes a write of several files that a crash interrupted, then removes the temporary files
    /// writes left behind. Call it before reading any of the files, from the only running instance.
    /// </summary>
    public static void Recover(string folder, Action<string, Exception> logError)
    {
        var journal = Path.Combine(folder, JournalFile);
        // Without a finished journal the leftovers stay, so the next start can try again.
        if (File.Exists(journal) && !Finish(folder, journal, logError)) return;
        RemoveLeftovers(folder, logError);
    }

    private static string SharedFolder(IReadOnlyList<string> paths)
    {
        var folder = Path.GetDirectoryName(paths[0]);
        if (folder is null || paths.Any(path => !string.Equals(Path.GetDirectoryName(path), folder, StringComparison.Ordinal)))
        {
            throw new ArgumentException("Files written together must be in one folder.", nameof(paths));
        }
        if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Count)
        {
            throw new ArgumentException("A file is named twice.", nameof(paths));
        }
        return folder;
    }

    /// <summary>Puts back the files swapped in so far, the last first.</summary>
    /// <returns>Whether every file was put back.</returns>
    private static bool RollBack(
        IReadOnlyList<string> paths,
        IReadOnlyList<string> backups,
        IReadOnlyList<string> hashes,
        List<Undo> swapped,
        int failed,
        string? journal,
        Action<string, Exception> logError)
    {
        // File.Replace can fail after it moved the old file to the backup and before it moved the new
        // one in, which leaves no file under the name; the backup is the old file then.
        if (failed < paths.Count - 1 && !File.Exists(paths[failed]) && File.Exists(backups[failed]))
        {
            swapped.Add(Undo.Restore);
        }
        if (swapped.Count == 0)
        {
            if (journal is not null) TryDelete(journal, logError);
            return true;
        }
        if (journal is not null)
        {
            try
            {
                WriteJournal(journal, RollbackState, swapped.Select((undo, index) => new Entry(Path.GetFileName(paths[index]), hashes[index], undo)));
            }
            catch (Exception exception) when (IsFileSystemError(exception))
            {
                // A commit journal left in place would finish the write at the next start, after
                // some files were put back here; without a journal the files stay as this leaves them.
                logError("Could not record the rollback", exception);
                TryDelete(journal, logError);
            }
        }

        var isComplete = true;
        for (var index = swapped.Count - 1; index >= 0; index--)
        {
            try
            {
                BeforeStep?.Invoke("undo", index);
                Apply(swapped[index], paths[index], backups[index], hashes[index]);
            }
            catch (Exception exception) when (IsFileSystemError(exception))
            {
                logError($"Could not restore {Path.GetFileName(paths[index])}", exception);
                isComplete = false;
            }
        }
        if (isComplete && journal is not null) TryDelete(journal, logError);
        // An unfinished rollback keeps its backups while a journal is there to finish it.
        return isComplete || journal is null || !File.Exists(journal);
    }

    /// <summary>
    /// Undoes one file. Safe to repeat, and safe on a journal that outlived its write: a backup is
    /// only there until its write is done with, and a file is deleted only while it still holds the
    /// text this write gave it.
    /// </summary>
    private static void Apply(Undo undo, string path, string backup, string hash)
    {
        switch (undo)
        {
            case Undo.Restore:
                if (File.Exists(backup)) File.Move(backup, path, overwrite: true);
                break;
            case Undo.Delete:
                if (HasHash(path, hash)) File.Delete(path);
                break;
        }
    }

    /// <summary>Carries out a journal found at start.</summary>
    /// <returns>Whether the journal is done with and the leftovers may go.</returns>
    private static bool Finish(string folder, string journal, Action<string, Exception> logError)
    {
        if (ReadJournal(journal, logError) is not { } entries)
        {
            // An unreadable journal cannot be acted on; the files stay as they are, as before journals existed.
            TryDelete(journal, logError);
            return true;
        }
        try
        {
            foreach (var (name, hash, undo) in entries.Files)
            {
                var path = Path.Combine(folder, name);
                if (entries.State == CommitState)
                {
                    // A temporary still there with the recorded text was not swapped in yet. Each move is safe to repeat.
                    var temporary = path + TemporarySuffix;
                    if (HasHash(temporary, hash)) File.Move(temporary, path, overwrite: true);
                }
                else if (undo is { } step)
                {
                    Apply(step, path, path + BackupSuffix, hash);
                }
            }
            File.Delete(journal);
            return true;
        }
        catch (Exception exception) when (IsFileSystemError(exception))
        {
            logError("Could not finish an interrupted write", exception);
            return false;
        }
    }

    private static void WriteJournal(string journal, string state, IEnumerable<Entry> files)
    {
        var list = new JsonArray();
        foreach (var (name, hash, undo) in files)
        {
            var entry = new JsonObject { ["name"] = name, ["sha256"] = hash };
            if (undo is { } step) entry["undo"] = step == Undo.Restore ? "restore" : "delete";
            list.Add(entry);
        }
        var text = new JsonObject { ["version"] = 1, ["state"] = state, ["files"] = list }.ToJsonString();
        // The journal itself is replaced in one rename, so it is never found half written.
        var temporary = journal + TemporarySuffix;
        WriteDurably(temporary, Utf8.GetBytes(text));
        File.Move(temporary, journal, overwrite: true);
    }

    /// <summary>One file of a journal.</summary>
    /// <param name="Name">The file's name in the journal's folder.</param>
    /// <param name="Hash">The SHA-256 of the new text, in lowercase hexadecimal.</param>
    /// <param name="Undo">For a rollback, what puts the file back.</param>
    private readonly record struct Entry(string Name, string Hash, Undo? Undo);

    private sealed record Journal(string State, IReadOnlyList<Entry> Files);

    /// <summary>The journal, or null when it cannot be trusted. It names only plain files in its own folder.</summary>
    private static Journal? ReadJournal(string journal, Action<string, Exception> logError)
    {
        try
        {
            var info = new FileInfo(journal);
            if (info.Length > MaximumJournalBytes) throw new InvalidDataException("The journal is too large.");
            var root = JsonNode.Parse(File.ReadAllText(journal, Encoding.UTF8)) as JsonObject
                ?? throw new InvalidDataException("The journal is not an object.");
            var state = root["state"]?.GetValue<string>();
            if (state is not (CommitState or RollbackState)) throw new InvalidDataException("The journal has no known state.");
            var files = new List<Entry>();
            foreach (var node in root["files"] as JsonArray ?? throw new InvalidDataException("The journal lists no files."))
            {
                var name = node?["name"]?.GetValue<string>();
                if (name is null || !IsPlainFileName(name)) throw new InvalidDataException("The journal names a file outside its folder.");
                var hash = node!["sha256"]?.GetValue<string>();
                if (hash is null || hash.Length != 64 || !hash.All(char.IsAsciiHexDigitLower)) throw new InvalidDataException("The journal has no valid hash.");
                Undo? undo = node["undo"]?.GetValue<string>() switch
                {
                    null => null,
                    "restore" => Undo.Restore,
                    "delete" => Undo.Delete,
                    _ => throw new InvalidDataException("The journal has an unknown step."),
                };
                files.Add(new Entry(name, hash, undo));
            }
            return new Journal(state, files);
        }
        catch (Exception exception) when (IsFileSystemError(exception) || exception is JsonException or InvalidDataException or InvalidOperationException or FormatException)
        {
            logError("Ignored an interrupted write that could not be read", exception);
            return null;
        }
    }

    /// <summary>A name with no folder in it, which cannot reach outside the folder it is combined with.</summary>
    private static bool IsPlainFileName(string name) =>
        !string.IsNullOrWhiteSpace(name)
        && name == Path.GetFileName(name)
        && name is not ("." or "..")
        && name.IndexOfAny(Path.GetInvalidFileNameChars()) < 0
        && name.IndexOfAny(['/', '\\', ':']) < 0;

    private static void RemoveLeftovers(string folder, Action<string, Exception> logError)
    {
        try
        {
            if (!Directory.Exists(folder)) return;
            foreach (var file in Directory.EnumerateFiles(folder, "*" + TemporarySuffix, SearchOption.TopDirectoryOnly))
            {
                TryDelete(file, logError);
            }
        }
        catch (Exception exception) when (IsFileSystemError(exception))
        {
            logError("Could not look for leftover files", exception);
        }
    }

    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    private static void WriteDurably(string path, byte[] content)
    {
        using var stream = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
        stream.Write(content);
        stream.Flush(flushToDisk: true);
    }

    private static string Hash(byte[] content) => Convert.ToHexStringLower(SHA256.HashData(content));

    /// <summary>Whether the file exists and its content has <paramref name="hash"/>.</summary>
    private static bool HasHash(string path, string hash)
    {
        if (!File.Exists(path)) return false;
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        return Convert.ToHexStringLower(SHA256.HashData(stream)) == hash;
    }

    private static void TryDelete(string path, Action<string, Exception> logError)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (IsFileSystemError(exception))
        {
            logError($"Could not delete {Path.GetFileName(path)}", exception);
        }
    }

    private static bool IsFileSystemError(Exception exception) =>
        exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException;
}
