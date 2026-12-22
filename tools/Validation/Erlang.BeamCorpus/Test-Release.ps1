param(
    [Parameter(Mandatory)][string]$Installation,
    [Parameter(Mandatory)][string]$OtpRepository,
    [Parameter(Mandatory)][string]$Work,
    [string]$CompilerRepository = ".",
    [ValidateRange(0, 4)][int]$Shard = 0
)
$ErrorActionPreference = 'Stop'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = '0'
$env:ERLANG_BEAM_CORPUS_SAVE_ALL = '1'
$env:ERLANG_BEAM_CORPUS_PROGRESS = '1'
$env:ERLANG_BEAM_CORPUS_TIMINGS = '1'
$source = (Resolve-Path $Installation).Path
$dir = (New-Item -ItemType Directory -Path $Work).FullName

$verify = "$PSScriptRoot/verify-release.py"
py -3 -B $verify before $source $dir $Shard
if ($LASTEXITCODE) { throw 'Invalid release reference' }
& "$PSScriptRoot/Prepare-ReleaseInputs.ps1" -Installation $source -OtpRepository $OtpRepository -Work $dir
dotnet build $PSScriptRoot -c Release -m:1 --nologo
if ($LASTEXITCODE) { throw 'BEAM compiler build failed' }
$profiles = "$PSScriptRoot/windows-profiles.py"
py -3 -B $profiles prepare $dir
if ($LASTEXITCODE) { throw 'Invalid compiler partition' }
$project = 'tools/Validation/Erlang.BeamCorpus'
$pin = (Get-Content "$PSScriptRoot/Baseline/windows-profiles.json" -Raw | ConvertFrom-Json).compiler
$control = (New-Item -ItemType Directory "$dir/base").FullName
git -C $CompilerRepository -c core.autocrlf=false archive --format=tar "--output=$dir/base.tar" $pin -- src $project Directory.Build.props licenses
if ($LASTEXITCODE) { throw "Missing prebuild compiler revision $pin" }
tar -xf "$dir/base.tar" -C $control
if ($LASTEXITCODE) { throw 'Prebuild extraction failed' }
Copy-Item "$PSScriptRoot/Program.cs" "$control/$project/" -Force
Copy-Item "$PSScriptRoot/Inputs/recipes/*" "$control/$project/Inputs/recipes/" -Recurse -Force
dotnet build "$control/$project" -c Release -m:1 --nologo
if ($LASTEXITCODE) { throw 'Prebuild compiler build failed' }
$env:ERLANG_CORPUS_CSHARP = '0'
foreach ($name in 'target','prebuilt') {
    $tree = if ($name -eq 'target') { $PSScriptRoot } else { "$control/$project" }
    $driver = "$tree/bin/Release/net10.0/Erlang.BeamCorpus.dll"
    $run = "$dir/$name"
    if (!(Get-Item "$run/queue.txt").Length) { continue }
    dotnet exec --fx-version 10.0.11 $driver $source "$run/report.json" "$dir/public-key" "$dir/headers" --modules-file "$run/queue.txt" --jobs 3
    if ($LASTEXITCODE -ne 0 -and !($name -eq 'target' -and $LASTEXITCODE -eq 1)) {
        throw "Compilation failed for $name with exit $LASTEXITCODE"
    }
}
py -3 -B $profiles assemble $dir
if ($LASTEXITCODE) { throw 'Compiler profile regression' }
py -3 -B $verify after $source $dir $Shard
if ($LASTEXITCODE) { throw 'BEAM comparison failed' }
