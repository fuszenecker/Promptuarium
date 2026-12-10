using System;
using System.Threading.Tasks;
using PStudio.Models;
using PStudio.ViewModels;
using PStudio.Views;

namespace PStudio.Presentation;

/// <inheritdoc/>
public sealed class MessageDialogService : IMessageDialogService
{
    private readonly IWindowContext windowContext;

    /// <summary>
    /// Creates the service.
    /// </summary>
    public MessageDialogService(IWindowContext windowContext)
    {
        this.windowContext = windowContext ?? throw new ArgumentNullException(nameof(windowContext));
    }

    /// <inheritdoc/>
    public async Task<SaveChoice> AskSaveChangesAsync(string documentName)
    {
        var viewModel = new MessageDialogViewModel(
            "Unsaved changes",
            $"Do you want to save the changes of {documentName}?",
            [
                new DialogButton("Save", (int)SaveChoice.Save, IsDefault: true),
                new DialogButton("Don't save", (int)SaveChoice.Discard),
                new DialogButton("Cancel", (int)SaveChoice.Cancel, IsCancel: true),
            ]);

        int? result = await ShowAsync(viewModel);
        return result is int choice ? (SaveChoice)choice : SaveChoice.Cancel;
    }

    /// <inheritdoc/>
    public async Task<bool> AskReloadAsync(string documentName, ReloadReason reason)
    {
        var viewModel = reason == ReloadReason.ChangedOnDisk
            ? new MessageDialogViewModel(
                "The file was changed",
                $"{documentName} was changed by another program.\n\nDo you want to reload it? Your unsaved changes will be lost.",
                [
                    new DialogButton("Reload", 1),
                    new DialogButton("Keep my changes", 0, IsDefault: true, IsCancel: true),
                ])
            : new MessageDialogViewModel(
                "Reload",
                $"Do you want to reload {documentName} from the disk? Your unsaved changes will be lost.",
                [
                    new DialogButton("Reload", 1, IsDefault: true),
                    new DialogButton("Cancel", 0, IsCancel: true),
                ]);

        return await ShowAsync(viewModel) == 1;
    }

    /// <inheritdoc/>
    public async Task<bool> AskOverwriteAsync(string documentName)
    {
        var viewModel = new MessageDialogViewModel(
            "The file was changed",
            $"{documentName} was changed by another program since it was opened.\n\nDo you want to overwrite it with your version? The changes of the other program will be lost.",
            [
                new DialogButton("Overwrite", 1),
                new DialogButton("Cancel", 0, IsDefault: true, IsCancel: true),
            ]);

        return await ShowAsync(viewModel) == 1;
    }

    /// <inheritdoc/>
    public async Task ShowErrorAsync(string title, string message)
    {
        await ShowAsync(new MessageDialogViewModel(title, message, [new DialogButton("OK", 0, IsDefault: true, IsCancel: true)]));
    }

    /// <inheritdoc/>
    public async Task ShowInfoAsync(string title, string message)
    {
        await ShowAsync(new MessageDialogViewModel(title, message, [new DialogButton("OK", 0, IsDefault: true, IsCancel: true)]));
    }

    private async Task<int?> ShowAsync(MessageDialogViewModel viewModel)
    {
        if (windowContext.ActiveWindow is not { } owner)
        {
            return null;
        }

        return await new MessageDialog(viewModel).ShowDialog<int?>(owner);
    }
}
