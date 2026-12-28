#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][string]$Output
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$Root = (Resolve-Path -LiteralPath $Root).ProviderPath
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$manifest = 'tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json'
$baseline = Join-Path $PSScriptRoot 'previous-111.json'
$expected = Get-Content -Raw -LiteralPath $baseline | ConvertFrom-Json
if ($expected.modules.Count -ne 111 -or $expected.shared.Count -ne 3) { throw 'Previous coverage changed' }
$path = Join-Path $Root $manifest
$doc = [System.Text.Json.JsonDocument]::Parse([System.IO.File]::ReadAllText($path))
try {
    $rows = [System.Collections.Generic.Dictionary[string,object]]::new([StringComparer]::Ordinal)
    foreach ($property in $doc.RootElement.EnumerateObject()) {
        if (!$property.Name.EndsWith('Modules',[StringComparison]::Ordinal)) { continue }
        foreach ($module in $property.Value.EnumerateArray()) {
            $name = $module.GetProperty('Input').GetProperty('Module').GetString()
            $rows.Add($name, $module)
        }
    }
    $observed = foreach ($record in $expected.modules) {
        if (!$rows.ContainsKey($record.module)) { throw "Missing $($record.module)" }
        $row = $rows[$record.module]
        $entry = [Text.Encoding]::UTF8.GetBytes($row.GetRawText().ReplaceLineEndings([string][char]10))
        $entryHash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData($entry))
        if ($entryHash -cne $record.entrySha256 -or $row.GetProperty('Generated').GetString() -cne $record.path -or
            $row.GetProperty('GeneratedSha256').GetString() -cne $record.sha256 -or
            (Get-FileHash -LiteralPath (Join-Path $Root $record.path)).Hash -cne $record.sha256) {
            throw "Previous source, exports, graph or generated C# changed for $($record.module)"
        }
        $record.module
    }
    $shared = foreach ($record in $expected.shared) {
        $current = (Get-FileHash -LiteralPath (Join-Path $Root $record.path)).Hash
        [ordered]@{ path = $record.path; previous = $record.sha256; current = $current }
    }
    $payload = [ordered]@{
        previousManifestSha256 = $expected.manifestSha256
        currentManifestSha256 = (Get-FileHash -LiteralPath $path).Hash
        unchanged = $observed
        shared = $shared
    }
    [IO.File]::WriteAllText($Output, ($payload | ConvertTo-Json -Depth 8).ReplaceLineEndings([string][char]10) + [char]10)
    Write-Host "Verified $($observed.Count) previous module graphs, source pins and generated files"
} finally {
    $doc.Dispose()
}
