param(
    [Parameter(Mandatory)][string]$Installation,
    [Parameter(Mandatory)][string]$OtpRepository,
    [Parameter(Mandatory)][string]$Work
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:ERLANG_BEAM_CORPUS_SAVE_ALL = '1'
$env:ERLANG_BEAM_CORPUS_PROGRESS = '1'
$env:ERLANG_BEAM_CORPUS_TIMINGS = '1'
$source = (Resolve-Path $Installation).Path
$dir = (New-Item -ItemType Directory -Path $Work).FullName
$scope = "$PSScriptRoot/../../../docs/validation/part-2593-compiler-passes/corpus"
$verify = "$PSScriptRoot/verify-release.py"
py -3 -B $verify before $source $dir
if ($LASTEXITCODE) { throw 'Invalid release reference' }
& "$PSScriptRoot/Prepare-ReleaseInputs.ps1" -Installation $source -OtpRepository $OtpRepository -Work $dir
dotnet build $PSScriptRoot -c Release -m:1 --nologo
if ($LASTEXITCODE) { throw 'BEAM compiler build failed' }
$driver = "$PSScriptRoot/bin/Release/net10.0/Erlang.BeamCorpus.dll"
dotnet exec --fx-version 10.0.11 $driver $source "$dir/report.json" "$dir/public-key" "$dir/headers" --modules-file "$scope/all.txt" --jobs 3
$compilerExit = $LASTEXITCODE
py -3 -B $verify after $source $dir
if ($compilerExit -or $LASTEXITCODE) { throw "BEAM comparison failed, compiler exit $compilerExit" }
