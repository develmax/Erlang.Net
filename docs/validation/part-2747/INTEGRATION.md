# Replaying the Part 2747 comparisons

Use the repository root on Windows x64. The observations use SDK 10.0.400, .NET 10.0.11, Python 3.12, the configured OTP 29.2.1 installation and the OTP Git tag at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. The package adds no OTP executables, compiled OTP images or build outputs. Scripts resolve required sources from the installed distribution, the repository and the pinned tag. Use a new work directory per attempt.

## Builds

Set `$sdk`, `$escript` and `$otp` to full paths for dotnet.exe, the reference escript.exe and the reference Git checkout. Use PowerShell 7. The example keeps a separate output and intermediate tree for the managed-only build. This prevents an existing embedded helper or interpreter dependency from satisfying a missing managed implementation. The [default startup policy](managed/README.md) continues to allow mixed execution.

```powershell
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
if ((git -C $otp rev-parse 'OTP-29.2.1^{commit}') -ne '6c3c93a67d57d665c2fe204fcf587cb22eaf328f') { throw "Wrong OTP source" }
$env:DOTNET_ROOT = Split-Path $sdk
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:DOTNET_DefaultStackSize = "2000000"
$env:DOTNET_PROCESSOR_COUNT = "2"
$modules = "$pwd/docs/validation/part-2747"
$hostPath = $sdk
$work = "$pwd/artifacts/replay-" + [Guid]::NewGuid().ToString("N")
New-Item -ItemType Directory -Path $work | Out-Null
& $sdk build tests/Erlang.Tests/Erlang.Tests.csproj -c Release -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -o "$work/tests"
& $sdk build src/Otp/Managed/Erlang.Otp.Kernel/Erlang.Otp.Kernel.csproj -c Release -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -p:BuildInParallel=false --artifacts-path "$work/no-image-build" -o "$work/strict" "-p:CustomAfterMicrosoftCommonTargets=$modules/managed/NoOriginal.targets"
```

## Execution

[replay.py](replay.py) starts each named driver in a separate Python process. The [local build settings](Directory.Build.targets) select the supplied Release outputs only during this replay. Each driver retains its own source, trace and comparison rules. Direct invocation of an individual driver builds its own projects unless that driver takes a prebuilt directory. The receipt checks every observed Erlang DLL against the expected build and includes a hash of each launcher. Logs and raw ETF stay under the work directories printed by the drivers.

```powershell
$inputs = @("$modules/replay.py", $sdk, $escript, $otp, "$work/tests", "$work/strict")
py -3 -B @inputs "$work/r1" managed flagaudit
py -3 -B @inputs "$work/r2" cpu-binding clock-flag cputopology scheduler-flag scheduler schedstats
py -3 -B @inputs "$work/r3" statistics erltracer seq-trace trace-word reset-seq kernel-refc
py -3 -B @inputs "$work/r4" abandon procstart spawn capacity minflags minflags-uncontrolled contextreds dirtycontext fconv
py -3 -B @inputs "$work/r5" memory
& $escript "$modules/seq-trace/linked-exchange.escript"
& $escript "$modules/spawn/invalid-queue.escript"
& $escript "$modules/collections/fold.escript"
$PSNativeCommandUseErrorActionPreference = $false
py -3 -B docs/validation/part-2744/catalog.py "$work/tests" $sdk "$work/regression"
$catalogExit = $LASTEXITCODE
$PSNativeCommandUseErrorActionPreference = $true
if ($catalogExit -notin @(0, 1) -or !(Test-Path "$work/regression/coverage.json")) { throw "Incomplete catalog" }
```

The first catalog exits 1 if any comparison fails. Preserve the first coverage and failed report. A clean first run requires no replay. For a failed run, investigate the failure and, when a timing problem is suspected, run each affected group from the beginning on the same binaries and with the original deadlines. The example below is specific to the observed failures in this package. The [replay tool](../merge-pr-175/replay.py) checks the original exit, every case in the group, the catalog hash and every assembly digest. An assembly change requires a new full catalog.

```powershell
$replay = @("docs/validation/merge-pr-175/replay.py", "$work/tests", $sdk, "$work/regression", "$work/retry")
py -3 -B @replay platform
py -3 -B @replay tooling
py -3 -B @replay combine
```

The separate allocator-owner test deliberately exits nonzero while the unsupported thresholds differ. Check the console log and both row files for the 18 differences in each mode. Each .NET probe exits 2. The Python driver and its replay wrapper each exit 1. Keep the exit status and the full owner rows. Never include that diagnostic as a passing comparison.

```powershell
$PSNativeCommandUseErrorActionPreference = $false
py -3 -B @inputs "$work/owners" flagaudit-owners
$ownerExit = $LASTEXITCODE
$PSNativeCommandUseErrorActionPreference = $true
$receipt = Get-Content -Raw "$work/owners/receipt.json" | ConvertFrom-Json
if ($ownerExit -ne 1 -or $receipt.results.'flagaudit-owners'.exit -ne 1) { throw "Inspect changed allocator results" }
```

## Reading the evidence

* [Managed startup](managed/README.md), [flag input partitions](flagaudit/README.md), [tracer callbacks](erltracer/README.md), [token reset](reset-seq/README.md), [sequential tracing](seq-trace/README.md) and [match-spec words](trace-word/README.md) cover execution policy, validation order, state and isolation.
* [Scheduler](scheduler/README.md), [capacity](capacity/README.md), [binding](cpu-binding/README.md), [topology](cputopology/README.md), [scheduler limits](scheduler-flag/README.md), [clock](clock-flag/README.md) and [scheduling statistics](schedstats/README.md) separate logical state and machine observations. Do not compare elapsed time or utilization across processes as exact values.
* [Statistics](statistics/README.md), [port work](portqueue/README.md), [IO](ioobserve/README.md), [published reductions](reductions/README.md), [normal budget](contextreds/README.md), [dirty execution](dirtycontext/README.md) and [integer conversion](fconv/README.md) exercise observations from different callers. Trace recipients and measured counter populations are part of the evidence.
* [Spawn](spawn/README.md), [abandon](abandon/README.md), [startup](procstart/README.md), [reference counting](kernel-refc/README.md), [delayed DOWN](refc-delay/README.md), [heap minima](minflags/README.md) and [memory workers](memory/run.py) include successful and invalid calls, timing controls, retained stack frames and physical owner lifetimes. Check raw observations before drawing conclusions from the controlled cases.

Individual driver notes retain observations from development builds. Integrated receipts in this folder take precedence for the delivered build. Never combine different assembly sets or count two backends as two fixes of the same input.
