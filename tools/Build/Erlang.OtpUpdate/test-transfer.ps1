param(
    [Parameter(Mandatory)][string]$Tool,
    [Parameter(Mandatory)][string]$Work,
    [Parameter(Mandatory)][string]$Checkout
)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $false
if (Test-Path -LiteralPath $Checkout) { throw 'Use a new checkout' }
$bundle = Get-Content "$Work/bundle.json" -Raw | ConvertFrom-Json
$baseline = (Get-FileHash reference-baseline.json).Hash
$original = git rev-parse "$($bundle.head)^{tree}"
if ($LASTEXITCODE -or $bundle.promotionReady) { throw 'Invalid baseline' }

function Assert-Transfer([bool]$Condition, [string]$Reason) {
    if (!$Condition) { throw $Reason }
}
function Confirm-Rejection([string]$Action, [string]$Folder, [string]$Destination) {
    $log = & dotnet $Tool $Action $Folder $Destination 2>&1 | Out-String
    Assert-Transfer ($LASTEXITCODE -eq 1 -and $log.Contains('invalid release input')) $log
}
$changed = "$Checkout-modified"
New-Item -ItemType Directory $changed | Out-Null
Copy-Item "$Work/bundle.json" $changed
Set-Content "$changed/update.patch" 'modified'
Confirm-Rejection apply $changed $Checkout
Assert-Transfer (!(Test-Path $Checkout)) 'Created checkout after digest mismatch'
dotnet $Tool apply $Work $Checkout
Assert-Transfer ($LASTEXITCODE -eq 0 -and (git -C $Checkout write-tree) -eq $bundle.tree) 'Wrong target'
$examples = git -C "$Work/repo" ls-files -- ':(glob)examples/**/*.csproj'
Assert-Transfer ($LASTEXITCODE -eq 0 -and $examples.Count -gt 0) 'Missing example projects'
$verifiedImages = 0
foreach ($relative in $examples) {
    $project = Join-Path $Checkout $relative
    Assert-Transfer ((Get-FileHash $project).Hash -eq (Get-FileHash "$Work/repo/$relative").Hash) $relative
    [xml]$xml = Get-Content -LiteralPath $project -Raw
    foreach ($item in $xml.SelectNodes('//ErlangLibrary[@Image and @Sha256]')) {
        $image = Join-Path (Split-Path -Parent $project) $item.Image
        Assert-Transfer ((Get-FileHash -LiteralPath $image).Hash -eq $item.Sha256) $image
        $verifiedImages++
    }
}
Assert-Transfer ($verifiedImages -gt 0) 'No example BEAM bindings checked'
Write-Output "Checked $verifiedImages BEAM bindings in the applied checkout"
Confirm-Rejection apply $Work $Checkout
$pin = "$Checkout/reference-baseline.json"
$bytes = [IO.File]::ReadAllBytes($pin)
Assert-Transfer ((Get-Content $pin -Raw | ConvertFrom-Json).commit -eq $bundle.target) 'Wrong target pin'
Add-Content $pin 'dirty'
Confirm-Rejection rollback $Work $Checkout
Assert-Transfer ((Get-Content $pin -Tail 1) -match 'dirty') 'Overwrote local change'
[IO.File]::WriteAllBytes($pin, $bytes)
$extra = "$Checkout/test-untracked-otp"
[IO.File]::WriteAllText($extra, 'untracked')
Confirm-Rejection rollback $Work $Checkout
Assert-Transfer ((Get-Content $extra) -eq 'untracked') 'Untracked file lost'
Remove-Item -LiteralPath $extra
dotnet $Tool rollback $Work $Checkout
Assert-Transfer ($LASTEXITCODE -eq 0 -and (git -C $Checkout write-tree) -eq $original) 'Wrong rollback tree'
Assert-Transfer (!(git -C $Checkout status --porcelain)) 'Dirty rollback'
Confirm-Rejection rollback $Work $Checkout
Assert-Transfer ((Get-FileHash reference-baseline.json).Hash -eq $baseline) 'Active pin changed'
Write-Output 'PASS transfer, digest, dirty state, repeated operations and rollback'
