param([switch]$Final)
$ErrorActionPreference='Stop'
$root=$PSScriptRoot
$ref='D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/library376-official-compiler/installed'
$run=Get-Content "$root/started.json" -Raw | ConvertFrom-Json
$canonical=@(Get-Content "$root/canonical.txt")
if ((Get-FileHash "$root/canonical.txt").Hash -cne $run.ManifestSha256 -or $canonical.Count -ne 1366) {
    throw 'Canonical manifest identity or coverage changed'
}
$ownership=[Collections.Generic.Dictionary[string,string]]::new([StringComparer]::Ordinal)
$rows=[Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
$lanes=foreach ($lane in $run.Lanes) {
    $manifest="$($lane.Directory)/modules.txt"
    if ((Get-FileHash $manifest).Hash -cne $lane.ManifestSha256) {throw "Changed manifest $manifest"}
    $scope=@(Get-Content $manifest)
    if ($scope.Count -ne $lane.Count) {throw "Unexpected count in $manifest"}
    $set=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
    foreach ($path in $scope) {
        $ownership.Add($path,$lane.Label)
        [void]$set.Add($path)
    }
    $progress="$($lane.Directory)/candidate.json.progress.jsonl"
    $laneRows=0
    $journal=if (Test-Path -LiteralPath $progress) { @(Get-Content -LiteralPath $progress) }
    foreach ($line in $journal) {
        try {
            $row=$line | ConvertFrom-Json
        } catch {
            if ($Final -or $line -cne $journal[-1]) {throw}
            continue
        }
        $path=$row.Result.Beam
        if (-not $set.Remove($path)) {throw "Duplicate or unassigned observation: $path"}
        $rows.Add($path,[pscustomobject]@{
            Path=$path
            Lane=$lane.Label
            Result=$row.Result
            Milliseconds=$row.Milliseconds
            Generated="$($lane.Directory)/candidate.json.generated/$path"
        })
        $laneRows++
    }
    $receiptPath="$($lane.Directory)/receipt.json"
    $receipt=if (Test-Path -LiteralPath $receiptPath) {Get-Content $receiptPath -Raw | ConvertFrom-Json}
    if ($Final) {
        if ($null -eq $receipt -or $set.Count -ne 0) {throw "Lane $($lane.Label) did not complete"}
        $finalReport=Get-Content "$($lane.Directory)/candidate.json" -Raw | ConvertFrom-Json
        $actual=[Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
        foreach ($module in $finalReport.Modules) {
            if (-not $actual.Add($module.Beam) -or -not $rows.ContainsKey($module.Beam) -or
                $rows[$module.Beam].Lane -cne $lane.Label -or $rows[$module.Beam].Result.Status -cne $module.Status) {
                throw "Inconsistent final entry $($module.Beam)"
            }
        }
        if ($finalReport.Total -ne $lane.Count -or $actual.Count -ne $lane.Count) {
            throw "Final report coverage changed in $($lane.Label)"
        }
        if ($receipt.Exit -notin 0,1) {throw "Unexpected tool exit for $($lane.Label)"}
    }
    [pscustomobject]@{Lane=$lane.Label;Compared=$laneRows;Assigned=$lane.Count;Exit=$receipt.Exit}
}
if ($ownership.Count -ne 1366 -or @($canonical | Where-Object {-not $ownership.ContainsKey($_)}).Count) {
    throw 'Disjoint assignments do not cover the canonical manifest'
}
$ordered=@($canonical | Where-Object {$rows.ContainsKey($_)} | ForEach-Object {$rows[$_]})
$counts=[ordered]@{Equal=0;Different=0;Unsupported=0;SourceRejected=0}
$other=[ordered]@{}
foreach ($entry in $ordered) {
    $status=$entry.Result.Status
    if ($counts.Contains($status)) {
        $counts[$status]++
    } else {
        $other[$status]=1+[int]$other[$status]
    }
}
$summary=[ordered]@{
    Observed=Get-Date -Format o
    Revision=$run.Revision
    Reference=$run.Reference
    Scope=$canonical.Count
    Compared=$rows.Count
    Missing=$canonical.Count - $rows.Count
    Counts=$counts
    Other=$other
    Lanes=@($lanes)
    NonEqual=@($ordered | Where-Object {$_.Result.Status -cne 'Equal'})
}
$summary | ConvertTo-Json -Depth 8
if (-not $Final) {return}
if ($summary.Missing -ne 0) {throw 'Incomplete final comparison'}
$digests=foreach ($entry in $ordered) {
    if ($entry.Result.Status -notin 'Equal','Different') {continue}
    $referenceHash=(Get-FileHash -LiteralPath (Join-Path $ref $entry.Path)).Hash
    $generatedHash=(Get-FileHash -LiteralPath $entry.Generated).Hash
    if (($referenceHash -ceq $generatedHash) -ne ($entry.Result.Status -ceq 'Equal')) {
        throw "File digest status disagrees with the comparator: $($entry.Path)"
    }
    [pscustomobject]@{
        Path=$entry.Path
        Lane=$entry.Lane
        ReferenceSha256=$referenceHash
        GeneratedSha256=$generatedHash
        Bytes=(Get-Item -LiteralPath $entry.Generated).Length
    }
}
$digests | ConvertTo-Json -Depth 4 | Set-Content "$root/final-digests.json"
$ordered | ConvertTo-Json -Depth 8 | Set-Content "$root/final-comparison.json"
$summary | ConvertTo-Json -Depth 8 | Set-Content "$root/final-summary.json"
if ($counts.Equal -ne 1366 -or @($lanes | Where-Object Exit -ne 0).Count) {
    throw 'The complete release comparison reports non-equal images'
}

