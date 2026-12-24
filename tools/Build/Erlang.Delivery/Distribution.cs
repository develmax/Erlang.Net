using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Xml.Linq;

internal static class Distribution
{
    private const string Integration = "src/Integration/Erlang.Net.";
    private const string Output = "artifacts/delivery";
    private const string Feed = Output + "/nuget";
    private const string DefaultVersion = "0.1.0";

    internal static void Build(string version, bool examples)
    {
        foreach (var folder in new[] { Output, Output + "-VSCode", Output + "-VisualStudio", Output + "-consumer-cache" })
            if (Directory.Exists(folder))
                throw new IOException(DeliveryErrors.Dirty + folder);
        Directory.CreateDirectory(Feed);
        Stamp(
            version,
            () =>
        {
            string[] flags = ["-m:1", "-p:Version=" + version, "-p:PackageVersion=" + version];
            Run(["dotnet", "build", "Erlang.Net.slnx", "-c", "Release", .. flags]);
            Run(["dotnet", "msbuild", "tools/Build/PackErlang.proj", "-p:PackageOutputPath=" + Path.GetFullPath(Feed), .. flags]);
            foreach (string editor in new[] { "VSCode", "VisualStudio" })
            {
                var stage = Directory.CreateDirectory(Output + "-" + editor);
                string[] extra = editor == "VisualStudio" && Environment.GetEnvironmentVariable("VS_ROOT") is string vs
                    ? ["-p:VsRoot=" + vs] : [];
                Run(["dotnet", "msbuild", Integration + editor + "/Pack.proj", "-p:Destination=" + stage.FullName, .. extra]);
                File.Copy(stage.GetFiles("*.vsix").Single().FullName, $"{Output}/Erlang.Net.{editor}-{version}.vsix");
            }
            File.Copy("tools/Build/marketplace.json", Output + "/marketplace.json");
        }
        );
        FrameworkFeed.Combine(Feed, "artifacts/feed-net11");
        ReleasePlan.Create(Output, version);
        Consume(version, "net10.0", "10.0.400");
        Consume(version, "net11.0", "11.0.100");
        if (examples)
            Run(["pwsh", "-NoProfile", "-File", "examples/Interop/run-sketches.ps1"]);
        ZipFile.CreateFromDirectory(Feed, $"{Output}/Erlang.Net-feed-{version}.zip");
        ReleasePlan.WriteChecksums(Output);
        ReleasePlan.Verify(Output, version);
    }

    internal static void Stamp(string version, Action action)
    {
        const string sdkProject = Integration + "Sdk/Erlang.Net.Sdk.csproj";
        const string hybridProject = "src/Integration/Erlang.CSharp.MSBuild/Erlang.CSharp.MSBuild.csproj";
        string[] paths = [
            sdkProject, hybridProject, Integration + "Sdk/Sdk/Release.targets",
            .. Directory.GetFiles(Integration + "Templates/content", "template.json", SearchOption.AllDirectories),
            "tools/Build/marketplace.json",
            Integration + "Sdk/Sdk/Sdk.targets",
            Integration + "VSCode/package.json",
            Integration + "VSCode/Pack.proj",
            Integration + "VSCode/extension.vsixmanifest",
            Integration + "VisualStudio/extension.vsixmanifest",
            "tools/Build/Erlang.Otp.Sdk/OtpPackages.cs",
            "tools/Build/Erlang.Otp.Sdk/Sdk.targets",
            .. Directory.GetFiles(Integration + "Templates/content", "*.erlproj", SearchOption.AllDirectories)
        ];
        var originals = paths.ToDictionary(path => path, File.ReadAllBytes);
        try
        {
            foreach (var (path, data) in originals)
            {
                var text = Encoding.UTF8.GetString(data);
                // Keep the reviewed .NET 10 project inputs intact outside the temporary release stamp.
                if (Path.GetFileName(path) == "template.json")
                {
                    var config = System.Text.Json.Nodes.JsonNode.Parse(text)!.AsObject();
                    config.Add(
                        "symbols",
                        System.Text.Json.Nodes.JsonNode.Parse("""
                        {"Framework":{"type":"parameter","datatype":"choice","defaultValue":"net10.0",
                        "replaces":"net10.0","choices":[{"choice":"net10.0"},{"choice":"net11.0"}]}}
                        """)
                    );
                    File.WriteAllText(path, config.ToJsonString());
                    continue;
                }
                if (path == Integration + "Sdk/Sdk/Release.targets")
                {
                    File.WriteAllText(path, text.Replace("tools/net10.0/", "tools/$(TargetFramework)/"));
                    continue;
                }
                if (path is sdkProject or hybridProject)
                {
                    string tfm = Environment.GetEnvironmentVariable("ErlangBuildNet11") == "true" ? "net11.0" : "net10.0";
                    text = text.Replace("net10.0", tfm).Replace("tools/adapter/", $"tools/adapter/{tfm}/");
                    File.WriteAllText(path, text);
                    continue;
                }
                if (path == Integration + "Sdk/Sdk/Sdk.targets")
                    text = text.Replace("tools/net10.0/", "tools/$(TargetFramework)/")
                        .Replace("tools/adapter</", "tools/adapter/$(TargetFramework)</");
                if (!path.EndsWith("marketplace.json") && !text.Contains(DefaultVersion))
                    throw new InvalidDataException(DeliveryErrors.Stamp + path);
                text = text.Replace(DefaultVersion, version);
                if (path.Contains("Erlang.Net.VSCode") || path.Contains("Erlang.Net.VisualStudio") || path.EndsWith("marketplace.json"))
                {
                    if (path.EndsWith("package.json"))
                        text = text.Replace("\"publisher\": \"erlang-net\"", $"\"publisher\": \"{ReleasePlan.Publisher()}\"");
                    else if (path.EndsWith("marketplace.json"))
                        text = text.Replace("\"publisher\": \"Erlang.Net\"", $"\"publisher\": \"{ReleasePlan.Publisher()}\"");
                    else
                        text = text.Replace("Publisher=\"Erlang.Net\"", $"Publisher=\"{ReleasePlan.Publisher()}\"")
                            .Replace("Publisher=\"erlang-net\"", $"Publisher=\"{ReleasePlan.Publisher()}\"");
                }
                File.WriteAllBytes(path, Encoding.UTF8.GetBytes(text));
            }
            action();
        }
        finally
        {
            foreach (var (path, data) in originals)
                File.WriteAllBytes(path, data);
        }
    }

    private static void Consume(string version, string framework, string sdk)
    {
        var work = Directory.CreateTempSubdirectory();
        var cache = Directory.CreateDirectory(Output + "-consumer-cache").FullName;
        try
        {
            File.WriteAllText(
                Path.Combine(work.FullName, "global.json"),
                System.Text.Json.JsonSerializer.Serialize(new { sdk = new { version = sdk, rollForward = "latestPatch" } })
            );
            foreach (string sample in new[] { "SdkOrders", "SdkPricing" })
            {
                string source = "examples/" + sample;
                var destination = work.CreateSubdirectory(sample);
                foreach (var path in Directory.GetFiles(source + "/src", "*", SearchOption.AllDirectories))
                {
                    var target = Path.Combine(destination.FullName, Path.GetRelativePath(source, path));
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    File.Copy(path, target);
                }
                foreach (var project in Directory.GetFiles(source, "*.erlproj"))
                {
                    var xml = XElement.Parse(File.ReadAllText(project).Replace(DefaultVersion, version));
                    xml.Add(new XElement("PropertyGroup", new XElement("TargetFramework", framework)));
                    xml.Save(Path.Combine(destination.FullName, Path.GetFileName(project)));
                }
            }
            var config = XElement.Parse("<configuration><packageSources><clear/></packageSources></configuration>");
            config.Element("packageSources")!.Add(new XElement("add", new XAttribute("key", "local"), new XAttribute("value", Path.GetFullPath(Feed))));
            config.Save(Path.Combine(work.FullName, "NuGet.Config"));
            Run(
                ["dotnet", "publish", "SdkOrders/Orders.erlproj", "--disable-build-servers", "-c", "Release",
                "-m:1", "-p:ErlangBackend=Both", "-o", "out"],
                work.FullName,
                cache
            );
            using var configJson = System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(work.FullName, "out/Orders.runtimeconfig.json")));
            if (configJson.RootElement.GetProperty("runtimeOptions").GetProperty("tfm").GetString() != framework)
                throw new InvalidDataException("Wrong runtime for " + framework);
            foreach (string backend in new[] { "clr", "beam" })
            {
                string result = Run(["dotnet", "out/Orders.dll", "--erlang-backend=" + backend, "customer"], work.FullName, cache);
                if (result.Trim() != "42")
                    throw new InvalidDataException(DeliveryErrors.Consumer);
                Console.WriteLine($"PASS Orders {framework} {backend}: 42");
            }
        }
        finally
        {
            work.Delete(true);
        }
    }

    internal static string Run(string[] command, string? cwd = null, string? cache = null)
    {
        var info = new ProcessStartInfo(command[0]) { UseShellExecute = false, RedirectStandardOutput = cwd != null };
        foreach (string argument in command.Skip(1))
            info.ArgumentList.Add(argument);
        if (cwd != null)
        {
            info.WorkingDirectory = cwd;
            info.Environment["NUGET_PACKAGES"] = cache;
            info.Environment["MSBUILDDISABLENODEREUSE"] = "1";
        }
        using var process = Process.Start(info)!;
        string result = info.RedirectStandardOutput ? process.StandardOutput.ReadToEnd() : "";
        process.WaitForExit();
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"{DeliveryErrors.Process}: {command[0]} {command[1]} {result}");

        return result;
    }
}
