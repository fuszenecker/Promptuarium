namespace PStudio.Models;

/// <summary>
/// Why a tree is reloaded from its file.
/// </summary>
public enum ReloadReason
{
    /// <summary>The user asked for it (File / Reload).</summary>
    Requested,

    /// <summary>Another program changed the file.</summary>
    ChangedOnDisk,
}
