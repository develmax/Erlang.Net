using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Erlang.Net.VisualStudio;

internal static class LaunchProfile
{
    internal static string FindProject(string file)
    {
        for (var folder = new DirectoryInfo(Path.GetDirectoryName(file)); folder != null; folder = folder.Parent)
        {
            string[] candidates = Directory.GetFiles(folder.FullName, "*.erlproj");
            if (candidates.Length == 1)
                return candidates[0];
            if (candidates.Length > 1)
                break;
        }

        return null;
    }

    internal static async Task<string> Build(string project, string backend)
    {
        if (backend is not ("Clr" or "Beam") || !File.Exists(project))
            throw new ArgumentException("Choose an Erlang application and CLR or BEAM.");
        string directory = Path.GetDirectoryName(project);
        var start = new ProcessStartInfo(
            "dotnet",
            $"build \"{project}\" -t:Build -c Debug -v:q -p:ErlangDebug=true -getProperty:TargetPath,OutputType,ErlangBackend"
        )
        {
            WorkingDirectory = directory,
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        var serializer = new JavaScriptSerializer();
        string target;
        using (var process = Process.Start(start))
        {
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            await Task.Run(() => process.WaitForExit()).ConfigureAwait(false);
            string json = await stdout.ConfigureAwait(false);
            string error = await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0)
                throw new InvalidOperationException(error + Environment.NewLine + json);
            var result = serializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(json)["Properties"];
            if (result["OutputType"] != "Exe")
                throw new InvalidOperationException("Select an executable .erlproj.");
            if (result["ErlangBackend"] != "Both" && result["ErlangBackend"] != backend)
                throw new InvalidOperationException("Choose the compiled backend or set ErlangBackend to Both.");
            target = result["TargetPath"];
        }
        if (!File.Exists(target))
            throw new FileNotFoundException(target);
        string profile = Path.Combine(Path.GetDirectoryName(target), "Erlang." + backend + ".launch.json");
        string monitor = Guid.NewGuid().ToString("N");
        File.WriteAllText(
            profile,
            serializer.Serialize(new
            {
                version = "0.2.0",
                adapter = "dotnet.exe",
                adapterArgs = "\"" + target + "\" " + monitor,
                configurations = new[]
            {
                new { name = "Erlang " + backend, type = "erlang-net", request = "launch", backend,
                    program = target, cwd = directory, stopOnEntry = false, args = Array.Empty<string>() }
            }
            })
        );

        ProcessPanel.Session = monitor;

        return profile;
    }
}
