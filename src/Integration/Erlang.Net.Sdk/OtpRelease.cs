using System.Formats.Tar;
using System.IO.Compression;
using System.Diagnostics;
using System.Text.Json;
using Erlang;
using static ApplicationTerms;

internal sealed class OtpRelease
{
    private const string Baseline = "29.2.1";
    private readonly Dictionary<string, string> options;
    private readonly string output;
    private readonly string generated;
    private readonly Dictionary<string, ApplicationFile> files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> versions = new(StringComparer.Ordinal);
    private readonly HashSet<string> included = new(StringComparer.Ordinal);
    private readonly HashSet<string> visiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ApplicationIndex> projects;
    private readonly ApplicationFile[] assets;
    private readonly string root;
    private readonly string erl;
    private readonly string erts;
    private readonly bool bundle;
    private readonly string name;
    private readonly string version;
    private readonly string releases;

    internal static int Run(string request)
    {
        try
        {
            new OtpRelease(Path.GetFullPath(request)).Build();

            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine("error ERLREL001: " + error.Message.ReplaceLineEndings(" "));

            return 1;
        }
    }

    private OtpRelease(string request)
    {
        options = File.ReadAllLines(request).Select(line => line.Split('=', 2)).ToDictionary(p => p[0], p => p[1]);
        output = Path.GetDirectoryName(request)!;
        generated = Path.Combine(output, "release");
        var app = Read<ApplicationIndex>("application.v1.json")
            ?? throw Invalid("release requires ErlangApplicationName or src/<name>.app.src");
        projects = Read<ApplicationIndex[]>("applications.json")!.ToDictionary(a => a.Name);
        assets = Read<ApplicationFile[]>("application-files.json")!;
        name = options["Name"] == "" ? app.Name : Name(options["Name"]);
        version = Version(options["Version"] == "" ? app.Version : options["Version"]);
        releases = "releases/" + version + "/";
        bundle = bool.Parse(options["Erts"]);
        string executable = OperatingSystem.IsWindows() ? "erl.exe" : "erl";
        erl = options["Root"] == "" ? executable : Path.GetFullPath(Path.Combine(options["Root"], "bin", executable));
        string[] info = Evaluate(output, "io:format(\"~ts~n~s\",[code:root_dir(),erlang:system_info(version)]),halt().")
            .Trim().Split('\n');
        root = info[0].Trim();
        erts = Version(info[1].Trim());
        string stamp = Path.Combine(
            root,
            "releases",
            "29",
            "OTP_VERSION"
        );
        if (!File.Exists(stamp) || File.ReadAllText(stamp).Trim() != Baseline)
            throw Invalid("ErlangOtpRoot must supply OTP " + Baseline);

        T? Read<T>(string file) => JsonSerializer.Deserialize<T>(File.ReadAllBytes(Path.Combine(output, file)));
    }

    private string Evaluate(string cwd, string expression, params string[] args)
    {
        var start = new ProcessStartInfo(erl)
        {
            WorkingDirectory = cwd,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string key in new[] { "ERL_FLAGS", "ERL_AFLAGS", "ERL_ZFLAGS", "ERL_LIBS" })
            start.Environment.Remove(key);
        foreach (string arg in new[] { "+S", "2", "-noshell", "-noinput", "-boot", "no_dot_erlang", "-eval", expression, "-extra" }.Concat(args))
            start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw Invalid("cannot run erl. Set ErlangOtpRoot.");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120000))
        {
            process.Kill(true);
            throw Invalid("OTP release tooling timed out");
        }
        string result = stdout.GetAwaiter().GetResult();
        string errors = stderr.GetAwaiter().GetResult();
        if (process.ExitCode != 0)
            throw Invalid("OTP release tooling failed: " + result + errors);

        return result;
    }

    private void Build()
    {
        foreach (var asset in assets)
        {
            string relative = asset.RelativePath;
            if (Path.IsPathRooted(relative) || relative.Replace('\\', '/').Split('/').Any(p => p is "" or "." or ".."))
                throw Invalid("invalid release resource " + relative);
            files.Add(relative, asset);
        }
        foreach (var app in new[] { "kernel", "stdlib", "sasl" }.Concat(projects.Keys))
            Visit(app);
        foreach (var app in projects.Values)
        {
            foreach (var module in app.Modules)
                if (!files.ContainsKey(app.DirectoryName + "/ebin/" + module + ".beam"))
                    throw Invalid("missing BEAM image for " + module + ". Publish with ErlangBackend=Beam or Both.");
        }

        var lines = versions.Select(p => "{" + Quote(p.Key) + ",\"" + p.Value + "\"" + (included.Contains(p.Key) ? ",load" : "") + "}");
        string rel = "{release,{\"" + name + "\",\"" + version + "\"},{erts,\"" + erts + "\"},[\n "
            + string.Join(",\n ", lines) + "]}.\n";
        GenerateBoot(rel);
        Write("releases/start_erl.data", erts + " " + version + "\n");
        var config = assets.SingleOrDefault(a => a.RelativePath == "sys.config");
        if (config == null)
            Write(releases + "sys.config", "[].\n");
        else
            Add(releases + "sys.config", config.Path);
        if (options["Args"] == "")
            Write(releases + "vm.args", "# Additional ERTS flags\n");
        else
            Add(releases + "vm.args", Path.GetFullPath(options["Args"]));
        Add("licenses/OTP-LICENSE.txt", options["License"]);
        if (bundle)
            RuntimeFiles();
        Launcher();
        if (bool.Parse(options["Archive"]))
            Archive();
        var delivery = files.Values.Where(f => f.Scope == "Release").ToArray();
        File.WriteAllText(Path.Combine(output, "release-files.json"), JsonSerializer.Serialize(delivery));
        Console.WriteLine($"OTP release {name}-{version}, ERTS {erts}, {versions.Count} applications");
    }

    private void Visit(string app)
    {
        if (versions.ContainsKey(app))
            return;
        if (!visiting.Add(app))
            throw Invalid("cyclic release dependency " + app);
        string vsn;
        string path;
        if (projects.TryGetValue(app, out var local))
        {
            if (app is "kernel" or "stdlib" or "sasl")
                throw Invalid("reserved OTP application " + app);
            vsn = local.Version;
            path = files[local.DirectoryName + "/ebin/" + app + ".app"].Path;
        }
        else
        {
            var folders = Directory.GetDirectories(Path.Combine(root, "lib"), Name(app) + "-*")
                .Where(dir => File.Exists(Path.Combine(dir, "ebin", app + ".app"))).ToArray();
            if (folders.Length != 1)
                throw Invalid("expected one installed OTP application " + app);
            var dir = folders[0];
            path = Path.Combine(dir, "ebin", app + ".app");
            vsn = Version(Path.GetFileName(dir)[(app.Length + 1)..]);
            foreach (var area in new[] { "ebin", "priv", "include" })
            {
                string part = Path.Combine(dir, area);
                if (!Directory.Exists(part))
                    continue;
                foreach (var source in Directory.EnumerateFiles(part, "*", SearchOption.AllDirectories))
                    Add("lib/" + Path.GetRelativePath(Path.Combine(root, "lib"), source).Replace('\\', '/'), source);
            }
        }

        var props = Descriptor(path, app);
        if (Term.Text(props["vsn"].Value) != vsn)
            throw Invalid("version mismatch in " + app);

        IEnumerable<string> Names(string key) => props.TryGetValue(key, out var term)
            ? Cons.Items(term.Value).Select(item => Name(AtomName(item))) : [];
        var optional = Names("optional_applications").ToHashSet();
        foreach (var child in Names("included_applications"))
        {
            included.Add(child);
            Visit(child);
        }
        foreach (var child in Names("applications"))
        {
            if (!optional.Contains(child) || projects.ContainsKey(child) || versions.ContainsKey(child))
                Visit(child);
        }
        if (local != null)
            foreach (var edge in local.Dependencies)
                if (edge.Version.Length > 0 && versions.TryGetValue(edge.Name, out var actual) && edge.Version != actual)
                    throw Invalid($"version conflict {app} -> {edge.Name}: expected {edge.Version}, got {actual}");
        visiting.Remove(app);
        versions.Add(app, vsn);
    }

    private void Add(string relative, string path)
    {
        if (!File.Exists(path))
            throw Invalid("missing release input " + path);
        files.Add(relative, new(path, relative, "Release"));
    }

    private void Write(string relative, string text)
    {
        var path = Path.Combine(generated, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        Add(relative, path);
    }

    private void GenerateBoot(string rel)
    {
        // Only read release metadata and images. Never start application callbacks during publish.
        var scratch = Directory.CreateTempSubdirectory("erlang-release-");
        try
        {
            foreach (var file in files.Values.Where(f => f.RelativePath.Split('/') is ["lib", _, "ebin", _]))
            {
                var dest = Path.Combine(scratch.FullName, file.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file.Path, dest);
            }
            File.WriteAllText(Path.Combine(scratch.FullName, name + ".rel"), rel);
            Evaluate(
                scratch.FullName,
                """
                [Name,Bundle] = init:get_plain_arguments(),
                Lib = filename:absname("lib"),
                Dirs = filelib:wildcard(filename:join([Lib,"*","ebin"])),
                Vars = case Bundle of "true" -> []; "false" -> [{variables,[{"RELEASE_LIB",Lib}]}] end,
                case systools:make_script(Name,[{path,Dirs},silent,no_dot_erlang | Vars]) of
                    {ok,_,[]} -> ok;
                    Other -> io:format("~tp~n",[Other]),halt(1)
                end,
                ok = release_handler:create_RELEASES(filename:absname("."),filename:absname(Name ++ ".rel"),[]),
                halt().
                """,
                name,
                bundle ? "true" : "false"
            );
            foreach (string source in new[] { name + ".rel", name + ".script", name + ".boot", "RELEASES" })
            {
                string relative = source == "RELEASES" ? "releases/RELEASES" : releases + source;
                string target = Path.Combine(generated, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(Path.Combine(scratch.FullName, source), target, true);
                Add(relative, target);
            }
        }
        finally
        {
            scratch.Delete(true);
        }
    }

    private void Archive()
    {
        string relative = name + "-" + version + ".tar.gz";
        string path = Path.Combine(generated, relative);
        using (var target = File.Create(path))
        using (var gzip = new GZipStream(target, CompressionLevel.Optimal))
        using (var archive = new TarWriter(gzip, TarEntryFormat.Gnu))
        {
            foreach (var file in files.Values.OrderBy(f => f.RelativePath, StringComparer.Ordinal))
            {
                using var input = File.OpenRead(file.Path);
                var entry = new GnuTarEntry(TarEntryType.RegularFile, file.RelativePath)
                {
                    DataStream = input,
                    AccessTime = DateTimeOffset.UnixEpoch,
                    ChangeTime = DateTimeOffset.UnixEpoch,
                    ModificationTime = DateTimeOffset.UnixEpoch
                };
                if (!OperatingSystem.IsWindows())
                    entry.Mode = File.GetUnixFileMode(file.Path);
                archive.WriteEntry(entry);
            }
        }
        Add(relative, path);
    }

    private void RuntimeFiles()
    {
        string bin = "erts-" + erts + "/bin/";
        string path = Path.Combine(root, bin);
        foreach (var source in Directory.EnumerateFiles(path))
        {
            string file = Path.GetFileName(source);
            if (file.EndsWith(".pdb", StringComparison.OrdinalIgnoreCase) || file.StartsWith("beam.debug", StringComparison.Ordinal))
                continue;
            if (Path.GetFileNameWithoutExtension(file) is "erlc" or "dialyzer" or "typer" or "ct_run" or "escript" or "yielding_c_fun")
                continue;
            Add(bin + file, source);
        }
        if (OperatingSystem.IsWindows())
            Add("bin/erl.exe", Path.Combine(root, "bin", "erl.exe"));
    }

    private void Launcher()
    {
        // Embedded mode only loads modules named by the boot script. Standalone
        // BEAM libraries use the code server's on-demand loading path instead.
        bool loose = assets.Any(a => a.RelativePath.StartsWith("ebin/", StringComparison.Ordinal));
        string mode = loose ? "interactive" : "embedded";
        if (OperatingSystem.IsWindows())
        {
            string command = bundle ? "\"%~dp0erl.exe\"" : "erl.exe";
            string path = loose ? " -pa \"%base%\\ebin\"" : "";
            string script = $$"""
                @echo off
                setlocal DisableDelayedExpansion
                for %%I in ("%~dp0..") do set "base=%%~fI"
                set "release=%base%\releases\{{version}}"
                {{command}} -noshell -mode {{mode}} -boot "%release%\{{name}}" -boot_var RELEASE_LIB "%base%\lib" -config "%release%\sys" -args_file "%release%\vm.args"{{path}} %*
                exit /b %errorlevel%
                """;
            Write("bin/" + name + ".cmd", script.ReplaceLineEndings("\r\n") + "\r\n");

            return;
        }

        string executable = bundle ? "\"$BINDIR/erlexec\"" : "erl";
        string env = bundle ? $"export ROOTDIR BINDIR=\"$ROOTDIR/erts-{erts}/bin\" EMU=beam PROGNAME=erl" : "";
        string extra = loose ? " -pa \"$ROOTDIR/ebin\"" : "";
        string launcher = $$"""
            #!/bin/sh
            set -eu
            ROOTDIR=$(CDPATH= cd -P "$(dirname "$0")/.." && pwd)
            {{env}}
            release="$ROOTDIR/releases/{{version}}"
            exec {{executable}} -noshell -mode {{mode}} -boot "$release/{{name}}" -boot_var RELEASE_LIB "$ROOTDIR/lib" -config "$release/sys" -args_file "$release/vm.args"{{extra}} "$@"
            """;
        string relative = "bin/" + name;
        Write(relative, launcher.ReplaceLineEndings("\n") + "\n");
        File.SetUnixFileMode(
            files[relative].Path,
            UnixFileMode.UserRead | UnixFileMode.UserExecute | UnixFileMode.UserWrite
            | UnixFileMode.GroupExecute | UnixFileMode.GroupRead | UnixFileMode.OtherExecute | UnixFileMode.OtherRead
        );
    }
}
