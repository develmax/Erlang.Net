# Run from the repository root after installing the freshly packed tool.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
$fixtures = Join-Path $PSScriptRoot 'cli-files'
$cli = (Resolve-Path 'artifacts/local-tool/erlang.exe').Path
$root = (New-Item -ItemType Directory -Path "artifacts/cli-$(New-Guid)").FullName
foreach ($module in 'plain','relative','nested','library','conditional','quoted') {
    $output = Join-Path $root "$module.g.cs"
    $options = @()
    if ($module -eq 'library') { $options += Join-Path $fixtures 'lib' }
    & $cli compile (Join-Path $fixtures "$module.erl") $output @options
    if ($LASTEXITCODE -ne 0 -or !(Test-Path $output -PathType Leaf)) { throw "CLI failed for $module" }
}
$failures = @{missing='epp.*include'; broken='transform.*undef'; mismatch='basename'; unbound='erl_lint.*unbound_var'}
foreach ($module in $failures.Keys) {
    $output = Join-Path $root "$module.g.cs"
    $diagnostic = & $cli compile (Join-Path $fixtures "$module.erl") $output 2>&1
    if ($LASTEXITCODE -eq 0 -or (Test-Path $output) -or "$diagnostic" -notmatch $failures[$module]) {
        throw "Unexpected rejection result for $module ($diagnostic)"
    }
}

# No ErlangSource, hybrid preprocessing, or implicit Compile items.
@'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net10.0</TargetFramework>
    <OutputType>Exe</OutputType>
    <EnableDefaultCompileItems>false</EnableDefaultCompileItems>
    <ErlangPreprocessEnabled>false</ErlangPreprocessEnabled>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Erlang.Net.CSharp" Version="0.1.0" />
    <Compile Include="Program.cs;plain.g.cs;relative.g.cs;nested.g.cs;library.g.cs;conditional.g.cs;quoted.g.cs" />
  </ItemGroup>
</Project>
'@ | Set-Content (Join-Path $root 'Cli.csproj')
@'
using System;
using Erlang;
using Erlang.Generated;

await using var runtime = new ProcessRuntime();
ErlangModule_plain.Register(runtime.Modules);
ErlangModule_relative.Register(runtime.Modules);
ErlangModule_nested.Register(runtime.Modules);
ErlangModule_library.Register(runtime.Modules);
ErlangModule_conditional.Register(runtime.Modules);
ErlangModule_quoted.Register(runtime.Modules);
// Expected terms from compile:file and Module:value() on OTP 29.1.1.
var process = runtime.Spawn(async context =>
{
    foreach (var (module, expected) in new (string, Term)[] {
        ("plain", Term.I(41)), ("relative", Term.I(42)), ("nested", Term.I(43)),
        ("library", Term.I(44)), ("conditional", Term.I(45)),
        ("quoted", Term.Tuple(Term.A("atom"), Term.I(1), Term.A("foo")))
    })
    {
        var actual = await runtime.Modules.Call(context, module, "value");
        Console.WriteLine($"{module} {actual}");
        if (!actual.Equals(expected)) throw new InvalidOperationException(module);
    }
    return Term.A("ok");
});
var reason = await process.Completion.WaitAsync(TimeSpan.FromSeconds(30));
if (!reason.Equals(Term.A("normal"))) throw new InvalidOperationException(reason.ToString());
'@ | Set-Content (Join-Path $root 'Program.cs')
$project = Join-Path $root 'Cli.csproj'
& dotnet restore $project --configfile artifacts/package-consumer/NuGet.Config
if ($LASTEXITCODE -ne 0) { throw 'CLI consumer restore failed' }
& dotnet build $project --no-restore -m:1
if ($LASTEXITCODE -ne 0) { throw 'CLI consumer build failed' }
& dotnet run --project $project --no-build
if ($LASTEXITCODE -ne 0) { throw 'CLI consumer execution failed' }
