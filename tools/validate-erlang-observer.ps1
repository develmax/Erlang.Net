param([Parameter(Mandatory)][string]$Feed, [Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$path = (Resolve-Path $Feed).Path
$source = [Security.SecurityElement]::Escape($path)
if (Test-Path $Work) { throw 'Use a new folder' }
New-Item -ItemType Directory $Work | Out-Null
$old = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$PWD/packages"
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    "<configuration><packageSources><clear/><add key='local' value='$source'/></packageSources></configuration>" | Set-Content NuGet.Config
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings></PropertyGroup>
  <ItemGroup><PackageReference Include="Erlang.Net.Runtime" Version="0.1.0" /></ItemGroup>
</Project>
'@ | Set-Content Probe.csproj
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead((Join-Path $path 'Erlang.Net.Sdk.0.1.0.nupkg'))
    try {
        [IO.Compression.ZipFileExtensions]::ExtractToFile($zip.GetEntry('Sdk/DebugObserver.cs.txt'), "$PWD/Observer.cs")
    } finally { $zip.Dispose() }
    @'
using Erlang;
using System.Text.Json;
namespace Erlang.Generated;
internal sealed partial class DebugSession
{
    readonly object gate = new();
    readonly ProcessRuntime runtime = new();
    static async Task Main()
    {
        var observer = new DebugSession();
        await using var runtime = observer.runtime;
        RuntimeBootstrapEtsLibrary.Register(runtime, runtime.Modules);
        var actor = runtime.Spawn(async context =>
        {
            var tid = await runtime.Modules.Call(context, "ets", "new", Term.A("observer_table"), Term.List(Term.A("set")));
            for (int i = 0; i < 6; i++)
            {
                await runtime.Modules.Call(context, "ets", "insert", tid, Term.Tuple(Term.I(i), Term.I(21)));
                var json = JsonSerializer.SerializeToElement(observer.Observe());
                if (!json.GetProperty("tables")[0].GetString().Contains("observer_table · " + (i + 1) + " objects · " + context.Self)) throw new Exception("table");
                if (i == 5 && !json.GetProperty("alerts").EnumerateArray().Any(x => x.GetString().StartsWith("ETS object count"))) throw new Exception("growth");
            }
            var size = await runtime.Modules.Call(context, "ets", "info", tid, Term.A("size"));
            if (!size.Equals(Term.I(6))) throw new Exception("unexpected size");
            Console.WriteLine("PASS Observer reports ETS owner and six objects, growth warning and unchanged table size");
            // Only the synthetic application forces GC. The inspector must not do so.
            var retained = new List<byte[]>();
            for (int i = 0; i < 4; i++)
            {
                retained.Add(new byte[3 * 1024 * 1024]);
                GC.Collect(2, GCCollectionMode.Forced, blocking: true);
                var before = GC.CollectionCount(2);
                var reading = JsonSerializer.SerializeToElement(observer.Observe());
                if (before != GC.CollectionCount(2)) throw new Exception("unexpected full GC");
                if (i == 3 && !reading.GetProperty("alerts").EnumerateArray().Any(x => x.GetString().StartsWith("Live heap grew"))) throw new Exception("heap trend");
            }
            GC.KeepAlive(retained);
            Console.WriteLine("PASS Observer detects deliberate retained heap growth across four application-triggered GCs");
            return size;
        });
        var exit = await actor.Completion;
        if (!exit.Equals(Term.A("normal"))) throw new Exception(exit.ToString());
    }
}
'@ | Set-Content Program.cs
    dotnet run --project Probe.csproj -c Release
    if ($LASTEXITCODE) { throw 'Probe failed' }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $old
}
