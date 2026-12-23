param([Parameter(Mandatory)][string]$Feed, [Parameter(Mandatory)][string]$Work)
$ErrorActionPreference = 'Stop'
$source = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
if (Test-Path $Work) { throw 'Use a new work folder' }
New-Item -ItemType Directory $Work | Out-Null
Copy-Item "$PSScriptRoot/../examples/HelloHybrid/arithmetic.erl" $Work
$old = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$PWD/packages"
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    "<configuration><packageSources><clear/><add key='local' value='$source'/></packageSources></configuration>" | Set-Content NuGet.Config
    @'
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType></PropertyGroup>
  <ItemGroup>
    <PackageReference Include="Erlang.Net.Hybrid" Version="0.1.0" />
    <ErlangSource Include="arithmetic.erl" />
  </ItemGroup>
</Project>
'@ | Set-Content Hybrid.csproj
    @'
using Erlang;
await using var runtime = new ProcessRuntime();
Erlang.Generated.ErlangModule_arithmetic.Register(runtime.Modules);
var actor = runtime.Spawn(async context =>
{
    var value = await runtime.Modules.Call(context, "arithmetic", "double", Term.I(21));
    if (!value.Equals(Term.I(42))) throw new System.Exception("wrong result");
    System.Console.WriteLine("PASS Hybrid C# calls arithmetic:double(21) = 42");
    return value;
});
if (!(await actor.Completion).Equals(Term.A("normal"))) throw new System.Exception("actor failed");
'@ | Set-Content Program.cs
    dotnet publish Hybrid.csproj -c Release -o out -v:q
    if ($LASTEXITCODE) { throw 'Hybrid publish failed' }
    if ((Test-Path packages/erlang.net) -or !(Test-Path packages/erlang.net.csharp)) { throw 'Unexpected package graph' }
    if (Test-Path out/Erlang.Compiler.dll) { throw 'Compiler in publication' }
    Write-Output 'PASS Hybrid cold restore, transitive CSharp and compiler-free publish'
    dotnet out/Hybrid.dll
    if ($LASTEXITCODE) { throw 'Hybrid execution failed' }
} finally {
    Pop-Location
    $env:NUGET_PACKAGES = $old
}
