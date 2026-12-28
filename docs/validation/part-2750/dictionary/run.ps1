param(
    [Parameter(Mandatory)][string]$Dotnet,
    [Parameter(Mandatory)][string]$Otp,
    [Parameter(Mandatory)][string]$Mixed,
    [Parameter(Mandatory)][string]$Stripped,
    [Parameter(Mandatory)][string]$Output,
    [string]$Tests = '',
    [string]$Repo = (Get-Location).Path
)

# Run in a separate PowerShell process. All paths to executables, repository
# and input directories are absolute. The output directory must be new.
$ErrorActionPreference = 'Stop'
$env:DOTNET_PROCESSOR_COUNT = '1'
$env:MSBUILDDISABLENODEREUSE = '1'
$env:UseSharedCompilation = 'false'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:ERL_FLAGS = '+S 1:1 +SDcpu 1 +SDio 1 +A 1'
$env:PYTHONDONTWRITEBYTECODE = '1'
if ((Test-Path -LiteralPath $Output) -or -not [IO.Path]::IsPathFullyQualified($Output)) {
    throw "Choose a new absolute output path"
}
$null = New-Item -ItemType Directory -Path $Output
$env:TEMP = $env:TMP = $env:TMPDIR = (New-Item -ItemType Directory -Path "$Output/tmp").FullName
$env:ERL_CRASH_DUMP = "$Output/tmp/erl_crash.dump"
$classic = "$Repo/docs/validation/part-2748/process/dictionary/run.py"
$probe = "$PSScriptRoot/source/replay.py"
$env:DOTNET_ROOT = Split-Path -Parent $Dotnet
$env:Path = "$env:DOTNET_ROOT;$env:Path"
foreach ($root in $Mixed, $Stripped) {
    if (-not [IO.Path]::IsPathFullyQualified($root)) { throw "Use absolute assembly paths" }
}
if (Test-Path -LiteralPath (Join-Path $Stripped 'Erlang.Runtime.Beam.dll')) {
    throw "The isolated build still includes the BEAM runtime"
}
if ($Tests) {
    $program = Join-Path $Tests 'Erlang.Tests.dll'
    $checks = Get-Content -LiteralPath "$PSScriptRoot/source/related.json" -Raw | ConvertFrom-Json
    $arguments = @($program, '--report', "$Output/dictionary-selected.report.json")
    foreach ($case in $checks) {
        $arguments += @('--case', $case)
    }
    Push-Location -LiteralPath $Repo
    try {
        & $Dotnet @arguments
        if ($LASTEXITCODE) { throw "Regression tests failed" }
    } finally {
        Pop-Location
    }
}
py -3 -B $classic $Dotnet $Otp $Mixed $Stripped "$Output/classic"
if ($LASTEXITCODE) { throw "Canonical dictionary replay failed" }
py -3 -B $probe capture "$Otp/bin/escript.exe" "$Output/native1" --schedulers 1
if ($LASTEXITCODE) { throw "OTP capture failed" }
py -3 -B $probe capture "$Otp/bin/escript.exe" "$Output/native2" --schedulers 2
if ($LASTEXITCODE) { throw "OTP capture failed" }
foreach ($file in Get-ChildItem -LiteralPath "$Output/native1" -Filter *.etf -File -Recurse) {
    $copy = Join-Path "$Output/native2" ([IO.Path]::GetRelativePath("$Output/native1", $file.FullName))
    if ((Get-FileHash -LiteralPath $copy).Hash -ne (Get-FileHash -LiteralPath $file.FullName).Hash) {
        throw "Different OTP streams"
    }
}
py -3 -B $probe probe $Dotnet $Mixed "$Output/native1" "$Output/mixed" --mode mixed
if ($LASTEXITCODE) { throw "Extended host matrix failed" }
py -3 -B $probe probe $Dotnet $Stripped "$Output/native2" "$Output/stripped" --mode stripped
if ($LASTEXITCODE) { throw "Extended stripped matrix failed" }
