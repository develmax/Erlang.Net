#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$DirectRun,
    [Parameter(Mandatory)][string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [string]$Output = ('artifacts/trace-projection-' + [Guid]::NewGuid().ToString('N'))
)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$sdk = (Get-Command $DotNet -CommandType Application).Source
$oracle = (Resolve-Path -LiteralPath $OracleBin).ProviderPath
$run = (Resolve-Path -LiteralPath $DirectRun).ProviderPath
$cases = (Resolve-Path -LiteralPath 'tests/Erlang.Tests/Resources/Beam').ProviderPath
$proof = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $proof) { throw 'Use a fresh output directory' }
[IO.Directory]::CreateDirectory($proof) | Out-Null
$tool = "$run/ordinary/bin/Erlang.DirectOtpCompatibility/release/Erlang.DirectOtpCompatibility.dll"
$hostAssembly = "$run/ordinary/bin/Erlang.Tests/release/Erlang.Tests.dll"
$envKeys = 'ERL_FLAGS','ERL_ZFLAGS','ERL_AFLAGS','ERL_LIBS','ERL_ROOTDIR','ERLANG_HOME','DOTNET_PROCESSOR_COUNT'
$prior = @{}
foreach ($name in $envKeys) { $prior[$name] = [Environment]::GetEnvironmentVariable($name,'Process') }
try {
    foreach ($name in $envKeys) { [Environment]::SetEnvironmentVariable($name,$null,'Process') }
    $env:DOTNET_PROCESSOR_COUNT = '2'
    $env:ERL_FLAGS = '+S 1:1 +SDcpu 1 +SDio 1'
    Push-Location $proof
    try {
        Copy-Item -LiteralPath "$cases/trace_projection.erl" -Destination .
        & (Join-Path $oracle 'erlc') +beam_debug_info +deterministic trace_projection.erl
        if ($LASTEXITCODE) { throw 'Fixture compilation failed' }
        & (Join-Path $oracle 'escript') "$PSScriptRoot/capture.escript" trace_projection.etf
        if ($LASTEXITCODE) { throw 'Fixture capture failed' }
        foreach ($file in 'trace_projection.beam','trace_projection.etf') {
            if ((Get-FileHash $file).Hash -ne (Get-FileHash "$cases/$file").Hash) { throw $file }
        }
    } finally {
        Pop-Location
    }
    & $sdk $tool --admission "$run/beam_debug_info_SUITE.beam" > "$proof/after.json"
    if ($LASTEXITCODE) { throw 'Suite preparation failed' }
    $report = Get-Content -Raw "$proof/after.json" | ConvertFrom-Json
    if ($report.status -ne 'prepared' -or $report.Name -ne 'beam_debug_info_SUITE' -or
        $report.imageSha256 -ne '3E0A14B0D964B8DD1A62A08E16304206551A31B4C0EBF43BE5BCE08447D467AE') {
        throw 'Unexpected full image or admission verdict'
    }
    $arguments = @('--report',"$proof/host.json")
    foreach ($name in 'BeamExceptionProjectionNames','BeamTrimmedExceptionNames') {
        $source = Get-Content -Raw "tests/Erlang.Tests/Compiler/Integration/$name.cs"
        foreach ($match in [regex]::Matches($source,'"runtime/[^"]+"')) {
            $arguments += @('--case',$match.Value.Trim('"'))
        }
    }
    & $sdk $hostAssembly @arguments > "$proof/host.txt"
    if ($LASTEXITCODE) { throw 'Projection or trim check failed' }
    $tests = Get-Content -Raw "$proof/host.json" | ConvertFrom-Json
    if ($tests.Passed -ne 8 -or $tests.SelectedCount -ne 8) { throw 'Host coverage changed' }
    & (Join-Path $oracle 'escript') "$PSScriptRoot/whole.escript" $run "$proof/consumer-whole.etf"
    if ($LASTEXITCODE) { throw 'Could not select the complete suite image' }
    & $sdk $tool "$run/direct-otp.etf" Connected "$proof/consumer-whole.etf" > "$proof/whole.json"
    if ($LASTEXITCODE) { throw 'Full image consumer failed' }
    $consumer = Get-Content -Raw "$proof/whole.json" | ConvertFrom-Json
    $debug = @($consumer.consumers.Where({ $_.Module -eq $report.Name }))
    if ($consumer.total -ne 73 -or $consumer.passed -ne 73 -or $consumer.traces -ne 30 -or
        $debug.Count -ne 1 -or $debug[0].ImageSha256 -ne $report.imageSha256 -or $debug[0].Passed -ne 6) {
        throw 'Unexpected whole image coverage'
    }
    Write-Host "Trace projection reports in $proof"
} finally {
    foreach ($name in $envKeys) { [Environment]::SetEnvironmentVariable($name,$prior[$name],'Process') }
}
