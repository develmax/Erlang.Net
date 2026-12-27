# OTP hash, balanced-tree and array collection checks

These checks use Erlang/OTP 29.2.1, ERTS 17.1.4, and the managed-only runtime gate. Run from the repository root with the pinned release on PATH and a local checkout containing tag `OTP-29.2.1`. The repository's original BEAM images remain unchanged.

```powershell
$tool = 'tools/Validation/Erlang.HashCollectionsCompatibility'
$vendor = 'src/Otp/Original/Foundation/Erlang.Otp.Stdlib.Beam/Otp'
$run = 'artifacts/hash-collections'
$otp = '../otp'
$project = "$tool/Erlang.HashCollectionsCompatibility.csproj"
$runner = "$tool/bin/Release/net10.0/Erlang.HashCollectionsCompatibility.dll"
New-Item -ItemType Directory -Force -Path $run | Out-Null
dotnet build $project -m:1 -c Release
foreach ($module in 'sets','dict','gb_trees','gb_sets','array') {
    escript "$tool/capture.escript" $run $module
    dotnet $runner "$run/$module.etf" Managed
    dotnet $runner "$run/$module.etf" Beam $vendor
}
```

For the array profile the capture and both runtimes set the backtrace depth to 32. This records the full library stack when an extra oracle callback frame would consume a slot at the default depth of eight. The other profiles use the default depth.

The capture evaluates the official module, checks that every non-metadata export has a row, and records its image SHA-256 and imports. Both replays check the selected owner and export set. The Beam replay also checks the image digest. The Managed replay selects only the requested module, enables the sticky managed-only guard before startup and checks the guard after running all cases.

Cases compare Erlang terms using exact equality, including complete segmented records, balanced-tree shapes, iterator stacks, array leaf caches, shifts, sparse holes and list order. Failure checks cover exception class, reason, source locations, error metadata, arguments versus integer arity and library continuation frames. Stack comparison strips harness frames and represents function values in stack arguments by arity. Callback event sequences are compared separately. Allocated bytes measure the process-wide managed allocation delta during replay. Peak working set is the operating system's process high-water mark. Neither metric measures the live Erlang heap.

## Rebuild without interpreter or pinned helpers

Run the ordinary captures first. Use a fresh output directory to avoid stale assemblies. The runtime project retains its C# BEAM format reader for metadata.

```powershell
$targets = (Resolve-Path 'docs/validation/part-2745/managed/NoOriginal.targets').Path
$isolated = Join-Path $run ([Guid]::NewGuid().ToString('N'))
$sdk = (Get-Command dotnet).Source
& $sdk build $project -m:1 -c Release --artifacts-path $isolated -p:CollectionManagedOnly=true "-p:CustomAfterMicrosoftCommonTargets=$targets"
$output = "$isolated/bin/Erlang.HashCollectionsCompatibility/release"
if (Test-Path "$output/Erlang.Runtime.Beam.dll") { throw 'Interpreter assembly present' }
if (Get-ChildItem $output -Filter '*.beam' -Recurse) { throw 'BEAM files present' }
$variables = 'PATH','ERL_LIBS','ERL_FLAGS','ERL_AFLAGS','ERL_ZFLAGS','ERL_ROOTDIR','ERLANG_HOME'
$saved = @{}
try {
    foreach ($name in $variables) {
        $saved[$name] = [Environment]::GetEnvironmentVariable($name,'Process')
        [Environment]::SetEnvironmentVariable($name,$null,'Process')
    }
    foreach ($module in 'sets','dict','gb_trees','gb_sets','array') {
        & $sdk "$output/Erlang.HashCollectionsCompatibility.dll" "$run/$module.etf" Managed
        if ($LASTEXITCODE) { throw "Replay failed for $module" }
    }
} finally {
    foreach ($name in $saved.Keys) {
        [Environment]::SetEnvironmentVariable($name,$saved[$name],'Process')
    }
}
```

## Official OTP test bodies

Use PowerShell 7.4 or newer for byte-preserving native redirection. The script verifies the SHA-256 of every upstream test source before compilation.

```powershell
foreach ($module in 'sets','dict','gb_trees','gb_sets','array') {
    $suite = if ($module -eq 'gb_trees') { 'dict' } elseif ($module -eq 'gb_sets') { 'sets' } else { $module }
    $sources = @("${suite}_SUITE")
    if ($module -ne 'array') { $sources += "${suite}_test_lib" }
    foreach ($name in $sources) {
        git -C $otp show "OTP-29.2.1:lib/stdlib/test/$name.erl" > "$run/$name.erl"
    }
    escript "$tool/suites.escript" $run $module
    dotnet $runner "$run/$module-suite.etf" Suite
}
```

This independent run uses unmodified upstream test sources compiled with `export_all` to invoke focused helper functions. A BEAM driver supplies a fixed input and seed under the oracle and under Erlang.Net. The target library uses Managed C# throughout. The suite, test library, driver and random generator (plus code for the dictionary helper) run as BEAM fixtures, so this lane is separate from managed-only validation. It runs 16 test bodies for each set representation and 17 calls to the dictionary creation, store and remove helpers. The gb_trees profile runs those dictionary bodies plus the upstream iterator recursion for sizes 16 through 1. The gb_sets profile runs the 16 common set bodies, take_smallest, take_largest and the iterator recursion for sizes 16 through 1. The array profile runs all 26 ordinary array_SUITE cases, including the original legacy-format and binary import/export tests. These checks exclude unrelated collection modules, Common Test hooks, doctests and the full randomized ranges.

Passing these corpora provides bounded differential evidence. It does not imply general compatibility with every malformed internal record, function identity, map layout or resource schedule.
