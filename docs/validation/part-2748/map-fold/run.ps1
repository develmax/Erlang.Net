#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OtpCheckout,
    [Parameter(Mandatory)][string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [string]$NoOriginalTargets = 'docs/validation/part-2745/managed/NoOriginal.targets',
    [string]$Output = ('artifacts/map-fold-' + [Guid]::NewGuid().ToString('N')),
    [switch]$WithTests
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$tool = 'tools/Validation/Erlang.MapFoldCompatibility'
$assembly = 'bin/Erlang.MapFoldCompatibility/release/Erlang.MapFoldCompatibility.dll'
$vendor = 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp'
$targets = (Resolve-Path -LiteralPath $NoOriginalTargets).ProviderPath
$otp = (Resolve-Path -LiteralPath $OtpCheckout).ProviderPath
$oracle = (Resolve-Path -LiteralPath $OracleBin).ProviderPath
$escript = (Get-Command (Join-Path $oracle 'escript') -CommandType Application).Source
$sdk = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source
$run = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $run) { throw "Use a fresh output directory. Already exists at $run" }
[IO.Directory]::CreateDirectory($run) | Out-Null
$common = @('-m:1','-c','Release','-p:UseSharedCompilation=false','-p:NuGetAudit=false')
$commit = git -C $otp rev-parse 'OTP-29.2.1^{commit}'
if ($LASTEXITCODE -or $commit -cne '6c3c93a67d57d665c2fe204fcf587cb22eaf328f') { throw 'Unexpected OTP checkout' }
git -C $otp show 'OTP-29.2.1:lib/stdlib/src/maps.erl' > "$run/maps.erl"
if ($LASTEXITCODE -or (Get-FileHash "$run/maps.erl").Hash -cne (Get-FileHash "$vendor/maps.erl").Hash -or
    (Get-FileHash "$vendor/maps.erl").Hash -cne '350C707FF10180E1677CD911A4E981ABCCE2207DB69CE5C986BB1C000D69A816' -or
    (Get-FileHash "$vendor/maps.beam").Hash -cne 'DCDBAF8551AE63258BDA7BC1415C7DCD2D3310AAA9036A34BD09F24E90966454') {
    throw 'Unexpected maps source or image'
}

function Invoke-FoldReplay {
    param([string]$Mode,[string]$Directory)
    $file = "$run/$Mode.json"
    & $sdk "$run/$Directory/$assembly" "$run/fold.etf" $Mode > $file 2> "$run/$Mode.err"
    if ($LASTEXITCODE) { throw "Failed $Mode. See $file and $run/$Mode.err" }
    $result = Get-Content -Raw -LiteralPath $file | ConvertFrom-Json
    if ($result.total -ne 108 -or $result.exceptions -ne 82 -or $result.groups.Count -ne 7 -or
        $result.ManagedOnly -ne ($Mode -ne 'Beam') -or $result.mode -cne $Mode -or
        $result.passed -ne $result.total -or $result.results -ne $result.total -or
        $result.traces -ne $result.exceptions -or $result.failures.Count) {
        throw "Unexpected result, coverage or owner in $file"
    }
    Write-Host "maps fold $Mode $($result.passed)/$($result.total), stacks $($result.traces)/$($result.exceptions)"
}

$variables = @('PATH','ERL_FLAGS','ERL_AFLAGS','ERL_ZFLAGS','ERL_LIBS','ERL_EPMD_PORT','ERL_CRASH_DUMP')
$saved = @{}
foreach ($name in $variables) { $saved[$name] = [Environment]::GetEnvironmentVariable($name,'Process') }
try {
    foreach ($name in $variables) {
        if ($name -ne 'PATH') { [Environment]::SetEnvironmentVariable($name,$null,'Process') }
    }
    $env:PATH = $oracle + [IO.Path]::PathSeparator + $saved.PATH
    $env:ERL_CRASH_DUMP = "$run/erl_crash.dump"
    & $escript "$tool/capture.escript" $run
    if ($LASTEXITCODE) { throw 'OTP oracle capture failed' }
    $capture = Get-Content "$run/oracle.json" -Raw | ConvertFrom-Json
    if ($capture.total -ne 108 -or $capture.exceptions -ne 82) { throw 'Unexpected OTP coverage' }
    & $sdk build $tool @common --artifacts-path "$run/ordinary" > "$run/ordinary.log"
    if ($LASTEXITCODE) { throw "Compatibility build failed. See $run/ordinary.log" }
    foreach ($mode in 'Managed','Beam') { Invoke-FoldReplay $mode ordinary }
    if ($WithTests) {
        $tests = 'tests/Erlang.Tests'
        & $sdk build $tests @common --artifacts-path "$run/ordinary" > "$run/host.log"
        if ($LASTEXITCODE) { throw "Host build failed. See $run/host.log" }
        $parameters = @('--report',"$run/host.json")
        $body = [IO.File]::ReadAllText("$tests/Compiler/Integration/MapFoldBoundaryNames.cs")
        foreach ($match in [regex]::Matches($body, '"(runtime/[^"]+)"')) {
            $parameters += @('--case',$match.Groups[1].Value)
        }
        & $sdk "$run/ordinary/bin/Erlang.Tests/release/Erlang.Tests.dll" @parameters > "$run/host-tests.log"
        if ($LASTEXITCODE) { throw "Host checks failed. See $run/host-tests.log" }
        $report = Get-Content "$run/host.json" -Raw | ConvertFrom-Json
        if ($report.SelectedCount -ne 5 -or $report.Passed -ne 5) { throw 'Host count changed' }
    }
    & $sdk build $tool @common --artifacts-path "$run/stripped" -p:MapFoldManagedOnly=true "-p:CustomAfterMicrosoftCommonTargets=$targets" > "$run/stripped.log"
    if ($LASTEXITCODE) { throw "Stripped build failed. See $run/stripped.log" }
    $dir = Split-Path "$run/stripped/$assembly"
    $files = Get-ChildItem -LiteralPath $dir -Filter '*.dll' -Recurse
    foreach ($file in $files) {
        if ($file.Name -eq 'Erlang.Nif.WindowsVariadic.dll') {
            $native = 'src/Runtime/Erlang.Runtime.Core/runtimes/win-x64/native/Erlang.Nif.WindowsVariadic.dll'
            if ((Get-FileHash $file.FullName).Hash -ne (Get-FileHash $native).Hash) { throw 'Unexpected NIF bridge' }
            continue
        }
        $binary = [Reflection.Assembly]::LoadFile($file.FullName)
        if ($binary.GetManifestResourceNames() -match 'PinnedOtp|\.beam$') { throw "Pinned resource found in $($file.Name)" }
    }
    $files.Name | Sort-Object | Set-Content "$run/isolated-assemblies.txt"
    foreach ($name in $variables) { [Environment]::SetEnvironmentVariable($name,$null,'Process') }
    Invoke-FoldReplay Isolated stripped
} finally {
    foreach ($name in $saved.Keys) { [Environment]::SetEnvironmentVariable($name,$saved[$name],'Process') }
}
Get-FileHash "$run/fold.etf" | Select-Object -ExpandProperty Hash
Write-Host "Reports in $run"
