#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OtpCheckout,
    [Parameter(Mandatory)][string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [string]$NoOriginalTargets = 'docs/validation/part-2745/managed/NoOriginal.targets',
    [string]$Output = ('artifacts/core-utilities-' + [Guid]::NewGuid().ToString('N')),
    [switch]$WithTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$expected = [ordered]@{
    # exports, imports, observations, exception traces, mixed calls, callback traces
    cerl_trees = @(12,125,3817,1866,4,1620)
    cerl_clauses = @(7,21,3402,765,14,0)
}
$tag = 'OTP-29.2.1'
$commit = '6c3c93a67d57d665c2fe204fcf587cb22eaf328f'
$tool = 'tools/Validation/Erlang.CoreUtilitiesCompatibility'
$vendor = 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp'
$compiler = 'src/Otp/Original/Development/Erlang.Otp.Compiler.Beam/Otp'
$runner = 'bin/Erlang.CoreUtilitiesCompatibility/release/Erlang.CoreUtilitiesCompatibility.dll'
$targets = (Resolve-Path -LiteralPath $NoOriginalTargets).ProviderPath
$otp = (Resolve-Path -LiteralPath $OtpCheckout).ProviderPath
$oracle = (Resolve-Path -LiteralPath $OracleBin).ProviderPath
$escript = (Get-Command (Join-Path $oracle 'escript') -CommandType Application).Source
$sdk = (Get-Command $DotNet -CommandType Application).Source
$run = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $run) { throw "Use a fresh output directory. Already exists at $run" }
[IO.Directory]::CreateDirectory($run) | Out-Null
$common = @('-m:1','-c','Release','-p:UseSharedCompilation=false','-p:NuGetAudit=false')
$actual = git -C $otp rev-parse "$tag^{commit}"
if ($LASTEXITCODE -or $actual -ne $commit) { throw "Expected $tag at $commit" }

function Invoke-CoreUtilityReplay {
    param([string]$Name, [string]$Mode, [string]$Assembly)
    $consumer = if ($Name -eq 'cerl_trees') { 'core' } else { 'clauses' }
    $fixture = if ($Mode -eq 'Suite') { "$run/$consumer-suite.etf" } else { "$run/$Name.etf" }
    $backend = if ($Mode -eq 'Isolated') { 'Managed' } else { $Mode }
    $parameters = @($Assembly,$fixture,$backend)
    if ($backend -eq 'Beam') { $parameters += @($vendor,"$compiler/ebin") }
    $file = "$run/$Name-$Mode.json"
    & $sdk @parameters > $file 2> "$run/$Name-$Mode.progress.log"
    if ($LASTEXITCODE) { throw "Failed $Name $Mode. See $file" }
    $result = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $apis,$imports,$cases,$traces,$suite,$callbacks = $expected[$Name]
    $count = if ($Mode -eq 'Suite') { $suite } else { $cases }
    $owner = if ($Mode -eq 'Beam') { 'Beam' } else { 'Managed' }
    $strict = $backend -eq 'Managed'
    if ($result.module -ne $Name -or $result.backend -ne $owner -or
        $result.ManagedOnly -ne $strict -or $result.total -ne $count -or
        $result.passed -ne $count -or $result.failures.Count) {
        throw "Result, coverage or selected owner changed. See $file"
    }
    if ($Mode -ne 'Suite') {
        if ($result.BacktraceDepth -ne 32 -or
            $result.exports -ne $apis -or $result.imports -ne $imports -or
            $result.results -ne $cases -or $result.effects -ne $cases -or $result.callbacks -ne $callbacks -or
            $result.exceptions -ne $traces -or $result.traces -ne $traces -or
            $result.beamSha256 -ne (Get-FileHash "$compiler/ebin/$Name.beam").Hash) {
            throw "API, image digest, terms or trace count changed. See $file"
        }
    }
    Write-Host "$Name $Mode $count/$count"
}

$variables = 'PATH','ERL_LIBS','ERL_FLAGS','ERL_AFLAGS','ERL_ZFLAGS','ERL_ROOTDIR','ERLANG_HOME',
    'DOTNET_ROOT','DOTNET_PROCESSOR_COUNT','DOTNET_CLI_TELEMETRY_OPTOUT'
$saved = @{}
foreach ($name in $variables) { $saved[$name] = [Environment]::GetEnvironmentVariable($name, 'Process') }
try {
    foreach ($name in $variables) {
        if ($name.StartsWith('ERL')) { [Environment]::SetEnvironmentVariable($name, $null, 'Process') }
    }
    $env:DOTNET_ROOT = [IO.Path]::GetDirectoryName($sdk)
    $env:DOTNET_PROCESSOR_COUNT = '2'
    $env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
    $env:PATH = $oracle + [IO.Path]::PathSeparator + $env:DOTNET_ROOT + [IO.Path]::PathSeparator + $env:PATH
    $env:ERL_FLAGS = '+S 2:2 +SDcpu 1 +SDio 1'
    $version = & $sdk --version
    if ($LASTEXITCODE -or $version -ne '10.0.400') { throw 'Expected SDK 10.0.400' }
    foreach ($source in 'native_record_SUITE.erl','compile_SUITE.erl','core_SUITE_data/nif.erl') {
        $name = Split-Path $source -Leaf
        git -C $otp show "${tag}:lib/compiler/test/$source" > "$run/$name"
        if ($LASTEXITCODE) { throw "Missing $source at $tag" }
    }
    foreach ($source in 'sys_core_fold.erl','core_parse.hrl') {
        git -C $otp show "${tag}:lib/compiler/src/$source" > "$run/$source"
        if ($LASTEXITCODE) { throw "Missing $source at $tag" }
    }
    $sources = [ordered]@{
        'lib/compiler/src/cerl_trees.erl' = "$compiler/src/cerl_trees.erl"
        'lib/compiler/src/cerl_clauses.erl' = "$compiler/src/cerl_clauses.erl"
        'lib/compiler/src/sys_core_fold.erl' = "$compiler/src/sys_core_fold.erl"
        'lib/compiler/src/cerl.erl' = "$compiler/src/cerl.erl"
        'lib/compiler/src/core_parse.hrl' = "$compiler/src/core_parse.hrl"
        'lib/stdlib/src/io_lib.erl' = "$vendor/io_lib.erl"
    }
    foreach ($source in $sources.Keys) {
        $upstream = git -C $otp rev-parse "${tag}:$source"
        if ($LASTEXITCODE) { throw "Missing source $source at $tag" }
        $local = git hash-object --no-filters $sources[$source]
        if ($LASTEXITCODE -or $local -ne $upstream) { throw "Source mismatch for $source" }
    }
    & $escript "$tool/capture.escript" $run
    if ($LASTEXITCODE) { throw 'Core utility capture failed' }
    & $escript "$tool/suites.escript" $run
    if ($LASTEXITCODE) { throw 'Compiler helper baseline failed' }

    & $sdk build $tool @common --artifacts-path "$run/ordinary" > "$run/ordinary.log"
    if ($LASTEXITCODE) { throw "Build failed. See $run/ordinary.log" }
    foreach ($module in $expected.Keys) {
        foreach ($mode in 'Managed','Beam','Suite') {
            Invoke-CoreUtilityReplay $module $mode "$run/ordinary/$runner"
        }
    }

    & $sdk build $tool @common --artifacts-path "$run/stripped" -p:CoreUtilitiesManagedOnly=true "-p:CustomAfterMicrosoftCommonTargets=$targets" > "$run/stripped.log"
    if ($LASTEXITCODE) { throw "Isolated build failed. See $run/stripped.log" }
    $dir = Split-Path "$run/stripped/$runner"
    if ((Test-Path "$dir/Erlang.Runtime.Beam.dll") -or (Get-ChildItem $dir -Filter '*.beam' -Recurse)) {
        throw 'BEAM interpreter or image present'
    }
    $files = Get-ChildItem $dir -Filter '*.dll' -Recurse
    foreach ($file in $files) {
        # The Windows host copies its native variadic ABI bridge next to the managed assemblies.
        if ($file.Name -eq 'Erlang.Nif.WindowsVariadic.dll') {
            $native = 'src/Runtime/Erlang.Runtime.Core/runtimes/win-x64/native/Erlang.Nif.WindowsVariadic.dll'
            if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $native).Hash) { throw 'Unexpected NIF bridge' }
            continue
        }
        $assembly = [Reflection.Assembly]::LoadFile($file.FullName)
        if ($assembly.GetManifestResourceNames() -match 'PinnedOtp|\.beam$') {
            throw "Pinned resource found in $($file.Name)"
        }
    }
    $files.Name | Sort-Object | Set-Content "$run/isolated-assemblies.txt"
    if ($WithTests) {
        $tests = 'tests/Erlang.Tests'
        & $sdk build $tests @common --artifacts-path "$run/host" > "$run/host.log"
        if ($LASTEXITCODE) { throw "Host build failed. See $run/host.log" }
        $parameters = @('--report',"$run/host.json")
        foreach ($name in 'LibraryCollectionsNames','ManagedSetsTestNames','ManagedDictTestNames','ManagedGbTreesTestNames','ManagedGbSetsTestNames','ManagedArrayTestNames','ManagedSofsTestNames','ManagedCerlTestNames','ManagedCerlTreesTestNames','ManagedCerlClausesTestNames','BeamTrimmedExceptionNames') {
            $body = [IO.File]::ReadAllText("$tests/Compiler/Integration/$name.cs")
            foreach ($match in [regex]::Matches($body, '"(runtime/[^"]+)"')) {
                $parameters += @('--case',$match.Groups[1].Value)
            }
        }
        & $sdk "$run/host/bin/Erlang.Tests/release/Erlang.Tests.dll" @parameters > "$run/host-tests.log"
        if ($LASTEXITCODE) { throw "Host cases failed. See $run/host-tests.log" }
        $report = Get-Content "$run/host.json" -Raw | ConvertFrom-Json
        if ($report.SelectedCount -ne 43 -or $report.Passed -ne 43) { throw 'Host case count changed' }
    }
    foreach ($name in $variables) {
        if ($name -eq 'PATH' -or $name.StartsWith('ERL')) {
            [Environment]::SetEnvironmentVariable($name, $null, 'Process')
        }
    }
    foreach ($module in $expected.Keys) {
        Invoke-CoreUtilityReplay $module Isolated "$run/stripped/$runner"
    }
} finally {
    foreach ($name in $saved.Keys) {
        [Environment]::SetEnvironmentVariable($name, $saved[$name], 'Process')
    }
}
& $escript (Join-Path $PSScriptRoot 'report.escript') $run
if ($LASTEXITCODE) { throw "Could not aggregate reports in $run" }
Write-Host "Reports in $run"
