# Part 2749 – Admission before promotion and pending RPC retirement

This work builds on [the tuple change](https://github.com/develmax/Erlang.Net/commit/bae7144dd265d1e755a858ab833cc9a967dee009) in [PR 176](https://github.com/develmax/Erlang.Net/pull/176). The comparison uses OTP 29.2.1, ERTS 17.1.4 and .NET 10.0.11 on Windows x64. See the [run identities](run.json), [source bindings](bindings.json) and [whole observations](observations.zip).

## Young allocation and old space

[The OTP collector](https://github.com/erlang/otp/blob/6c3c93a67d57d665c2fe204fcf587cb22eaf328f/erts/emulator/beam/erl_gc.c#L1437-L1471) leaves room above the current heap top, including the stack. Its minor destination accounts for this gap and the larger of the live allocation before the attempt and the requested words plus the reserved margin. Adding the entire request to the source capacity moved small requests into the next size class. The [managed plan](../../../src/Runtime/Erlang.Runtime.Core/Processes/Context/ProcessContext.GcInfo.cs) now uses the same two terms. It retains both the attempted minor peak and the subsequent full sweep peak.

The [collection request](../../../src/Runtime/Erlang.Runtime.Core/Processes/Context/ProcessRuntime.CollectionRequests.cs) checks an enforced limit before reserving an old block or copying cells. A rejected attempt must leave the physical heap and collection counters unchanged. Live shared binary charges can reduce the available space on wake if survival is established. Provisional charges still require the post-collection check. Hibernation and the non-killing monitor retain their separate paths.

The [worker](../../../tests/Erlang.Tests/Resources/Beam/tuple_promotion.erl) keeps a tuple alive across allocations and collections. Its [BEAM instructions](disassembly.txt) include a four-word heap check. The [observer](capture.escript) exercises 15 lengths, 14 limits and both kill policies. It checks exit timing, the reply and the complete waiting state, including heap, total, stack, old and fragment words. Three OTP captures produced identical 66,775-byte images. The .NET [replay](Program.cs) selects managed `erlang` and the worker BEAM explicitly.

| Build | Different workers out of 420 | Capacity | Early exit | Extra kill | Missed kill |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Merged main](https://github.com/develmax/Erlang.Net/commit/51ea2b751997a50144fe4ec2835632d053891fd7) | 280 | 188 | 57 | 9 | 26 |
| Tuple change | 28 | 0 | 0 | 28 | 0 |
| This change | 0 | 0 | 0 | 0 | 0 |

These rows compare successive builds on the same inputs. The [matrix](matrix.json) counts each worker once. OTP and the final runtime returned identical ETF bytes, with 337 normal exits, 18 kills before readiness and 65 kills afterwards. Of the 402 waiting processes, 94 had an old generation and 168 held fragments. The [allocator probe](peak/Program.cs) inspects cancellation before teardown in 21 configurations. Six successful allocations remained available. In all 15 refusals the new check avoided the old allocation and left collection counts unchanged. The capacity including registers fell from 612 to 236 words in 13 cases, from 379 to 236 in one and from 609 to 233 in one.

The permanent cases exercise [physical rejection](../../../tests/Erlang.Tests/Runtime/Memory/TupleHeapChecks.Limits.cs) and [mature workers](../../../tests/Erlang.Tests/Runtime/Memory/TupleHeapChecks.Promotion.cs). The `tuple_alias` fixture exports `invoke/5` so the tail application reaches the worker. Rebuilt helpers repeated all 14 batches from the [preceding comparison](../part-2748/tuple-heap/README.md) against fresh OTP captures. All 16,978 distinct samples still agree. The [21 identity](identity.txt), [34 storage](storage.txt) and [44 trimming](trim.txt) observations retain their separate units. Segmented allocations, the slab ceiling, shared charge lifetime and the complete `process_info/2` and `spawn_opt/4` contracts remain open.

## Child exit during catalog cleanup

The [post-merge Windows catalog job](https://github.com/develmax/Erlang.Net/actions/runs/52191869080/job/161393230690) failed one of 23 async controls. The [aggregate gate](https://github.com/develmax/Erlang.Net/actions/runs/52191869080/job/161403797997) inherited this failure. The [retained failure](failure.zip) records three awaits in registry shutdown for a child deliberately killed with an RPC pending. No process remained, no deadline expired and the cleanup handle closed. The separate [resource job](https://github.com/develmax/Erlang.Net/actions/runs/52191869080/job/161417322082) passed on retry after its original checkout exhausted the job deadline.

The driver publishes a distinct retirement exception after physical settlement. A disposer that has already taken a snapshot of the retiring row can still observe the fault. The [child-death check](../../../tools/Validation/Erlang.AsyncMicrostateValidation/PendingRpcGateControls.cs) retains the open row before the actual kill, joins physical exit and cleanup, verifies removal and requires exactly one shared exception instance from both publications. Only this fault can satisfy the retirement check during disposal. The transport rule still applies separately. A different exception with the same text, a mixed group and an empty group fail the identity guard. A response, an unexpected link or incomplete settlement fails the control.

The [three local executions](catalog.json) each passed 23 controls. None reproduced the outer shutdown await from GitHub. The corrected controls exercised the real stored fault and the negative branches locally. The [collector checks](negative.py) rejected 12 altered outcomes. The catalog prepared 1,321 modules in 34 applications, passed nine portable native comparisons and matched all 176 raw captures. The own-state map protocol agreed while the raw key tuple differed. Preparation, raw comparison and public API acceptance are recorded separately.

## Release evidence and boundaries

The [focused report](focused.json) retains 170 existing checks and adds two physical regression cases. The [first catalog](initial.json) passed 11,142 of 11,143 tests. The `debug-dirty424` fixture timed out after 120 seconds during concurrent compilation. All 948 value and stack observations matched, but the own-state capture timed out. The following comparison reported its missing input. A separate run on the same binaries completed in 119,363 ms and matched all 12 own-state rows. This is a narrow timing margin. The initial failure remains in the evidence.

A fresh [complete run](full.json) without concurrent large builds passed 11,143 of 11,143 using the same 29 DLLs, case order and deadlines. [Coverage](coverage.json) records 8,119 platform, 1,726 term and 1,298 tooling cases. The [inventory](inventory.json) retains the 190 registered modules and 3,120 direct exports. The [contract registry](../../remaining-work/divergences.json) keeps 24 inherited APIs open along with ten additional cases and 14 order observations. Full semantic compatibility, platform equivalence and scheduling guarantees remain outside these results.

## Reproduction

Use a clean checkout of this revision, the [Windows environment and OTP admission](../part-2748/INTEGRATION.md) and a new directory `$out`. Set `$dotnet` to the SDK 10.0.400 executable and `$otp` to the root of the OTP 29.2.1 installation. The [observer script](replay.ps1) compiles its own projects from the two templates. It runs a fresh reference capture, checks DLL identities and verifies the complete ETF and allocator bytes. The logging control deliberately reaches a heap limit in a VM without an installed logger.

```powershell
$ErrorActionPreference = 'Stop'
$p = 'docs/validation/part-2749'
$env:DOTNET_ROOT = Split-Path $dotnet
$env:Path = "$env:DOTNET_ROOT;$env:Path"
$env:DOTNET_DefaultStackSize = '2000000'
$env:DOTNET_PROCESSOR_COUNT = '5'
& ./tools/prepare-regex-provider.ps1 -Repository $pwd.Path
& $dotnet build tools/Native/Erlang.PortProbe -c Debug -m:1
& $dotnet build tests/Erlang.Tests -c Release -m:2 -p:NuGetAudit=false -p:UseSharedCompilation=false --artifacts-path "$out/apps" -o "$out/tests"
py -3 -B docs/validation/part-2744/catalog.py "$out/tests" $dotnet "$out/regression"
py -3 -B tools/Validation/Erlang.OtpInventory/check-divergences.py "$out/regression/full.json"
& $dotnet exec --fx-version 10.0.11 "$out/tests/Erlang.Tool.dll" readiness docs "$out/regression/full.json" "$out/readiness"
& "$p/replay.ps1" -DotNet $dotnet -Otp $otp -RuntimeAssemblies "$out/tests" -Output "$out/promotion"
py -3 -B "$p/verify.py" --source
```

The PowerShell catalog also needs the admitted Windows headers and the prepared native toolchain. In a clean workspace `validate-otp-catalog.ps1` writes one new async directory under `artifacts/async-microstates`. Use that run's `observations.json` for the altered-record checks.

```powershell
$admission = 'artifacts/library376-official-compiler/official-admission.json'
& ./tools/validate-otp-catalog.ps1 -Admission $admission -Python $python -Output "$out/catalog"
$report = @(Get-ChildItem -Path 'artifacts/async-microstates/*/observations.json' -File)
if ($report.Count -ne 1) { throw 'Select the observation file from this catalog run' }
& $python -B "$p/negative.py" $report[0].FullName
```

Set `$python` to the Python 3.12 executable. Omit `--source` to recount the immutable checkpoint after later runtime edits. The source check verifies the actual plan inputs, including the driver's 102 files, and checks the referenced registry evidence. The [tuple checkpoint](../part-2748/tuple-heap/README.md) contains the earlier worker and allocation controls.
