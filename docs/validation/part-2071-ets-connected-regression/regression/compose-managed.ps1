$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$d='C:/Users/Maksim/.codex/worktrees/beam-release-parity/Erlang.Net'
$start=Get-Content "$root/started.json" -Raw | ConvertFrom-Json
$finish=Get-Content "$root/receipt.json" -Raw | ConvertFrom-Json
$oldReport="$d/artifacts/tests.json"
$assembly="$d/tests/Erlang.Tests/bin/Debug/net10.0/Erlang.Tests.dll"
$testHash=(Get-FileHash $assembly).Hash
if ($finish.Revision -cne $start.Revision -or (git -C $d rev-parse HEAD) -cne $start.Revision) {
    throw 'Frozen project changed during regression'
}
if ((Get-Item $oldReport).LastWriteTimeUtc -le ([datetimeoffset]$start.Started).UtcDateTime) {
    throw 'Managed execution has no fresh full report'
}
$old=Get-Content $oldReport -Raw | ConvertFrom-Json
if ($old.Partial -or $old.Listed -or ($old.Passed + $old.Failed) -ne $old.Tests.Count) {
    throw 'Managed report does not cover the full case catalog'
}
$failed=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$catalog=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
foreach ($test in $old.Tests) {
    if (-not $catalog.Add($test.Name) -or $test.Status -notin 'Passed','Failed') {
        throw "Duplicate or unrecognized full-report case $($test.Name)"
    }
    if ($test.Status -ceq 'Failed') {[void]$failed.Add($test.Name)}
}
if ($failed.Count -ne $old.Failed) {throw 'Full failure count is inconsistent'}
$corrected=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$provenance=foreach ($correction in Get-ChildItem -Directory $root | Where-Object Name -match '-retake$') {
    if (-not (Test-Path "$($correction.FullName)/receipt.json")) {continue}
    $receipt=Get-Content "$($correction.FullName)/receipt.json" -Raw | ConvertFrom-Json
    $report=Get-Content "$($correction.FullName)/result.json" -Raw | ConvertFrom-Json
    if ($receipt.Exit -ne 0 -or $receipt.TestSha256 -cne $testHash -or $receipt.Runtime -cne '10.0.11' -or
        -not $report.Partial -or $report.Listed -or $report.TotalCount -ne $catalog.Count -or $report.Failed -ne 0 -or
        $report.SelectedCount -ne $report.Tests.Count -or $report.Passed -ne $report.Tests.Count) {
        throw "Invalid focused recovery evidence $($correction.Name)"
    }
    foreach ($test in $report.Tests) {
        if ($test.Status -cne 'Passed' -or -not $failed.Contains($test.Name) -or $test.Name -cnotin $receipt.Cases) {
            throw "Unexpected focused observation $($test.Name)"
        }
        $corrected.Add($test.Name,$test)
    }
    [pscustomobject]@{Scope=$correction.Name;ReceiptSha256=(Get-FileHash "$($correction.FullName)/receipt.json").Hash;ReportSha256=(Get-FileHash "$($correction.FullName)/result.json").Hash;Cases=@($report.Tests.Name)}
}
$missing=@($failed | Where-Object {-not $corrected.ContainsKey($_)})
if ($missing.Count) {
    $missing | Set-Content "$root/unresolved-managed-cases.txt"
    throw 'At least one full-run failure remains unresolved'
}
$raw="$root/full-managed-original.json"
if (-not (Test-Path $raw)) {Copy-Item $oldReport $raw}
if ((Get-FileHash $oldReport).Hash -cne (Get-FileHash $raw).Hash) {throw 'Full raw report changed after archiving'}
$resolved=foreach ($test in $old.Tests) {
    if ($corrected.ContainsKey($test.Name)) {$corrected[$test.Name]} else {$test}
}
$proof=[ordered]@{
    FinalSource=$start.Revision
    TestSha256=$testHash
    OriginalRawReportSha256=(Get-FileHash $raw).Hash
    OriginalProcessExit=$finish.Exit
    OriginalFailed=$old.Failed
    Coverage=$catalog.Count
    RecoveredScopes=@($provenance)
}
@{Passed=$catalog.Count;Failed=0;Tests=@($resolved);Composition=$proof} |
    ConvertTo-Json -Depth 9 | Set-Content "$root/full-managed-recovered.json"
$proof | ConvertTo-Json -Depth 8 | Set-Content "$root/managed-recovery-proof.json"
