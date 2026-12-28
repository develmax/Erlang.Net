# Rebuild the two observers in an empty directory outside the source tree.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$DotNet,
    [Parameter(Mandatory)][string]$Otp,
    [Parameter(Mandatory)][string]$RuntimeAssemblies,
    [Parameter(Mandatory)][string]$Output,
    [string]$Fixtures = (Join-Path $PSScriptRoot '../../../tests/Erlang.Tests/Resources/Beam')
)
$ErrorActionPreference = 'Stop'
$Output = [System.IO.Path]::GetFullPath($Output)
if (Test-Path -LiteralPath $Output) { throw "Expected a new output directory" }
$null = New-Item -ItemType Directory -Path $Output
$DotNet = (Resolve-Path -LiteralPath $DotNet).Path
$RuntimeAssemblies = (Resolve-Path -LiteralPath $RuntimeAssemblies).Path
$Fixtures = (Resolve-Path -LiteralPath $Fixtures).Path
$env:DOTNET_ROOT = Split-Path $DotNet
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:MSBUILDDISABLENODEREUSE = '1'
$matrix = Get-Content -Raw -LiteralPath "$PSScriptRoot/matrix.json" | ConvertFrom-Json
$reference = $matrix.digests.'otp.etf'

function Compare-ReceiptHash([string]$File, [string]$Expected) {
    if ((Get-FileHash -LiteralPath $File).Hash -ne $Expected) {
        throw "Unexpected bytes for $File"
    }
}

Compare-ReceiptHash "$Fixtures/tuple_promotion.etf" $reference
& "$Otp/bin/escript.exe" "$PSScriptRoot/capture.escript" $Fixtures "$Output/oracle.etf" > "$Output/oracle.log"
if ($LASTEXITCODE) { throw 'OTP replay failed' }
Compare-ReceiptHash "$Output/oracle.etf" $reference

foreach ($mode in 'actors', 'peak') {
    $dir = "$Output/$mode"
    $null = New-Item -ItemType Directory -Path $dir
    $src = if ($mode -eq 'peak') { "$PSScriptRoot/peak" } else { $PSScriptRoot }
    Copy-Item -LiteralPath "$src/Program.cs","$PSScriptRoot/PromotionNames.cs" -Destination $dir
    Copy-Item -LiteralPath "$src/Probe.csproj.in" -Destination "$dir/Probe.csproj"
    foreach ($name in 'Directory.Build.props', 'Directory.Build.targets') {
        Set-Content -LiteralPath "$dir/$name" -Value '<Project />' -Encoding utf8
    }
    Set-Content -LiteralPath "$dir/NuGet.Config" -Encoding utf8 -Value '<configuration><packageSources><clear /></packageSources></configuration>'
    & $DotNet build "$dir/Probe.csproj" -c Release -m:1 -o "$dir/out" "-p:RuntimeAssemblies=$RuntimeAssemblies" -p:UseSharedCompilation=false -p:NuGetAudit=false
    if ($LASTEXITCODE) { throw "Observer build failed for $mode" }
    foreach ($assembly in Get-ChildItem -LiteralPath "$dir/out" -Filter 'Erlang.*.dll') {
        if ($assembly.Name -eq 'Erlang.Tests.dll') { continue }
        Compare-ReceiptHash $assembly.FullName (Get-FileHash -LiteralPath "$RuntimeAssemblies/$($assembly.Name)").Hash
    }
    if ($mode -eq 'actors') {
        & $DotNet exec --fx-version 10.0.11 "$dir/out/Probe.dll" $Fixtures "$Output/actual.etf"
        if ($LASTEXITCODE) { throw 'Worker comparison failed' }
        Compare-ReceiptHash "$Output/actual.etf" $reference
    } else {
        & $DotNet exec --fx-version 10.0.11 "$dir/out/Erlang.Tests.dll" "$Output/allocator.json"
        if ($LASTEXITCODE) { throw 'Allocator probe failed' }
        Compare-ReceiptHash "$Output/allocator.json" $matrix.digests.'integrated.json'
    }
}
Write-Host 'All 420 worker observations and 21 allocation controls match.'
