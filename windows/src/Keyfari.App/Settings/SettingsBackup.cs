// SPDX-License-Identifier: GPL-3.0-only

using System.Text;
using System.Windows;
using Keyfari.Core;
using Microsoft.Win32;

namespace Keyfari.App;

/// <summary>Saves the settings and the remembered labels to a file of the user's choice, and reads them back.</summary>
internal static class SettingsBackup
{
    public static void Export(Window owner, SettingsStore store, LabelStore labels)
    {
        var dialog = new SaveFileDialog
        {
            FileName = "Keyfari Settings.json",
            DefaultExt = ".json",
            Filter = $"{Tr("Keyfari settings")} (*.json)|*.json",
            AddExtension = true,
            OverwritePrompt = true,
        };
        if (dialog.ShowDialog(owner) != true) return;

        var archive = new SettingsArchive(store.Settings, labels.Book.Entries);
        if (!AtomicFile.Write(Path.GetFullPath(dialog.FileName), archive.Encoded()))
        {
            Dialogs.Inform(owner, Tr("The settings could not be saved."), Tr("Choose another folder, then try again."));
        }
    }

    public static void Import(Window owner, SettingsStore store, LabelStore labels, object origin)
    {
        var dialog = new OpenFileDialog
        {
            DefaultExt = ".json",
            Filter = $"{Tr("Keyfari settings")} (*.json)|*.json",
            Multiselect = false,
            CheckFileExists = true,
        };
        if (dialog.ShowDialog(owner) != true) return;

        SettingsArchive archive;
        try
        {
            archive = SettingsArchive.Read(ReadLimited(Path.GetFullPath(dialog.FileName)));
        }
        catch (SettingsArchiveException exception) when (exception.Error == SettingsArchiveError.FromMac)
        {
            Dialogs.Inform(
                owner,
                Tr("This file comes from Keyfari for Mac."),
                Tr("Shortcuts and applications are named differently on a Mac, so its settings cannot be used here. Nothing was changed."));
            return;
        }
        catch (SettingsArchiveException exception) when (exception.Error == SettingsArchiveError.NewerFormat)
        {
            Dialogs.Inform(owner, Tr("This file was written by a newer version of Keyfari."), Tr("Update Keyfari, then import it again."));
            return;
        }
        catch (Exception exception) when (exception is SettingsArchiveException or IOException or UnauthorizedAccessException)
        {
            Dialogs.Inform(owner, Tr("This is not a Keyfari settings file."), Tr("Nothing was changed."));
            return;
        }

        var confirmed = Dialogs.Confirm(
            owner,
            Tr("Replace the current settings?"),
            Tr("The settings and the {0} remembered labels in the file replace the ones here.", archive.StableLabels.Count),
            Tr("Replace"),
            Tr("Cancel"));
        if (!confirmed) return;

        // Settings and labels from one backup belong together, so both files are written as one:
        // when either cannot be written, neither changes and nothing in memory changes either.
        // Whatever in the file is out of range returns to its default.
        var settings = archive.Settings.Validated();
        var book = LabelStore.BookOf(archive.StableLabels);
        var written = AtomicFile.WriteAll(
        [
            (SettingsStore.FilePath, SettingsStore.Encoded(settings)),
            (LabelStore.FilePath, LabelStore.Encoded(book)),
        ]);
        if (!written)
        {
            Dialogs.Inform(owner, Tr("The settings could not be imported."), Tr("The disk may be full, or Keyfari may not be allowed to write to its folder. Nothing was changed."));
            return;
        }
        // The labels first: the settings change rebuilds the open windows, which then show both.
        labels.Adopt(book);
        store.Adopt(settings, origin);
    }

    /// <summary>Reads at most one byte more than an archive may have, so a huge file is refused without being loaded.</summary>
    private static string ReadLimited(string path)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var buffer = new byte[SettingsArchive.MaximumSize + 1];
        var length = 0;
        int read;
        while (length < buffer.Length && (read = stream.Read(buffer, length, buffer.Length - length)) > 0)
        {
            length += read;
        }
        if (length > SettingsArchive.MaximumSize) throw new SettingsArchiveException(SettingsArchiveError.TooLarge);
        return new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: false).GetString(buffer, 0, length).TrimStart('﻿');
    }
}
