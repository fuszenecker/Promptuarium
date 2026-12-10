using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Input;
using PStudio.Models;
using Promptuarium;

namespace PStudio.ViewModels;

/// <summary>
/// Reload (File / Reload, F5), and noticing that another program changed the file of the tree.
/// </summary>
public sealed partial class MainWindowViewModel
{
    // The file as it was when the tree was opened, saved or reloaded (or when a change of it was noticed); null if
    // there is no file, or it is not there
    private FileStamp? fileStamp;

    // Another program changed the file, and the tree was not reloaded (the user kept the changes): Save asks first
    private bool diskChanged;

    // Set while the file is read or written, or a question about it is open: the file is not checked meanwhile
    private bool fileBusy;

    /// <summary>
    /// Checks whether another program changed (or deleted) the file of the tree. A changed file is reloaded; if the
    /// tree has unsaved changes, the user is asked first, once for every change.
    /// </summary>
    public async Task CheckFileAsync()
    {
        if (fileBusy || IsNested || FileName is not string path)
        {
            return;
        }

        FileStamp? stamp = files.GetStamp(path);

        if (stamp == fileStamp)
        {
            return;
        }

        if (stamp is null)
        {
            // Told once; when the file is there again, it is reloaded
            fileStamp = null;
            ShowStatus($"{path} is not on the disk any more (deleted or moved); Save writes it again", error: true);
            return;
        }

        await ReloadAsync(ReloadReason.ChangedOnDisk);
    }

    /// <summary>
    /// Loads the tree again from its file; if the tree has unsaved changes, the user is asked first. The selected node
    /// (by its path) and the raw view stay selected if they can.
    /// </summary>
    /// <returns>Whether the tree was reloaded</returns>
    public async Task<bool> ReloadAsync(ReloadReason reason)
    {
        if (fileBusy || IsNested || FileName is not string path)
        {
            return false;
        }

        // The nested editors edit nodes of this tree: those nodes would be gone
        if (nestedEditors.Count > 0)
        {
            fileStamp = files.GetStamp(path);
            diskChanged |= reason == ReloadReason.ChangedOnDisk;
            ShowStatus(
                reason == ReloadReason.ChangedOnDisk
                    ? $"{path} was changed by another program; close the nested editors of this tree, then reload it (F5)"
                    : "Not reloaded: close the nested editors of this tree first",
                error: true);
            return false;
        }

        fileBusy = true;

        try
        {
            // An edit that is not valid is a change too: it would be lost
            if (!CommitEdits() || IsModified)
            {
                if (!await messages.AskReloadAsync(DocumentName, reason))
                {
                    if (reason == ReloadReason.ChangedOnDisk)
                    {
                        // Not asked again for this change; Save asks before it overwrites it
                        fileStamp = files.GetStamp(path);
                        diskChanged = true;
                        ShowStatus($"{path} was changed by another program; your changes are kept (File / Reload loads the file)", error: false);
                    }

                    return false;
                }
            }
            else
            {
                RememberForms();
            }

            string? selectedPath = SelectedNode?.Path;
            bool rawView = SelectedViewIndex == RawView;
            FileStamp? stamp = files.GetStamp(path);

            try
            {
                Element root = await files.LoadAsync(path);
                SetTree(root, path);
                fileStamp = stamp;
            }
            catch (Exception ex) when (ex is PromptuariumException or IOException or UnauthorizedAccessException)
            {
                // A file that is being written may not be valid yet: the next change of it is tried again
                fileStamp = stamp;
                ShowStatus($"Can not reload {path}: {ex.Message}", error: true);

                if (reason == ReloadReason.Requested)
                {
                    await messages.ShowErrorAsync("Can not reload the file", $"{path}\n\n{ex.Message}");
                }

                return false;
            }

            if (selectedPath is not null && FindNode(Root, selectedPath) is { } node)
            {
                SelectedNode = node;
            }

            if (rawView)
            {
                SelectedViewIndex = RawView;
            }

            ShowStatus(reason == ReloadReason.ChangedOnDisk ? $"Reloaded {path}: it was changed by another program" : $"Reloaded {path}", error: false);
            return true;
        }
        finally
        {
            fileBusy = false;
        }
    }

    // Before the file of the tree is overwritten: if another program changed it since it was opened, saved or
    // reloaded (noticed or not yet), the user is asked whether it is overwritten. Another file is not asked about.
    private async Task<bool> ConfirmOverwriteAsync(string path)
    {
        if (IsNested || FileName is null || !string.Equals(Path.GetFullPath(path), Path.GetFullPath(FileName), StringComparison.Ordinal))
        {
            return true;
        }

        bool changed = diskChanged || (files.GetStamp(path) is { } stamp && stamp != fileStamp);
        return !changed || await messages.AskOverwriteAsync(DocumentName);
    }

    [RelayCommand(CanExecute = nameof(CanReload))]
    private Task ReloadAsync() => ReloadAsync(ReloadReason.Requested);

    private bool CanReload() => IsNotNested && FileName is not null;
}
