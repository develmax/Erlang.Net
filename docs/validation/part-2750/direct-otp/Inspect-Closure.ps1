#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Inventory,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Generator,
    [Parameter(Mandatory)][string]$OracleBin,
    [string]$DotNet = 'dotnet',
    [string]$Python = 'python'
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$escript = (Get-Command (Join-Path $OracleBin 'escript') -CommandType Application).Source
$sdk = (Get-Command $DotNet -CommandType Application | Select-Object -First 1).Source
$runtime = (Get-Command $Python -CommandType Application | Select-Object -First 1).Source
$tool = 'tools/Validation/Erlang.DirectOtpCompatibility'
$generatorPath = (Resolve-Path -LiteralPath $Generator).ProviderPath
$source = (Resolve-Path -LiteralPath $Inventory).ProviderPath
$destination = [IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $destination) { throw "Expected a new output path $destination" }
[IO.Directory]::CreateDirectory($destination) | Out-Null
& $escript "$tool/profile_sources.escript" $source $destination
if ($LASTEXITCODE) { throw 'Failed to cross-check the image inventory' }
& $runtime -B "$tool/candidate_graph.py" plan $source $destination
if ($LASTEXITCODE) { throw 'Failed to calculate static dependency closure' }
& $escript "$tool/candidate_metadata.escript" $destination
if ($LASTEXITCODE) { throw 'Failed to validate probe input metadata' }
& $sdk $generatorPath --inspect-direct-otp . "$destination/probe-inputs.json" > "$destination/probe-results.jsonl"
if ($LASTEXITCODE) { throw 'Interrupted candidate source probe' }
# Preserve each row literally and use one LF terminator on every platform.
$transcript = Join-Path $destination 'probe-results.jsonl'
$lines = [IO.File]::ReadAllText($transcript).ReplaceLineEndings([string][char]10)
[IO.File]::WriteAllText($transcript,$lines,[Text.UTF8Encoding]::new($false))
& $runtime -B "$tool/candidate_graph.py" report $source $destination
if ($LASTEXITCODE) { throw 'Failed to validate admission outcomes' }
Get-FileHash -LiteralPath "$destination/closure.md","$destination/closure.json" | Format-List Hash,Path
