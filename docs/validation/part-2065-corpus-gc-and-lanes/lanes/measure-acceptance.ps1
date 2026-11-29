param([switch]$VerifyAllBytes)

$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$primary = 'C:/Users/Maksim/.codex/worktrees/beam-release-parity/Erlang.Net/artifacts/parity-full-managed-acceptance-2071'
$reference = 'D:/Distr/Work/Codex/Erlang.Net/Erlang.Net/artifacts/library376-official-compiler/installed'
$identity = Get-Content -LiteralPath "$root/started.json" -Raw | ConvertFrom-Json
$canonical = @(Get-Content -LiteralPath "$root/complete-manifest.txt")
$expected = [Collections.Generic.Dictionary[string, string]]::new([StringComparer]::Ordinal)
foreach ($entry in @(
    @{Name = 'primary'; Manifest = "$root/primary-prefix.txt"; Digest = $identity.PrefixHash; Report = $primary},
    @{Name = 'lane-a'; Manifest = "$root/lane-a/modules.txt"; Digest = $identity.LaneManifests[0].ManifestSha256; Report = "$root/lane-a"},
    @{Name = 'lane-b'; Manifest = "$root/lane-b/modules.txt"; Digest = $identity.LaneManifests[1].ManifestSha256; Report = "$root/lane-b"}
)) {
    if ((Get-FileHash -LiteralPath $entry.Manifest).Hash -cne $entry.Digest) {
        throw "Manifest changed for $($entry.Name)"
    }
    foreach ($path in Get-Content -LiteralPath $entry.Manifest) {
        $expected.Add($path, $entry.Name)
    }
}
if ($canonical.Count -ne 1366 -or @($canonical | Sort-Object -Unique).Count -ne 1366 -or $expected.Count -ne 1366 -or @($canonical | Where-Object {-not $expected.ContainsKey($_)}).Count) {
    throw 'Release path coverage is not exactly the pinned 1366-image scope'
}
if ((Get-FileHash -LiteralPath "$primary/modules.txt").Hash -cne $identity.Original.ManifestSha256) {
    throw 'Original manifest digest changed'
}

$observed = [Collections.Generic.Dictionary[string, object]]::new([StringComparer]::Ordinal)
$overflow = [Collections.Generic.List[string]]::new()
$reports = [ordered]@{primary = $primary; 'lane-a' = "$root/lane-a"; 'lane-b' = "$root/lane-b"}
foreach ($scope in $reports.Keys) {
    $report = $reports[$scope]
    $path = "$report/candidate.json.progress.jsonl"
    if (-not (Test-Path -LiteralPath $path)) {
        continue
    }
    foreach ($line in @(Get-Content -LiteralPath $path)) {
        try {
            $row = $line | ConvertFrom-Json -ErrorAction Stop
        } catch {
            if ($VerifyAllBytes) {
                throw
            }
            continue
        }
        $relative = $row.Result.Beam
        if (-not $expected.ContainsKey($relative)) {
            throw "Unexpected release path $relative"
        }
        if ($expected[$relative] -cne $scope) {
            if ($scope -ne 'primary') {
                throw "Unexpected lane assignment for $relative"
            }
            $overflow.Add($relative)
            continue
        }

        $observed.Add($relative, [pscustomobject]@{
            SourceLane = $scope
            Result = $row.Result
            Milliseconds = $row.Milliseconds
            Generated = "$report/candidate.json.generated/$relative"
        })
    }
}

$ordered = @($canonical | Where-Object {$observed.ContainsKey($_)} | ForEach-Object {$observed[$_]})
$missing = @($canonical | Where-Object {-not $observed.ContainsKey($_)})
$summary = [pscustomobject]@{
    ObservedAt = Get-Date -Format o
    Total = $canonical.Count
    Compared = $observed.Count
    Counts = @($ordered | Group-Object {$_.Result.Status} | Select-Object Name, Count)
    LaneCounts = @($ordered | Group-Object SourceLane | Select-Object Name, Count)
    Missing = $missing.Count
    OutOfAssignedPrefixRows = $overflow.ToArray()
}
$summary | ConvertTo-Json -Depth 4
if (-not $VerifyAllBytes) {
    return
}
if ($missing.Count -ne 0 -or @($ordered | Where-Object {$_.Result.Status -ne 'Equal'}).Count -ne 0) {
    throw 'The uncached comparison has incomplete or non-equal results'
}
foreach ($scope in @('lane-a', 'lane-b')) {
    $receipt = Get-Content -LiteralPath "$root/$scope/receipt.json" -Raw | ConvertFrom-Json
    $final = Get-Content -LiteralPath "$root/$scope/candidate.json" -Raw | ConvertFrom-Json
    $paths = @($ordered | Where-Object SourceLane -CEQ $scope | ForEach-Object {$_.Result.Beam})
    if ($receipt.Exit -ne 0 -or $final.Total -ne $paths.Count -or $final.Counts.Equal -ne $paths.Count -or
        @(Compare-Object $paths $final.Modules.Beam -CaseSensitive).Count) {
        throw "Final lane report differs from its accepted rows for $scope"
    }
}
$digests = foreach ($entry in $ordered) {
    $relative = $entry.Result.Beam
    $installed = Join-Path $reference $relative
    $referenceSha = (Get-FileHash -LiteralPath $installed).Hash
    $generatedSha = (Get-FileHash -LiteralPath $entry.Generated).Hash
    if ($referenceSha -cne $generatedSha) {
        throw "Actual file changed relative to its comparison for $relative"
    }
    [pscustomobject]@{
        Path = $relative
        Lane = $entry.SourceLane
        Generated = $entry.Generated
        Sha256 = $referenceSha
        Bytes = (Get-Item -LiteralPath $entry.Generated).Length
    }
}
$digests | ConvertTo-Json -Depth 4 | Set-Content -LiteralPath "$root/verified-image-digests.json"
$ordered | ConvertTo-Json -Depth 7 | Set-Content -LiteralPath "$root/complete-comparison.json"
