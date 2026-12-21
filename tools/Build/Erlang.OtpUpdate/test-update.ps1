param(
    [Parameter(Mandatory)][string]$Tool,
    [Parameter(Mandatory)][string]$OtpGit,
    [Parameter(Mandatory)][string]$Output,
    [Parameter(Mandatory)][string]$Archive,
    [string]$CompletedStage
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (Test-Path -LiteralPath $Output) { throw 'Use a fresh test directory' }
$pin = (Get-FileHash reference-baseline.json).Hash
$target = '6c3c93a67d57d665c2fe204fcf587cb22eaf328f'
$hash = 'de29ffc872567d271d1ef94a8d174dbfcd63e44700540e3130571ced09eabb8f'
function Assert-UpdateCheck([bool]$Condition, [string]$Reason) {
    if (!$Condition) { throw $Reason }
}
function Test-UpdateRejection([string[]]$Arguments, [int]$Expected, [string]$Message) {
    $log = & dotnet $Tool @Arguments 2>&1 | Out-String
    Assert-UpdateCheck ($LASTEXITCODE -eq $Expected -and $log.Contains($Message)) $log
}
Test-UpdateRejection @('analyze','29.2.1/../x',$OtpGit,$Output) 2 'VERSION'
Test-UpdateRejection @('analyze','29.1.1',$OtpGit,$Output) 1 'baseline'
Test-UpdateRejection @('analyze','29.2.1',$OtpGit,'src/new-candidate') 1 'outside'
foreach ($run in 'one','two') {
    dotnet $Tool analyze 29.2.1 $OtpGit "$Output/$run"
    Assert-UpdateCheck ($LASTEXITCODE -eq 0) 'Analysis failed'
}
foreach ($file in 'report.json','paths.tsv','pins.txt','contracts.diff','modules.diff') {
    Assert-UpdateCheck ((Get-FileHash "$Output/one/$file").Hash -eq (Get-FileHash "$Output/two/$file").Hash) $file
}
$report = Get-Content "$Output/one/report.json" -Raw | ConvertFrom-Json
Assert-UpdateCheck ($report.commit -eq $target -and $report.paths -eq 488 -and !$report.promotionReady) 'Wrong target'
Assert-UpdateCheck ($report.applications.Count -eq 36 -and @($report.applications | Where-Object { $_.from -ne $_.to }).Count -eq 23) 'Application comparison'
Assert-UpdateCheck (($report.steps.tag -join ',') -eq 'OTP-29.1.2,OTP-29.1.3,OTP-29.2,OTP-29.2.1') 'Intermediate tags'
$contracts = Get-Content "$Output/one/contracts.diff" -Raw
Assert-UpdateCheck ($contracts.Contains('cmp_term/4') -and $contracts.Contains('put_record')) 'Missing contracts'
Test-UpdateRejection @('analyze','29.2.1',$OtpGit,"$Output/one") 1 'outside'
Test-UpdateRejection @('stage','29.2.1',$OtpGit,"$Output/bad",$Archive,('0' * 64)) 1 'SHA-256 mismatch'
Assert-UpdateCheck (!(Test-Path "$Output/bad/candidate")) 'Unverified archive was imported'
if (!$CompletedStage) {
    $CompletedStage = "$Output/full"
    dotnet $Tool stage 29.2.1 $OtpGit $CompletedStage $Archive $hash
    Assert-UpdateCheck ($LASTEXITCODE -eq 0) 'Candidate build failed'
}
$receipt = Get-Content "$CompletedStage/report.json" -Raw | ConvertFrom-Json
Assert-UpdateCheck ($receipt.compilerBuilt -and $receipt.archive -eq $hash -and $receipt.commit -eq $target) 'Stage receipt'
Assert-UpdateCheck ($receipt.beams -eq 1323 -and $receipt.recipes -eq 96 -and $receipt.'inputs.sha256' -eq 104) 'Stage coverage'
$api = Get-Content "$CompletedStage/exports.json" -Raw | ConvertFrom-Json
Assert-UpdateCheck ('io_lib:bprint/2' -in $api.added -and 'beam_ssa_type:opt_start/2' -in $api.removed) 'Export changes'
$items = Get-Content "$CompletedStage/import.json" -Raw | ConvertFrom-Json
Assert-UpdateCheck ($items.Count -eq $receipt.imported) 'Incomplete import manifest'
foreach ($item in $items) {
    Assert-UpdateCheck ((Get-FileHash -LiteralPath "$CompletedStage/candidate/$($item.Target)").Hash -eq $item.Sha256) $item.Path
}
Assert-UpdateCheck ((Get-FileHash reference-baseline.json).Hash -eq $pin) 'Active pin changed'
$probe = Join-Path $Output 'otp_update_probe.erl'
@'
-module(otp_update_probe).
-export([value/1]).
value(X) -> {ok, X + 1}.
'@ | Set-Content -LiteralPath $probe -Encoding utf8NoBOM
$beam = Join-Path $Output 'otp_update_probe.beam'
dotnet "$CompletedStage/candidate/tools/Build/Erlang.Tool/bin/Debug/net10.0/Erlang.Tool.dll" compile-beam $probe $beam
Assert-UpdateCheck ($LASTEXITCODE -eq 0) 'Generated compiler could not compile a module'
Assert-UpdateCheck ([Text.Encoding]::ASCII.GetString([IO.File]::ReadAllBytes($beam), 8, 4) -eq 'BEAM') 'Invalid image'
# Official OTP-29.2.1 win64 erlc +deterministic, exactly the module above.
Assert-UpdateCheck ((Get-FileHash $beam).Hash -eq 'ED531E13559F0A35BBB7FE1FADD2173FF5D61D41C50FC8B40C2B1D8A0C267BC8') 'Probe differs from OTP 29.2.1'
Write-Output "PASS: reproducible analysis, rejection cases, export changes, deterministic BEAM equality and $($items.Count) imported files."
