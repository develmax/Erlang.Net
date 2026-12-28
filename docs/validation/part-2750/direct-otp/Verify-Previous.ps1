#Requires -Version 7.4
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Root,
    [Parameter(Mandatory)][string]$Output,
    [switch]$IncludeCompiler,
    [switch]$IncludeData,
    [switch]$IncludeMarkup,
    [switch]$IncludeTypes,
    [switch]$IncludeAssembler,
    [switch]$IncludeSharing,
    [switch]$IncludeSsaFread,
    [switch]$IncludeCallTypes,
    [switch]$IncludeXmlExport
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$manifest = 'tools/Compiler/Erlang.CompilerPasses/DirectOtp/manifest.json'
$Output = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($Output)
$baseline = Join-Path $PSScriptRoot 'previous-111.json'
$expected = Get-Content -Raw -LiteralPath $baseline | ConvertFrom-Json
if ($expected.modules.Count -ne 111 -or $expected.shared.Count -ne 3) { throw 'Previous coverage changed' }
if ($IncludeCompiler -or $IncludeData -or $IncludeMarkup -or $IncludeTypes -or $IncludeAssembler -or $IncludeSharing -or $IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-113-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $baseline).Hash -or
        ($extension.modules.module -join ',') -cne 'graph,prettypr' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous compiler baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeData -or $IncludeMarkup -or $IncludeTypes -or $IncludeAssembler -or $IncludeSharing -or $IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $compiler = Join-Path $PSScriptRoot 'previous-113-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-114-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $compiler).Hash -or
        ($extension.modules.module -join ',') -cne 'xmerl_ucs' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous character conversion baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeMarkup -or $IncludeTypes -or $IncludeAssembler -or $IncludeSharing -or $IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-114-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-122-extension.json') | ConvertFrom-Json
    $names = 'xmerl_html,xmerl_lib,xmerl_otpsgml,xmerl_sgml,xmerl_uri,xmerl_xml,xmerl_xml_indent,xmerl_xpath_scan'
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne $names -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous XML baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeTypes -or $IncludeAssembler -or $IncludeSharing -or $IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-122-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-123-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne 'beam_types' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous compiler type baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeAssembler -or $IncludeSharing -or $IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-123-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-124-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne 'beam_dict' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous assembler dictionary baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeSharing -or $IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-124-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-125-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne 'beam_ssa_ss' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous sharing baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeSsaFread -or $IncludeCallTypes -or $IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-125-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-127-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne 'beam_ssa,io_lib_fread' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous SSA and input baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeCallTypes -or $IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-127-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-128-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne 'beam_call_types' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous call type baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
if ($IncludeXmlExport) {
    $previous = Join-Path $PSScriptRoot 'previous-128-extension.json'
    $extension = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'previous-130-extension.json') | ConvertFrom-Json
    if ($extension.previousSha256 -cne (Get-FileHash -LiteralPath $previous).Hash -or
        ($extension.modules.module -join ',') -cne 'xmerl,xmerl_validate' -or
        ($extension.shared.path -join ',') -cne ($expected.shared.path -join ',')) {
        throw 'Previous XML export baseline changed'
    }
    $expected.modules = @($expected.modules) + @($extension.modules)
    $expected.manifestSha256 = $extension.manifestSha256
    $expected.shared = $extension.shared
}
$path = (Resolve-Path -LiteralPath (Join-Path $Root $manifest)).ProviderPath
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
