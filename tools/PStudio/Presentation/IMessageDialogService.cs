using System.Threading.Tasks;
using PStudio.Models;

namespace PStudio.Presentation;

/// <summary>
/// The message boxes of the editor.
/// </summary>
public interface IMessageDialogService
{
    /// <summary>
    /// Asks whether the changes of a document are saved; Cancel when no window can own the dialog.
    /// </summary>
    Task<SaveChoice> AskSaveChangesAsync(string documentName);

    /// <summary>
    /// Asks whether a tree with unsaved changes is reloaded from its file (the changes are lost); false when no
    /// window can own the dialog.
    /// </summary>
    Task<bool> AskReloadAsync(string documentName, ReloadReason reason);

    /// <summary>
    /// Asks whether a file that another program changed is overwritten; false when no window can own the dialog.
    /// </summary>
    Task<bool> AskOverwriteAsync(string documentName);

    /// <summary>
    /// Shows an error.
    /// </summary>
    Task ShowErrorAsync(string title, string message);

    /// <summary>
    /// Shows an information (e.g. the About box).
    /// </summary>
    Task ShowInfoAsync(string title, string message);
}
