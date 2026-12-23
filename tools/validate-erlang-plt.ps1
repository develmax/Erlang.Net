param(
    [Parameter(Mandatory)][string]$Feed,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang plt " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$Work = [IO.Path]::GetFullPath($Work)
if (Test-Path $Work) { throw 'Use a fresh disposable workspace.' }
$old = $env:NUGET_PACKAGES
New-Item -ItemType Directory "$Work/local","$Work/library/src","$Work/bridge/src","$Work/app/src","$Work/api" | Out-Null
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$Work/packages"
    "<configuration><packageSources><clear/><add key='test' value='local'/><add key='feed' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    function Invoke-Fixture([string]$Name, [string[]]$Options, [bool]$Success = $true) {
        dotnet @Options -m:1 -v:q *> "$Name.log"
        if (($LASTEXITCODE -eq 0) -ne $Success) {
            Get-Content "$Name.log" | Select-Object -First 8 | Out-Host
            throw "Unexpected exit code in $Name"
        }
    }
    function Read-Run {
        (Get-Content app/obj/Debug/net10.0/erlang/analysis.sarif -Raw | ConvertFrom-Json).runs[0]
    }
    function Invoke-Check([string]$Name) {
        Invoke-Fixture $Name @('msbuild','app/app.erlproj','-t:AnalyzeErlang')
        Read-Run
    }
    @'
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup><PackageId>Test.Numeric</PackageId><Version>1.0.0</Version><OutputType>Library</OutputType></PropertyGroup>
</Project>
'@ | Set-Content library/library.erlproj
    @'
-module(numeric).
-export([read/0, accept/1, typed/1]).
-export_type([count/0, secret/0]).
-type count() :: integer().
-opaque secret() :: integer().
read() -> private_value().
private_value() -> bad.
accept(X) when is_integer(X) -> X + 1.
-spec typed(integer()) -> integer().
typed(X) -> X.
'@ | Set-Content library/src/numeric.erl
    @('-module(policy).','-callback apply_value(integer()) -> integer().','-callback reset() -> ok.', '-optional_callbacks([reset/0]).') | Set-Content library/src/policy.erl
    Invoke-Fixture numeric @('pack','library/library.erlproj','-c','Release','-o','local')
    $zip = [IO.Compression.ZipFile]::OpenRead("$Work/local/Test.Numeric.1.0.0.nupkg")
    try {
        if ($zip.Entries | Where-Object FullName -Match '\.(erl|hrl)$|project.plt|Erlang.Analysis.dll') { throw 'Non-public inputs leaked' }
        $reader = [IO.StreamReader]::new($zip.GetEntry('erlang/net10.0/analysis.v3.json').Open())
        try { $raw = $reader.ReadToEnd() } finally { $reader.Dispose() }
        $table = $raw | ConvertFrom-Json
        if ($table.Format -ne 3 -or $table.Otp -ne '29.2.1' -or $table.Modules[0].Functions.Count -ne 3 -or
            $raw.Contains('private_value') -or $raw.Contains('numeric.erl')) { throw 'Unexpected public table' }
    } finally { $zip.Dispose() }
    'PASS library includes only exported signatures and inferred results'
    @'
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup><PackageId>Test.Bridge</PackageId><Version>1.0.0</Version><OutputType>Library</OutputType></PropertyGroup>
  <ItemGroup><PackageReference Include="Test.Numeric" Version="1.0.0" /></ItemGroup>
</Project>
'@ | Set-Content bridge/bridge.erlproj
    @('-module(bridge).','-export([value/0]).','value() -> numeric:read().') | Set-Content bridge/src/bridge.erl
    Invoke-Fixture bridge @('pack','bridge/bridge.erlproj','-c','Release','-o','local')
    @'
<Project Sdk="Erlang.Net.Sdk/0.1.0">
  <PropertyGroup><OutputType>Library</OutputType></PropertyGroup>
  <ItemGroup><PackageReference Include="Test.Bridge" Version="1.0.0" /></ItemGroup>
</Project>
'@ | Set-Content app/app.erlproj
    @('-module(client).','-export([run/0, typed/0]).','run() -> numeric:accept(helper:load()).','typed() -> numeric:typed(bad).') | Set-Content app/src/client.erl
    @('-module(helper).','-export([load/0]).','load() -> bridge:value().') | Set-Content app/src/helper.erl
    @('-module(other).','-export([run/0]).','run() -> ok.') | Set-Content app/src/other.erl
    Invoke-Fixture app @('build','app/app.erlproj')
    $run = Read-Run
    if (($run.results.ruleId -join ',') -ne 'ERL1006,ERL1002' -or $run.properties.packages.Count -ne 2) { throw ($run | ConvertTo-Json -Depth 8) }
    'PASS direct and transitive restored packages provide inferred and declared types'
    $run = Invoke-Check repeat
    if ($run.properties.reused.Count -ne 3 -or $run.results.Count -ne 2) { throw 'Warnings disappeared on reuse' }
    'PASS warm summaries preserve diagnostics'
    (Get-Content app/src/helper.erl -Raw).Replace('bridge:value()', '1') | Set-Content app/src/helper.erl
    $run = Invoke-Check edited
    if (($run.properties.analyzed -join ',') -ne 'client,helper' -or ($run.properties.reused -join ',') -ne 'other' -or
        ($run.results.ruleId -join ',') -ne 'ERL1002') { throw ($run | ConvertTo-Json -Depth 8) }
    'PASS changing helper reanalyzes its caller and retains unrelated module'
    $local = 'app/obj/Debug/net10.0/erlang/project.plt.json'
    'broken' | Set-Content $local
    $run = Invoke-Check broken
    if ($run.properties.analyzed.Count -ne 3 -or $run.results.Count -ne 1) { throw 'Local table recovery failed' }
    'PASS corrupt local cache rebuilt'
    $dep = 'packages/test.numeric/1.0.0/erlang/net10.0/analysis.v3.json'
    try {
        $raw.Replace('"Format":3','"Format":99') | Set-Content $dep
        Invoke-Fixture version @('msbuild','app/app.erlproj','-t:AnalyzeErlang','-p:ErlangAnalysis=Error') $false
        if ('ERL1012' -notin (Read-Run).results.ruleId) { throw 'Version mismatch did not surface' }
    } finally { $raw | Set-Content $dep -NoNewline }
    'PASS incompatible package format diagnosed in strict mode'
    @('-module(helper).','-export([load/0]).','load() -> bridge:value().') | Set-Content app/src/helper.erl
    $run = Invoke-Check recovered
    if ($run.results.Count -ne 2) { throw 'Package recovery failed' }
    'PASS restored tables recover after incompatible input'
    @('-module(beh).','-behaviour(policy).','-export([run/0]).','-spec run() -> numeric:count().','run() -> bad.') | Set-Content app/src/beh.erl
    $run = Invoke-Check contract
    $codes = ($run.results | Where-Object { $_.locations[0].physicalLocation.artifactLocation.uri.EndsWith('/beh.erl') }).ruleId
    if (($codes -join ',') -ne 'ERL1005,ERL1001') { throw ($run | ConvertTo-Json -Depth 8) }
    'PASS packaged public type and required callback, optional callback excluded'
    (Get-Content app/src/beh.erl -Raw).Replace('numeric:count()', 'numeric:secret()').Replace('run/0','run/0, apply_value/1') | Set-Content app/src/beh.erl
    'apply_value(X) -> X.' | Add-Content app/src/beh.erl
    $run = Invoke-Check opaque
    if ($run.results.Count -ne 2) { throw 'Opaque representation exposed or callback not resolved' }
    'PASS opaque type stays abstract'
    '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net10.0</TargetFramework><OutputType>Exe</OutputType><ImplicitUsings>enable</ImplicitUsings></PropertyGroup><ItemGroup><PackageReference Include="Erlang.Analysis" Version="0.1.0" /></ItemGroup></Project>' | Set-Content api/Standalone.csproj
    @'
using Erlang.Analysis;
var table = NuGetAnalysis.Load("app/obj/project.assets.json", "net10.0").Table;
object[] Atom(string value) => ["atom", 1, value];
object[] call = ["call", 1, new object[] { "remote", 1, Atom("numeric"), Atom("accept") }, new List<object> { Atom("bad") }];
object[] clause = ["clause", 1, new List<object>(), new List<object>(), new List<object> { call }];
var module = new AnalysisModule("sample", [new object[] { "function", 1, "run", 0, new List<object> { clause } }]);
var inputs = new Dictionary<string, string> { ["sample"] = "sample-v1" };
var result = AnalysisModule.Update([module], inputs, new(), table);
if (module.Findings.Single().Code != "impossible-call") throw new Exception("No finding");
result.Cache.Write("local.plt");
var prior = PersistentLookupTable.Read("local.plt");
var warm = AnalysisModule.Update([module], inputs, prior, table);
if (warm.Reused.Single() != "sample" || module.Findings.Single().Code != "impossible-call") throw new Exception("Warm cache");
var removed = AnalysisModule.Update([module], inputs, prior, new());
if (removed.Reused.Length != 0 || module.Findings.Count != 0) throw new Exception("Removed dependency");
'@ | Set-Content api/Program.cs
    Invoke-Fixture standalone @('build','api/Standalone.csproj')
    if (Get-ChildItem api/bin -Recurse | Where-Object Name -Match 'Erlang.Compiler|LanguageServer') { throw 'Unexpected standalone dependency' }
    dotnet api/bin/Debug/net10.0/Standalone.dll *> standalone-run.log
    if ($LASTEXITCODE) { throw 'Standalone analysis failed' }
    'PASS independent C# consumer, persisted round trip and removal of provider'
    foreach ($kind in 'Unified','Split') {
        $project = (Get-Content library/library.erlproj -Raw).Replace('Test.Numeric', "Test.$kind")
        $project | Set-Content library/library.erlproj
        Invoke-Fixture $kind @('pack','library/library.erlproj','-c','Release','-o','variants',"-p:ErlangPackageLayout=$kind",'-p:ErlangBackend=Both')
        $artifacts = @(Get-ChildItem "variants/Test.$kind*.nupkg")
        $expected = if ($kind -eq 'Split') { 3 } else { 1 }
        if ($artifacts.Count -ne $expected) { throw "Missing $kind packages" }
        foreach ($item in $artifacts) {
            $zip = [IO.Compression.ZipFile]::OpenRead($item.FullName)
            try {
                $reader = [IO.StreamReader]::new($zip.GetEntry('erlang/net10.0/analysis.v3.json').Open())
                try { if ($reader.ReadToEnd() -ne $raw) { throw "Different table in $item" } } finally { $reader.Dispose() }
            } finally { $zip.Dispose() }
        }
        $project.Replace("Test.$kind", 'Test.Numeric') | Set-Content library/library.erlproj
        "PASS $kind public table in all $expected packages"
    }
}
finally {
    Pop-Location
    $env:NUGET_PACKAGES = $old
}
