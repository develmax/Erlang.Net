[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$OtpGit,
    [Parameter(Mandatory)][string]$Installation,
    [Parameter(Mandatory)][string]$Report,
    [Parameter(Mandatory)][string]$Generated,
    [Parameter(Mandatory)][string]$Output
)
# Diagnostic controls for this release pair only. No modified pass is installed.
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$target = '6c3c93a67d57d665c2fe204fcf587cb22eaf328f'
$OtpGit = (Resolve-Path $OtpGit).Path
$Installation = (Resolve-Path $Installation).Path
$Report = (Resolve-Path $Report).Path
$Generated = (Resolve-Path $Generated).Path
if ((git -C $OtpGit rev-parse 'OTP-29.2.1^{commit}') -ne $target -or
    (Get-Content "$Installation/releases/29/OTP_VERSION" -Raw).Trim() -ne '29.2.1') {
    throw 'Expected the verified OTP-29.2.1 installation and tag'
}
$previous = (Resolve-Path "$PSScriptRoot/../../../src/Otp/Original/Development/Erlang.Otp.Compiler.Beam").Path
$manifest = Get-Content "$previous/provenance.json" -Raw | ConvertFrom-Json
if ($manifest.ReleaseTag -ne 'OTP-29.1.1') { throw 'Previous beam_doc control must be OTP-29.1.1' }
$Output = (New-Item -ItemType Directory $Output).FullName
$escript = "$Installation/bin/escript.exe"
function Invoke-Control([string]$Name, [string]$Pass, [string]$Revision) {
    $work = "$Output/$Name"
    Expand-Archive "$Output/source.zip" $work
    git -C $work init -q
    $path = "lib/compiler/src/$Pass.erl"
    git -C $OtpGit diff "--output=$work/control.diff" "$Revision^" $Revision -- $path
    $before = (Get-FileHash "$work/$path").Hash
    git -C $work apply --reverse "$work/control.diff"
    git -C $work apply --check "$work/control.diff"
    if ($before -eq (Get-FileHash "$work/$path").Hash) { throw "Skipped control $Name" }
    Push-Location "$work/lib/compiler/src"
    try { & "$Installation/bin/erlc.exe" -o $work "$Pass.erl" }
    finally { Pop-Location }
    & $escript "$PSScriptRoot/compare-passes.escript" $Report $Generated "$Output/$Name.jsonl" "$work/$Pass.beam"
}
function Read-Results([string]$Name) {
    $index = @{}
    foreach ($line in Get-Content "$Output/$Name.jsonl") {
        $item = $line | ConvertFrom-Json
        if ($item.error -or $index.ContainsKey($item.path)) { throw $line }
        $index.Add($item.path,$item)
    }
    return $index
}
Push-Location $Output
try {
    git -C $OtpGit archive --format=zip "--output=$Output/source.zip" $target -- lib/compiler/src
    & $escript "$PSScriptRoot/compare-passes.escript" $Report $Generated "$Output/native.jsonl"
    Invoke-Control reverse-update beam_ssa_opt fd6dda7f95
    Invoke-Control reverse-zero beam_ssa_type 17d5075111
    & $escript "$PSScriptRoot/compare-docs.escript" $Report $Generated "$Output/current.jsonl"
    & $escript "$PSScriptRoot/compare-docs.escript" $Report $Generated "$Output/previous.jsonl" "$previous/Otp/ebin/beam_doc.beam"
    $native = Read-Results native
    $update = Read-Results reverse-update
    $zero = Read-Results reverse-zero
    $docs = Read-Results current
    $old = Read-Results previous
    $all = Get-Content $Report -Raw | ConvertFrom-Json -AsHashtable
    $paths = @($all.Keys | Where-Object { !$all[$_].equal })
    if ($paths.Count -ne 165 -or $all.Count -ne 1366 -or $native.Count -ne $paths.Count -or
        $update.Count -ne $paths.Count -or $zero.Count -ne $paths.Count) { throw 'Unexpected diagnostic scope' }

    $results = foreach ($file in $paths) {
        $row = $all[$file]
        if (!$native[$file] -or !$update[$file] -or !$zero[$file] -or $native[$file].compiler -ne '10.0.4' -or
            (Get-FileHash -LiteralPath "$Generated/$file").Hash -ne $row.candidate -or
            (Get-FileHash -LiteralPath "$Installation/$file").Hash -ne $row.reference) { throw "Input mismatch $file" }
        $causes = @()
        $parts = @('Code','AtU8','Line','LitT','ExpT','ImpT','LocT','FunEntries')
        if ($row.changedChunks | Where-Object { $_ -notin ($parts + @('Docs','Attr','FunT')) }) { throw "Unknown chunk $file" }
        foreach ($part in $parts) {
            if ($native[$file].target -contains $part) { throw "Native mismatch $file $part" }
            if ($row.changedChunks -notcontains $part -and !($part -eq 'FunEntries' -and $native[$file].entriesChanged)) { continue }
            $byUpdate = $update[$file].shipped -notcontains $part -and $update[$file].target -contains $part
            $byZero = $zero[$file].shipped -notcontains $part -and $zero[$file].target -contains $part
            if ($byUpdate -eq $byZero) { throw "Ambiguous cause $file $part" }
            $causes += if ($byUpdate) { 'fd6dda7f95' } else { '17d5075111' }
        }
        if ($row.changedChunks -contains 'Docs') {
            if (!$docs[$file].target -or $docs[$file].shipped -or $old[$file].target -or !$old[$file].shipped) {
                throw "Document mismatch $file"
            }
            $causes += 'e83fda33a6'
        }
        if (!$causes.Count) { throw "Unclassified $file" }
        [pscustomobject]@{
            path=$file
            chunks=$row.changedChunks -join ','
            changes=($causes | Sort-Object -Unique) -join ','
            funEntriesChanged=$native[$file].entriesChanged
            inplaceReplacedBy=$native[$file].hint ?? '-'
        }
    }
    $results | Export-Csv "$Output/attribution.tsv" -Delimiter ([char]9) -UseQuotes AsNeeded -Encoding utf8NoBOM
    $results | Group-Object changes | Format-Table Name,Count
} finally { Pop-Location }
