$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$ref='D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/library376-official-compiler/installed'
$inputs=Get-Content "$root/comparison-inputs.json" -Raw | ConvertFrom-Json
$start=Get-Content "$root/started.json" -Raw | ConvertFrom-Json
foreach ($assembly in $start.Assemblies) {
    if ((Get-FileHash "$root/tool-bin/$($assembly.Name)").Hash -cne $assembly.Sha256) {
        throw "Changed candidate build identity: $($assembly.Name)"
    }
}
try {
    & "$root/measure.ps1" -Final | Set-Content "$root/final-verifier.stdout.log"
} catch {
    $_ | Out-String | Set-Content "$root/final-verifier.stderr.log"
    if (-not (Test-Path "$root/final-summary.json")) {throw}
}
$summary=Get-Content "$root/final-summary.json" -Raw | ConvertFrom-Json
$final=Get-Content "$root/final-comparison.json" -Raw | ConvertFrom-Json
if ((Get-FileHash $inputs.HistoricalWholeComparison).Hash -cne $inputs.HistoricalWholeComparisonSha256) {
    throw 'The historical comparison changed'
}
$before=Get-Content $inputs.HistoricalWholeComparison -Raw | ConvertFrom-Json
$baseline=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
foreach ($row in $before.Modules) {
    $baseline.Add($row.Beam,$row.Status)
}
if ($baseline.Count -ne 1366 -or $final.Count -ne 1366) {throw 'Invalid delta scope'}
$gains=[Collections.Generic.List[string]]::new()
$losses=[Collections.Generic.List[string]]::new()
foreach ($row in $final) {
    if ($baseline[$row.Path] -cne 'Equal' -and $row.Result.Status -ceq 'Equal') {
        $gains.Add($row.Path)
    }
    if ($baseline[$row.Path] -ceq 'Equal' -and $row.Result.Status -cne 'Equal') {
        $losses.Add($row.Path)
    }
}
@{HistoricalSource='Part 2047 direct emitter';Scope=$final.Count;New=$gains.ToArray();Lost=$losses.ToArray()} |
    ConvertTo-Json -Depth 4 | Set-Content "$root/historical-delta.json"
if ($summary.Counts.Equal -ne 1366) {exit 1}
$terms=foreach ($row in $final) {
    $relative=ConvertTo-Json -InputObject $row.Path -Compress
    $generated=ConvertTo-Json -InputObject $row.Generated -Compress
    "{$relative,$generated}"
}
('['+[Environment]::NewLine+($terms -join (','+[Environment]::NewLine))+[Environment]::NewLine+'].') |
    Set-Content "$root/native-manifest.terms"
$env:ERL_FLAGS='+S 1:1 +P 4096 +Q 1024 +SDcpu 1 +SDio 1 +A 1'
$env:ERL_CRASH_DUMP="$root/native-full.dump"
$eval=Get-Content "$root/prepare-verified-images.eval" -Raw
$nativeStart=Get-Date
& "$ref/bin/erl.exe" -noshell -eval $eval -extra "$root/native-manifest.terms" "$root/native-preparation.terms" 1> "$root/native-full.stdout.log" 2> "$root/native-full.stderr.log"
$exitCode=$LASTEXITCODE
@{Started=$nativeStart.ToString('o');Seconds=((Get-Date)-$nativeStart).TotalSeconds;Exit=$exitCode} |
    ConvertTo-Json | Set-Content "$root/native-full-receipt.json"
exit $exitCode
