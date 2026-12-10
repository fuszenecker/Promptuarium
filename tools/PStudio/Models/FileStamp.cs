using System;

namespace PStudio.Models;

/// <summary>
/// The time of the last write and the length of a file: when either changes, the file was changed.
/// </summary>
public readonly record struct FileStamp(DateTime LastWriteUtc, long Length);
