namespace PPakCommon;

/// <summary>
/// Finds the unpacked symbolic links that point outside the target directory. A link is followed on the disk, through
/// every symbolic link on its way (also those of the archive, so a chain of links that are inside one by one, but
/// lead out together, is found too); a part of the path that is not there is taken as it is written.
/// </summary>
public static class OutsideLinks
{
    // The most links followed for one path (as the MAXSYMLINKS of Linux); a path with more is a loop, which leads nowhere
    private const int MaxHops = 40;

    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    private static readonly StringComparison Comparison =
        OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    /// <summary>Warns about the links that point outside the directory; they are checked after all are created.</summary>
    /// <param name="links">The paths of the created links</param>
    public static void Warn(IEnumerable<string> links, string directory, Action<string> warn)
    {
        if (Resolve(Path.GetFullPath(directory)) is not { } root)
        {
            return;
        }

        foreach (string link in links)
        {
            if (Resolve(Path.GetFullPath(link)) is { } end && !IsWithin(end, root))
            {
                warn($"{link}: the symbolic link points outside {directory}: {new FileInfo(link).LinkTarget} ({end}).");
            }
        }
    }

    // The path with every symbolic link on it followed (as realpath, but a part that is not there is kept), or null for a loop
    private static string? Resolve(string path)
    {
        string current = Path.GetPathRoot(path)!;
        var pending = new Stack<string>(path[current.Length..].Split(Separators, StringSplitOptions.RemoveEmptyEntries).Reverse());
        int hops = 0;

        while (pending.TryPop(out string? part))
        {
            if (part == ".")
            {
                continue;
            }

            if (part == "..")
            {
                current = Path.GetDirectoryName(current) ?? current;
                continue;
            }

            string next = Path.Combine(current, part);

            if (new FileInfo(next).LinkTarget is not { } target)
            {
                current = next;
                continue;
            }

            if (++hops > MaxHops)
            {
                return null;
            }

            if (Path.IsPathRooted(target))
            {
                current = Path.GetPathRoot(Path.GetFullPath(target))!;
                target = Path.GetFullPath(target)[current.Length..];
            }

            foreach (string piece in target.Split(Separators, StringSplitOptions.RemoveEmptyEntries).Reverse())
            {
                pending.Push(piece);
            }
        }

        return current;
    }

    private static bool IsWithin(string path, string root)
    {
        string trimmed = root.TrimEnd(Separators);
        return path.Equals(trimmed, Comparison)
            || path.StartsWith(trimmed + Path.DirectorySeparatorChar, Comparison)
            || trimmed.Length == 0;
    }
}
