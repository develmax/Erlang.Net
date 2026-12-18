param(
    [Parameter(Mandatory)][string]$Requests,
    [Parameter(Mandatory)][string]$Oracle,
    [Parameter(Mandatory)][string]$Output
)
$ErrorActionPreference = 'Stop'
$files = @(Get-ChildItem -LiteralPath $Requests -Filter '*.json' -File)
$references = @(Get-ChildItem -LiteralPath $Oracle -Filter '*.beam' -Recurse -File)
if (!$files.Count -or $files.Count -ne $references.Count -or (Test-Path -LiteralPath $Output)) {
    throw 'Expected fresh output and matching nonempty request and reference sets.'
}
$remaining = @{}
foreach ($file in $references) {
    $remaining.Add($file.FullName, $file)
}
$rows = foreach ($file in $files) {
    $request = Get-Content -LiteralPath $file.FullName -Raw | ConvertFrom-Json
    $target = Get-Item -LiteralPath $request.target
    $app = $target.Directory.Parent.Name
    $profile = $target.Directory.Parent.Parent.Parent.Name
    $project = $target.Directory.Parent.Parent.Parent.Parent.Parent.Name
    $relative = "$project/$profile/$app/$($target.Name)"
    $reference = Get-Item -LiteralPath (Join-Path $Oracle $relative)
    if (!$remaining.ContainsKey($reference.FullName)) { throw "Duplicate target $relative" }
    $remaining.Remove($reference.FullName)
    [byte[]]$expected = [IO.File]::ReadAllBytes($reference.FullName)
    [byte[]]$actual = [IO.File]::ReadAllBytes($target.FullName)
    [ordered]@{
        File = $relative
        Request = (Get-FileHash -LiteralPath $file.FullName).Hash
        Source = (Get-FileHash -LiteralPath $request.source).Hash
        Reference = (Get-FileHash -LiteralPath $reference.FullName).Hash
        Candidate = (Get-FileHash -LiteralPath $target.FullName).Hash
        Equal = [Linq.Enumerable]::SequenceEqual[byte]($expected, $actual)
    }
}
$rows | Sort-Object { $_.File } | ConvertTo-Json | Set-Content -LiteralPath $Output -Encoding utf8NoBOM
if ($remaining.Count -or @($rows | Where-Object { !$_.Equal }).Count) { throw 'Whole-file comparison failed.' }
"Equal $($rows.Count)/$($references.Count)"
