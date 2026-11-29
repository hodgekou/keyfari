// SPDX-License-Identifier: GPL-3.0-only

using Keyfari.Core;

namespace Keyfari.App;

/// <summary>Keeps the remembered labels in the data folder. The rules for changing them live in <see cref="StableLabelBook"/>.</summary>
internal sealed class LabelStore
{
    /// <summary>Two thousand entries take a few hundred kilobytes.</summary>
    private const int MaximumFileSize = 5_000_000;

    private LabelStore(StableLabelBook book)
    {
        Book = book;
    }

    public StableLabelBook Book { get; private set; }

    /// <summary>Raised after the labels changed and a save was attempted, so the list in the settings can show them.</summary>
    public event Action? Changed;

    public static string FilePath => DataFolder.PathOf(DataFolder.LabelsFile);

    public static LabelStore Load()
    {
        var text = AtomicFile.Read(FilePath, MaximumFileSize);
        return new LabelStore(new StableLabelBook(LabelsJson.Read(text), LabelsJson.MaximumEntries));
    }

    /// <summary>
    /// Writes <see cref="Book"/>, which the caller has already changed. Returns false when the file
    /// could not be written; the reason is logged.
    /// </summary>
    /// <remarks>
    /// Unlike the settings, the book stays as changed even then: remembered labels are a convenience,
    /// so the modes keep using the new labels until Keyfari quits, and the next successful save writes
    /// them all. <see cref="Changed"/> is raised either way, since the book in memory did change.
    /// </remarks>
    public bool Save()
    {
        var saved = AtomicFile.Write(FilePath, Encoded(Book));
        Changed?.Invoke();
        return saved;
    }

    /// <summary>A book of imported labels. The book has no way to add entries directly, so an import makes a new one.</summary>
    public static StableLabelBook BookOf(IEnumerable<StableLabelEntry> entries) =>
        new(entries.Take(LabelsJson.MaximumEntries), LabelsJson.MaximumEntries);

    /// <summary>The text of the labels file for <paramref name="book"/>.</summary>
    public static string Encoded(StableLabelBook book) => LabelsJson.Write(book.Entries);

    /// <summary>
    /// Puts in place a book that the caller has already written to <see cref="FilePath"/>, as an
    /// import does. The modes read <see cref="Book"/> at each activation.
    /// </summary>
    public void Adopt(StableLabelBook written)
    {
        Book = written;
        Changed?.Invoke();
    }
}
