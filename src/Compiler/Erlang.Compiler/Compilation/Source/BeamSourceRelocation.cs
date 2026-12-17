namespace Erlang.Compiler;

/// <summary>
/// A release installation can move a whole source subtree. Relative
/// requests must traverse the original directory hierarchy, including
/// when ".." leaves that subtree. No filesystem copies are needed.
/// </summary>
public sealed record BeamSourceRelocation(string OriginalRoot, string InstalledRoot)
{
    internal string Resolve(string directory, string requested)
    {
        string within = Path.GetRelativePath(InstalledRoot, directory);
        if (Outside(within))
        {
            return Path.GetFullPath(requested, directory);
        }

        string original = Path.GetFullPath(within, OriginalRoot);
        string destination = Path.GetFullPath(requested, original);
        string relative = Path.GetRelativePath(OriginalRoot, destination);

        return Outside(relative) ? destination : Path.GetFullPath(relative, InstalledRoot);
    }

    private static bool Outside(string relative) =>
        Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
}
