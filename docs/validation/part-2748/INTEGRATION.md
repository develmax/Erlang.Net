# Integration and reproduction

The commands here reproduce the original 11,131-case checkpoint. See the [Windows follow-up](ci-windows/README.md#reproduction) and [tuple and collection follow-up](tuple-heap/README.md#reproduction) for the later 11,135 and 11,141-case trees, including fresh verification of the direct modules and inventory.

Use a clean worktree at the Part 2748 commit, 64-bit PowerShell 7.4 or later, Python 3.12, SDK 10.0.400 with runtime 10.0.11 and Windows x64 OTP 29.2.1. Set `$dotnet` to the absolute SDK host path, `$otp` to the OTP installation root and `$otpSource` to a Git checkout with the release tag. Use a new output path under the repository's ignored artifacts directory. Run each block from the repository root. Stop on each nonzero status and retain the output. The explicitly documented open cases are independent commands.

## Production inputs

The [build history](development.json) records the source census and early failures. The successful mixed and stripped outputs use the same production subtree. The final catalog and inventory use the mixed output. The generated compiler and linked helper runs supply their own build hashes where they rebuild dependencies. The individual source and resource checks establish byte identities and membership only.

```powershell
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$env:DOTNET_ROOT = Split-Path $dotnet
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:DOTNET_DefaultStackSize = "2000000"
$env:MSBUILDDISABLENODEREUSE = "1"
$part = "docs/validation/part-2748"
$out = "$pwd/artifacts/replay-2748"
$mixed = "$out/tests"
$stripped = "$out/strict"
$targets = (Resolve-Path "docs/validation/part-2747/managed/NoOriginal.targets").Path
if (Test-Path $out) { throw "Choose a new output directory" }
if ((& $dotnet --version) -ne "10.0.400") { throw "SDK" }
if ((Get-Content "$otp/releases/29/OTP_VERSION").Trim() -ne "29.2.1") { throw "OTP" }
if ((git -C $otpSource rev-parse 'OTP-29.2.1^{commit}') -ne "6c3c93a67d57d665c2fe204fcf587cb22eaf328f") { throw "OTP source" }
$common = "-c", "Release", "-m:1", "-p:NuGetAudit=false", "-p:UseSharedCompilation=false"
& $dotnet build tests/Erlang.Tests @common -o $mixed
py -3 -B "$part/io/strip.py" "$out/source"
& $dotnet build "$out/source/src/Otp/Managed/Erlang.Otp.Kernel/Erlang.Otp.Kernel.csproj" @common -o $stripped --artifacts-path "$out/isolated" "-p:CustomAfterMicrosoftCommonTargets=$targets"
if ((Get-ChildItem "$stripped/*.dll").Count -ne 6 -or (Get-ChildItem $stripped -Recurse -Filter "*.beam")) { throw "Unexpected stripped output" }
```

The copy contains only indexed input files for the six projects and shared build files. `NoOriginal.targets` removes the two core helpers and their embedded source information. No executable from OTP is needed by a standalone C# replay. Original inputs are necessary to capture native reference terms, validate provenance and exercise the separate BEAM routes.

## Catalog and registry

```powershell
py -3 -B docs/validation/part-2744/catalog.py $mixed $dotnet "$out/regression"
py -3 -B tools/Validation/Erlang.OtpInventory/check-divergences.py "$out/regression/full.json"
py -3 -B "$part/check-registry.py" docs/remaining-work/divergences.json "$out/regression/full.json"
```

The coverage check assembles the full catalog in listed order with no missing or duplicate case and identical DLLs between groups. The [signature check](check-registry.py) also validates negative observations and archived ETF hashes. For the [inventory](inventory.json), use the explicit, verified reference assembly names in the receipt. New assembly identities can change after a rebuild.

```powershell
$tool = "tools/Validation/Erlang.OtpInventory"
& "$otp/bin/escript.exe" "$tool/capture.escript" "$out/capture.json"
New-Item "$out/inv","$out/preview" -ItemType Directory | Out-Null
$files = (Get-Content "$part/inventory.json" -Raw | ConvertFrom-Json).verifiedDependencies.PSObject.Properties.Name
foreach ($file in $files) { Copy-Item "$mixed/$file" "$out/inv/$file" }
& $dotnet build $tool @common -p:BuildProjectReferences=false -o "$out/inv"
foreach ($file in $files) {
    if ((Get-FileHash "$mixed/$file").Hash -ne (Get-FileHash "$out/inv/$file").Hash) { throw $file }
}
$inventory = "$out/inv/Erlang.OtpInventory.dll"
& $dotnet $inventory . $otp "$out/capture.json" docs/otp-inventory.json "$out/preview"
& $dotnet $inventory . $otp "$out/capture.json" docs/otp-inventory.json "$out/preview" --check
py -3 -B "$tool/check-inventory.py" "$out/capture.json" "$out/preview/otp-runtime-inventory.json" docs/otp-inventory.json docs/mfa-compatibility.json
```

## Differential replays

See the [process](process/README.md), [memory](runtime/README.md) and [I/O](io/README.md) programs for worker-count, operational and physical checks. The following three programs build their drivers using the supplied Release references. In the isolated mode they compile the behaviour facade against the stripped assemblies. With no environment override the same drivers use normal project builds. Compare each runtime dependency in the output with the corresponding input file. The [integrated report](core-utilities/integrated.json) identifies all six driver builds, their selected owners, stack counts and observed allocations. The suite rows include 115 cerl helpers, four tree helpers, 14 clause helpers and 59 SOFS cases.

```powershell
$prior = $env:DirectoryBuildTargetsPath, $env:ErlangValidationMixed, $env:ErlangValidationStripped
try {
    $env:DirectoryBuildTargetsPath = (Resolve-Path "$part/core-utilities/Replay.targets").Path
    $env:ErlangValidationMixed = $mixed
    $env:ErlangValidationStripped = $stripped
    foreach ($kind in "cerl","core-utilities","sofs") {
        & "./$part/$kind/run.ps1" -OtpCheckout $otpSource -OracleBin "$otp/bin" -DotNet $dotnet -NoOriginalTargets $targets -Output "$out/$kind"
    }
} finally {
    $env:DirectoryBuildTargetsPath, $env:ErlangValidationMixed, $env:ErlangValidationStripped = $prior
}
& "./$part/direct-otp/run.ps1" -OtpCheckout $otpSource -OracleBin "$otp/bin" -DotNet $dotnet -NoOriginalTargets $targets -Output "$out/direct" -ObserveAtomOrder -GeneratorTests
py -3 -B "$part/pending-nif/run.py" $dotnet "$otp/bin/escript.exe" $mixed "$out/pending"
```

The [generator record](direct-otp/integrated.json) covers 113 generated modules, 137 checked input paths, 21 rejection controls and 85 selected host cases. The linked full debug image reached preparation. The [map fold](map-fold/README.md) and [exception trace](trace-projection/README.md) directories also preserve focused evidence from development. They are separate from the final catalog. Native upgrades, a complete Common Test release, real network distribution, other operating systems and comprehensive leak analysis remain outside this replay.
