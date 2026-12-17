using Erlang.Compiler;

/// <summary>
/// Project recorded erlc directories onto the installed source tree. The
/// recorded spelling, including "..", belongs to EPP's file attributes.
/// Normalize only the physical lookup. Keep the caller's -I order intact.
/// </summary>
internal static class OtpWindowsReleaseIncludePaths
{
    internal static BeamIncludePathMap Find(
        string library,
        string application,
        string source,
        BeamReleaseBuildProfile profile,
        string? sourceHeaders
    )
    {
        string name = application.Split('-', 2)[0];
        string root = OtpWindowsReleaseProfiles.Root(profile);
        string buildLibrary = root + "lib";
        string bootstrap = root + "bootstrap/lib/";
        string directory = profile.WorkingDirectory;
        string sourceArgument = profile.RecordedSourceFile
            ?? (profile.RecordSourceFileInLineTable ? profile.SourcePath : Path.GetFileName(source));
        var installed = InstalledApplications(library);
        installed[name] = Path.Combine(library, application);

        string Installed(string app) => installed.GetValueOrDefault(app) ?? Path.Combine(library, app);

        string SourceTree(string path) => Path.GetFullPath(path, sourceHeaders ?? Path.GetDirectoryName(library)!);

        string Physical(string path)
        {
            if (path == ".")
            {
                return Path.GetDirectoryName(source)!;
            }

            string relative = Path.GetRelativePath(root, path).Replace('\\', '/');
            if (relative == "lib")
            {
                return library;
            }

            if (relative.StartsWith("erts/preloaded/", StringComparison.Ordinal))
            {
                return Path.Combine(Installed("erts"), relative["erts/preloaded/".Length..]);
            }

            if (!relative.StartsWith("lib/", StringComparison.Ordinal))
            {
                return SourceTree(relative);
            }

            string[] parts = relative.Split('/', 3);
            string app = parts[1];
            string suffix = parts.Length == 3 ? parts[2] : "";
            if (suffix.StartsWith("examples/", StringComparison.Ordinal))
            {
                suffix = "doc/" + suffix;
            }

            // The SNMP install rule renames the source compile directory.
            if (app == "snmp" && suffix == "src/compile")
            {
                suffix = "src/compiler";
            }

            return Path.Combine(Installed(app), suffix);
        }

        string work = sourceHeaders is null || name == "snmp"
            ? Physical(directory)
            : SourceTree(Path.GetRelativePath(root, directory));

        // Files installed beside the Erlang source can come from a different
        // include directory. In that case the clean source tree owns lookup.
        bool original = sourceHeaders is not null && name is "common_test" or "os_mon" or "edoc";
        var includes = new List<BeamIncludeSearchDirectory>();
        foreach (string argument in profile.IncludeDirectories)
        {
            if (argument == buildLibrary)
            {
                includes.Add(new(library, argument) { PhysicalChildDirectories = installed });
                continue;
            }

            string location = argument == "." ? work : Physical(argument);
            if (argument == directory + "/.")
            {
                location = work;
            }
            else if (sourceHeaders is not null && (name == "os_mon" || name == "megaco" && directory.StartsWith(buildLibrary + "/megaco/examples/", StringComparison.Ordinal)
                || name == "asn1" && argument.EndsWith("/rt_templates", StringComparison.Ordinal)))
            {
                location = SourceTree(Path.GetRelativePath(root, argument));
            }

            includes.Add(new(location, argument));
        }

        var applications = new Dictionary<string, BeamIncludeSearchDirectory>(StringComparer.Ordinal);

        void AddLibrary(string app, string recordedDirectory)
        {
            applications[app] = new(Installed(app), recordedDirectory);
        }

        // The source build runs with the bootstrap code path. The makefiles
        // using -pa supply in-tree roots before their bootstrap versions.
        foreach (string app in new[] { "kernel", "stdlib", "public_key" })
        {
            AddLibrary(app, bootstrap + app);
        }

        switch (name)
        {
            case "eunit":
                AddLibrary("stdlib", "../../stdlib");
                break;
            case "common_test":
                AddLibrary("common_test", bootstrap + "common_test");
                AddLibrary("xmerl", bootstrap + "xmerl");
                break;
            case "wx":
            case "debugger":
                AddLibrary("wx", buildLibrary + "/wx");
                break;
            case "diameter":
            case "inets":
            case "syntax_tools":
            case "snmp":
                AddLibrary(name, buildLibrary + "/" + name);
                break;
            case "megaco":
                AddLibrary(name, buildLibrary + "/" + name);
                if (directory.StartsWith(buildLibrary + "/megaco/src/", StringComparison.Ordinal))
                {
                    AddLibrary("et", buildLibrary + "/et");
                }
                break;
        }

        BeamSourceRelocation? relocation = null;
        if (directory.StartsWith(buildLibrary + "/" + name + "/examples/", StringComparison.Ordinal))
        {
            relocation = new(
                Path.Combine(Installed(name), "examples"),
                Path.Combine(Installed(name), "doc", "examples")
            );
        }

        return new(
            sourceArgument,
            new(work, "."),
            includes,
            applications
        )
        {
            PhysicalSourceDirectory = original ? work : null,
            SourceRelocation = relocation
        };
    }

    private static Dictionary<string, string> InstalledApplications(string library) =>
        Directory.EnumerateDirectories(library)
            .Select(path => (Name: Path.GetFileName(path).Split('-', 2), Path: path))
            .Where(application => application.Name.Length == 2)
            .GroupBy(application => application.Name[0], application => application.Path, StringComparer.Ordinal)
            .Where(application => application.Count() == 1)
            .ToDictionary(application => application.Key, application => application.Single(), StringComparer.Ordinal);
}
