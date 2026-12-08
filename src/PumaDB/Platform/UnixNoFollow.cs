namespace PumaDB.Platform;

internal static class UnixNoFollow
{
    internal static void CheckComponents(string absolutePath)
    {
        // os_unix.c unixFullPathname reports a symlink in any component,
        // before SQLITE_OPEN_NOFOLLOW reaches open(). Check before folding
        // ".."; the final open also uses O_NOFOLLOW against replacement.
        string prefix = "/";
        foreach (string component in absolutePath.Split('/'))
        {
            if (component is "" or ".") continue;
            if (component == "..") { prefix = Path.GetDirectoryName(prefix) ?? "/"; continue; }
            prefix = Path.Combine(prefix, component);
            if (new FileInfo(prefix).LinkTarget is not null)
                throw new VfsException(14 | (6 << 8), 0, "unable to open database file");
        }
    }
}
