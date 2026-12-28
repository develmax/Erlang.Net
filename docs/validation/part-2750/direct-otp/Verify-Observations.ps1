#Requires -Version 7.4
[CmdletBinding()]
param([string]$Directory = (Join-Path $PSScriptRoot 'compiler-observations'))

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$root = (Resolve-Path -LiteralPath $Directory).ProviderPath
$records = Get-Content -Raw -LiteralPath (Join-Path $root 'index.json') | ConvertFrom-Json
$groups = @('formatter','ambient-before','late-scoping','target-runtime')
$seen = [Collections.Generic.HashSet[string]]::new([StringComparer]::Ordinal)
$all = @(foreach ($group in $groups) {
    foreach ($mode in 'Managed','Beam') { "$group-$mode.json" }
})
$all += 'target-runtime-Isolated.json'
foreach ($mode in 'Managed','Beam','Isolated') { $all += "target-runtime-Ambient-$mode.json" }
$lf = [string][char]10
$crlf = ([string][char]13) + [char]10
function Measure-TranscriptDigest([string]$Text) {
    return [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($Text)))
}
foreach ($row in $records) {
    $name = $row.report
    if ($name -cnotin $all -or !$seen.Add($name)) { throw "Unrecognized report $name" }
    $text = [IO.File]::ReadAllText((Join-Path $root $name)).ReplaceLineEndings($lf)
    $raw = $text.ReplaceLineEndings($crlf)
    if ((Measure-TranscriptDigest $text) -cne $row.reportSha256 -or
        ((Measure-TranscriptDigest $raw) -cne $row.rawSha256 -and $row.rawSha256 -cne $row.reportSha256)) {
        throw "Transcript digest changed for $name"
    }
    $actual = $text | ConvertFrom-Json
    if ($actual.total -ne $row.total -or $actual.passed -ne $row.complete -or $actual.results -ne $row.result -or
        $actual.exceptions -ne $row.exceptions -or $actual.traces -ne $row.stacks -or
        $actual.failures.Count -ne $row.differences -or $actual.total -ne $actual.passed + $actual.failures.Count) {
        throw "Inconsistent observations for $name"
    }
    $expected = if ($name.StartsWith('formatter-',[StringComparison]::Ordinal)) {
        '454F059369C7CA3718EBBF2242B98F30BC6A440353F26D94956655C6705B099F'
    } else {
        '492B04F189485007F069E4266370A2BED3876BC0C874F346DB1034407F8A0AF5'
    }
    if ($row.captureSha256 -cne $expected) { throw "Fixture mismatch for $name" }
    if ($name -clike 'target-runtime-*') {
        if ($name -clike 'target-runtime-Ambient-*') {
            if ($null -ne $actual.graphAtomOrder -or $actual.traces -ne 631 -or
                @($actual.failures | Where-Object { $_.Module -cne 'graph' }).Count) {
                throw "Unexpected uncontrolled comparison in $name"
            }
        } elseif (($actual.graphAtomOrder -join ',') -cne 'c,b,a,d,e' -or $actual.passed -ne 3297 -or $actual.traces -ne 631) {
            throw "Unexpected initialized comparison in $name"
        }
    }
}
if ($seen.Count -ne $all.Count) { throw 'Incomplete observation series' }
Write-Host "$($seen.Count) complete archived observations with original and LF digests"
