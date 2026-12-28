[CmdletBinding()]
param(
    [string] $DotNet = 'artifacts/p7/dotnet/dotnet.exe',
    [string] $Tests = 'artifacts/p31/fixed/Erlang.Tests.dll',
    [switch] $ListOnly
)

$ErrorActionPreference = 'Stop'
Push-Location -LiteralPath (Join-Path $PSScriptRoot '../../..')
try {
    $hostPath = (Resolve-Path -LiteralPath $DotNet).Path
    $assembly = (Resolve-Path -LiteralPath $Tests).Path
    $cases = @(Get-Content -LiteralPath (Join-Path $PSScriptRoot 'ports.txt') -Encoding UTF8)
    if (-not $cases.Count) { throw 'Missing port cases' }
    $folder = Join-Path 'artifacts' ('part2728-' + [Guid]::NewGuid().ToString('N'))
    $null = New-Item -ItemType Directory -Path $folder
    $report = Join-Path $folder 'ports.json'
    $options = @('exec', '--fx-version', '10.0.11', $assembly, '--report', $report)
    if ($ListOnly) { $options += '--list' }
    foreach ($case in $cases) { $options += @('--case', $case) }
    Write-Host "Report $report"
    & $hostPath @options
    $resultCode = $LASTEXITCODE
    $data = Get-Content -LiteralPath $report -Raw -Encoding UTF8 | ConvertFrom-Json
    if ($data.SelectedCount -ne $cases.Count -or
        (Compare-Object -ReferenceObject $cases -DifferenceObject @($data.Tests.Name) -CaseSensitive)) {
        throw 'The selected port cases differ from the recorded failures'
    }
    if ($resultCode -ne 0 -or (!$ListOnly -and $data.Passed -ne $cases.Count)) {
        throw "Port tests failed. Inspect $report"
    }
} finally {
    Pop-Location
}
