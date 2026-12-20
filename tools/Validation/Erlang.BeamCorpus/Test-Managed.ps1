param(
    [Parameter(Mandatory)][string]$Installation,
    [Parameter(Mandatory)][string]$OtpRepository,
    [Parameter(Mandatory)][string]$Work,
    [int]$Jobs = 2
)
$ErrorActionPreference = 'Stop'
$diagnostics = Get-Content -LiteralPath "$PSScriptRoot/ManagedCorpusDiagnostics.json" -Raw | ConvertFrom-Json
$dir = (New-Item -ItemType Directory -Path $Work).FullName
$source = (Resolve-Path $Installation).Path
py -3 -B "$PSScriptRoot/verify-release.py" before $source $dir 0
if ($LASTEXITCODE) { throw $diagnostics.InvalidReleaseReference }
& "$PSScriptRoot/Prepare-ReleaseInputs.ps1" -Installation $source -OtpRepository $OtpRepository -Work $dir
dotnet build $PSScriptRoot -c Release -m:1 --nologo
if ($LASTEXITCODE) { throw $diagnostics.CompilerBuildFailed }
$previousManaged = $env:ERLANG_CORPUS_CSHARP
$previousProgress = $env:ERLANG_BEAM_CORPUS_PROGRESS
try {
    $env:ERLANG_CORPUS_CSHARP = '1'
    $env:ERLANG_BEAM_CORPUS_PROGRESS = '1'
    dotnet "$PSScriptRoot/bin/Release/net10.0/Erlang.BeamCorpus.dll" $source "$dir/report.json" "$dir/public-key" "$dir/headers" --modules-file "$dir/queue.txt" --jobs $Jobs
    $compilerExit = $LASTEXITCODE
    py -3 -B "$PSScriptRoot/verify-managed.py" $dir
    if ($compilerExit -or $LASTEXITCODE) { throw ($diagnostics.CorpusFailed -f $compilerExit) }
} finally {
    $env:ERLANG_CORPUS_CSHARP = $previousManaged
    $env:ERLANG_BEAM_CORPUS_PROGRESS = $previousProgress
}
