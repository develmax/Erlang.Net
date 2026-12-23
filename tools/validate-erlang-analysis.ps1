param(
    [Parameter(Mandatory)][string]$Feed,
    [string]$OtpRoot,
    [string]$Work = (Join-Path ([IO.Path]::GetTempPath()) ("erlang analysis " + [Guid]::NewGuid())))
$ErrorActionPreference = 'Stop'
$Feed = [Security.SecurityElement]::Escape((Resolve-Path $Feed).Path)
$Work = [IO.Path]::GetFullPath($Work)
New-Item -ItemType Directory "$Work/src" | Out-Null
$previous = $env:NUGET_PACKAGES
Push-Location $Work
try {
    $env:NUGET_PACKAGES = "$Work/cache"
    "<configuration><packageSources><clear/><add key='sdk' value='$Feed'/></packageSources></configuration>" | Set-Content NuGet.Config
    '<Project />' | Set-Content Directory.Build.props
    '<Project />' | Set-Content Directory.Build.targets
    '<Project Sdk="Erlang.Net.Sdk/0.1.0"><PropertyGroup><OutputType>Library</OutputType></PropertyGroup></Project>' | Set-Content example.erlproj
    @'
-module(leaf).
-export([fetch/0, accept/1, loop/1]).
fetch() -> {ok, bad}.
accept(X) when is_integer(X) -> X + 1.
loop(0) -> bad;
loop(N) -> loop(N-1).
'@ | Set-Content src/leaf.erl
    @'
-module(middle).
-export([read/0]).
read() -> {ok, X} = leaf:fetch(), X.
'@ | Set-Content src/middle.erl
    @'
-module(client).
-export([run/0, contract/0, branch/0, arithmetic/0, recur/0]).
run() -> leaf:accept(middle:read()).
-spec contract() -> integer().
contract() -> middle:read().
branch() -> case middle:read() of 1 -> one; _ -> other end.
arithmetic() -> middle:read() + 1.
-spec recur() -> integer().
recur() -> leaf:loop(3).
'@ | Set-Content src/client.erl
    function Invoke-AnalysisBuild([string]$Name, [bool]$Success, [string[]]$Options) {
        dotnet build example.erlproj -m:1 -v:minimal "-p:ErlangAnalysisReport=reports/$Name.sarif" @Options *> "$Name.log"
        if (($LASTEXITCODE -eq 0) -ne $Success) {
            Get-Content "$Name.log" | Select-Object -First 15 | Out-Host
            throw "Unexpected build exit for $Name"
        }
    }
    Invoke-AnalysisBuild warning $true @()
    $results = (Get-Content reports/warning.sarif -Raw | ConvertFrom-Json).runs[0].results
    $actual = ($results | ForEach-Object { "$($_.ruleId)@$($_.locations[0].physicalLocation.region.startLine)" }) -join ','
    if ($actual -ne 'ERL1006@3,ERL1001@5,ERL1009@6,ERL1008@7,ERL1001@9') { throw $actual }
    if (!(Select-String 'client.erl\(3,\d+\).*warning ERL1006' warning.log)) { throw 'Warning not logged' }
    'PASS inferred calls, transitive tuple extraction, recursive results, contracts, unreachable clauses and arithmetic'
    Invoke-AnalysisBuild strict $false @('--no-restore','-p:ErlangAnalysis=Error','-p:ErlangBackend=Beam')
    if (!(Select-String 'error ERL1006' strict.log) -or !(Test-Path reports/strict.sarif)) { throw 'No strict diagnostics' }
    'PASS strict Beam CI fails with report'
    Invoke-AnalysisBuild disabled $true @('--no-restore','-p:ErlangAnalysis=Off')
    if (Test-Path reports/disabled.sarif) { throw 'Unexpected report' }
    'PASS disabled mode'
    if ($OtpRoot) {
        New-Item -ItemType Directory oracle | Out-Null
        & "$OtpRoot/bin/erlc.exe" +debug_info -o oracle @((Get-ChildItem src/*.erl).FullName)
        if ($LASTEXITCODE) { throw 'erlc failed' }
        & "$OtpRoot/bin/dialyzer.exe" --build_plt --output_plt oracle/min.plt @((Get-ChildItem "$OtpRoot/lib/erts-*/ebin/erlang.beam").FullName) *> oracle/plt.log
        if ($LASTEXITCODE -notin 0,2 -or !(Test-Path oracle/min.plt)) { throw 'PLT failed' }
        & "$OtpRoot/bin/dialyzer.exe" --no_check_plt --plt oracle/min.plt oracle *> oracle/dialyzer.log
        if ($LASTEXITCODE -ne 2 -or !(Select-String 'client.erl:3:' oracle/dialyzer.log)) { throw 'Expected OTP call failure' }
        foreach ($pattern in 'The call leaf:accept', 'Invalid type specification for function client:contract', 'client.erl:6:35: The pattern', "The call erlang:'\+'", 'Invalid type specification for function client:recur') {
            if (!(Select-String $pattern oracle/dialyzer.log)) { throw "Missing Dialyzer finding $pattern" }
        }
        'PASS original OTP Dialyzer confirms all five findings'
    }
    (Get-Content src/leaf.erl -Raw).Replace('bad', '1') | Set-Content src/leaf.erl
    Invoke-AnalysisBuild corrected $true @('--no-restore','-p:ErlangAnalysis=Error','-p:ErlangBackend=Both')
    if ((Get-Content reports/corrected.sarif -Raw | ConvertFrom-Json).runs[0].results.Count) { throw 'Stale diagnostics' }
    'PASS corrected leaf clears the entire chain in Both mode'
    Invoke-AnalysisBuild repeat $true @('--no-restore','-p:ErlangAnalysis=Error','-v:normal')
    if (!(Get-Content reports/repeat.sarif -Raw | ConvertFrom-Json).runs[0].properties.cacheHit) { throw 'Expected clean cache hit' }
    $time = (Get-Item src/leaf.erl).LastWriteTimeUtc
    (Get-Content src/leaf.erl -Raw).Replace('{ok, 1}', '{ok, x}') | Set-Content src/leaf.erl -NoNewline
    (Get-Item src/leaf.erl).LastWriteTimeUtc = $time
    Invoke-AnalysisBuild invalidated $false @('--no-restore','-p:ErlangAnalysis=Error')
    if (!(Select-String 'error ERL1006' invalidated.log)) { throw 'Stale cache' }
    'PASS clean cache reused then invalidated despite preserved timestamp'
    dotnet msbuild example.erlproj -t:AnalyzeErlang -p:ErlangAnalysis=Error -p:ErlangAnalysisReport=reports/direct.sarif -v:q *> direct.log
    if (!$LASTEXITCODE -or !(Select-String 'ERL1006' direct.log)) { throw 'Expected standalone failure' }
    'PASS standalone strict analysis target'
    (Get-Content src/leaf.erl -Raw).Replace('{ok, x}', '{ok, 1}') | Set-Content src/leaf.erl
    dotnet publish example.erlproj -c Release -m:1 -p:ErlangAnalysis=Error -o publish -v:q *> publish.log
    if ($LASTEXITCODE -or !(Test-Path publish/example.dll) -or
        (Get-ChildItem publish -Recurse | Where-Object Name -Match 'LanguageServer|Erlang.Compiler|\.sarif|analysis.txt|Erlang.Net.Sdk')) {
        throw 'Unexpected publish inventory'
    }
    'PASS clean publish excludes analyzer, compiler, SDK and reports'
    Invoke-AnalysisBuild invalid $false @('--no-restore','-p:ErlangAnalysis=Unexpected')
    if (!(Select-String 'Expected ErlangAnalysis' invalid.log)) { throw 'Expected mode validation' }
    'PASS unsupported analysis mode rejected'
    New-Item -ItemType Directory shared | Out-Null
    @('-module(provider).', '-export([result/0]).', '-include("shared.hrl").', 'result() -> ?VALUE.') | Set-Content shared/provider.erl
    '-define(VALUE, wrong).' | Set-Content shared/shared.hrl
    @('-module(checks).', '-export([read/0]).', '-spec read() -> integer().', 'read() -> provider:result().') | Set-Content src/checks.erl
    (Get-Content example.erlproj -Raw).Replace('</Project>', '<ItemGroup><ErlangAnalysisInput Include="shared/*.erl;shared/*.hrl"/></ItemGroup></Project>') | Set-Content example.erlproj
    dotnet msbuild example.erlproj -t:AnalyzeErlang -p:ErlangAnalysis=Error -v:q *> shared.log
    if (!$LASTEXITCODE -or !(Select-String 'checks.erl.*ERL1001' shared.log)) { throw 'Expected external module finding' }
    '-define(VALUE, 7).' | Set-Content shared/shared.hrl
    dotnet msbuild example.erlproj -t:AnalyzeErlang -p:ErlangAnalysis=Error -v:q *> recovered.log
    if ($LASTEXITCODE) { throw 'Expected external module recovery' }
    'PASS explicitly supplied dependency source with header correction'
}
finally {
    Pop-Location
    $env:NUGET_PACKAGES = $previous
}
