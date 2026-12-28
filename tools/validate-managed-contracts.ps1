# Run against a trusted Windows OTP installation matching reference-baseline.json.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Installation
)
$ErrorActionPreference = 'Stop'
$repository = Split-Path $PSScriptRoot
$tool = Join-Path $PSScriptRoot 'Validation/Erlang.OtpUpdateAudit'
$escript = (Resolve-Path (Join-Path $Installation 'bin/escript.exe')).Path
$work = Join-Path $repository ('artifacts/managed-contracts/' + [guid]::NewGuid().ToString('N'))
$bin = Join-Path $work 'bin'
$report = Join-Path $work 'report.json'
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Contract evidence directory $work"

& $escript (Join-Path $tool 'contracts.escript') $work
if ($LASTEXITCODE -ne 0) { throw 'OTP contract capture failed.' }

dotnet build $tool -c Release -m:1 -o $bin
if ($LASTEXITCODE -ne 0) { throw 'Contract audit build failed.' }

dotnet (Join-Path $bin 'Erlang.OtpUpdateAudit.dll') --contracts $repository $work $report
if ($LASTEXITCODE -ne 0) { throw "Contract audit failed. See $work" }
Write-Host "Contract evidence saved in $report"
