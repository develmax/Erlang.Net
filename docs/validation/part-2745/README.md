# Part 2745 — Managed-only execution, gen, kernel_refc, queue sharing and Windows NIF errors

Windows x64, OTP 29.2.1 at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`, .NET SDK 10.0.400 and runtime 10.0.11. Parent [71aed213](https://github.com/develmax/Erlang.Net/commit/71aed21327a5d3187f9cf9065f9ce551c3824b2a). The [recorded output](results.txt) distinguishes the rebuilt integration tree, separate stripped builds and the earlier failure.

## Scope

| Check | Evidence on this tree |
| --- | --- |
| [Strict execution](managed/README.md) | Both public and explicit native profiles agreed with OTP. Ten permanent tests cover startup, selection, dynamic entry and failure visibility. |
| [gen](gen/README.md) | The stripped selection matched 70/70 direct rows. Both mixed selections matched 431/431 including 360 connected observations and one upstream call each. Four permanent tests exercise protocols and lifecycles. |
| [kernel_refc](kernel-refc/README.md) | Each of four .NET configurations matched 40 callback and 19 live checks with 12 clients. OTP and the three mixed runs passed kernel_SUITE:refc/1. Six permanent tests include maps callback errors. |
| [Delayed service](refc-delay/README.md) | Suspending the owner service during DOWN processing gave the same {true,false,false} on both engines. An earlier fixed-delay failure remains recorded below. |
| [Windows load_nif/2](nif/README.md) | Full 48,070-byte oracle ETF matched for all 41 rows on the AST, compiled generated C# and original BEAM on .NET paths. The fixture names only missing paths. |
| [Queue sharing](queue/README.md) | All six identity checks matched OTP after two collections with AST, compiled C# and original BEAM callers. The adjacent 220 tests cover queues and known nodes. |
| [Sender interruption](../part-2744/README.md) | 804 successful pairs and 2,412 DOWN signals on each engine. |
| [Crash reports](../part-2720/README.md) | 62 exits and 58 reports matched across three runs. |
| [Copy boundaries](../part-2735/README.md) and [relocation limits](../part-2738/README.md) | Both limit and root runs passed. 931 words retained the source in place. 932 permitted promotion. All three pinning profiles passed. |

The [managed-only options](managed/README.md) cover runtime execution and loading, with an observable violation even after a caught error. Host plugins and arbitrary CLR calls remain trusted. An empty PATH and builds without the interpreter, original images and helper resources provide independent evidence for the selected cases. The regular mixed runtime retains its original images.

An early upstream run during development raised `{badmatch,true}`. The earlier host exception did not identify the source assertion. OTP checks the scheduler flag after fixed sleeps. The [separate delay experiment](refc-delay/README.md) demonstrates a possible observation while cleanup is delayed. It cannot establish the reason for the earlier failure. The integrated run included the original test without a retry or timing change.

A separate native upgrade experiment was blocked during automatic review. No initializer from that attempt executed. Pending on_load generation dispatch can still reject a missing filename at admission while the OTP observation reached a load error. This remains part of the [open load_nif/2 entry](../../remaining-work/divergences.json). The Windows comparison cannot establish native ABI, upgrade, callback, Unix or other locale compatibility.

## Development failures

The [failure reports](development.json) keep the initial catalog and the queue-corrected build separate. Each entry identifies its own assemblies, raw report digest, failures and relevant stack frames with workstation paths removed. Neither build contributes a pass to the final catalog.

The first run passed 10,765 of 10,767 tests. The queue fixture exceeded its existing 15-second deadline and motivated the [sharing repair and measurements](queue/README.md). The GZip host test invoked the single-parameter decompressor by reflection after a guard had changed the helper signature. Loader entry points now enforce the policy, including both asynchronous paths. The pure decompressor retains its original signature. The test and its strict member boundaries are unchanged.

The next build included the queue repair and two permanent cases. Four platform checks failed while other compiler and test processes were active. The dirty-debug comparison matched all 948 main rows and timed out collecting separate own-state data. The sharing comparison matched 104 of 624 rows and timed out collecting stacks. Two connected actor waits in the maps and proc_lib checks also timed out. The partial counts do not establish equivalence. A separate build after the loader repair passed the 18 connected cases, including all four, with the original deadlines under lower contention. The earlier cause cannot be isolated from the timing data alone.

## Reproduction

Use a checkout containing the verified OTP tag. Use distinct output directories for each build and catalog. Run from the repository root. The [inventory instructions](../../../tools/Validation/Erlang.OtpInventory/README.md) describe the matching release capture and negative controls.

```powershell
$sdk = (Resolve-Path artifacts/sdk400/dotnet.exe).Path
$reference = (Resolve-Path artifacts/otp2921).Path
$oracle = "$env:USERPROFILE/otp-review-1221/oracle"
$escript = "$oracle/bin/escript.exe"
$env:Path = "$(Split-Path $sdk);$env:Path"
$release = "$pwd/artifacts/p63-replay/tests"
$v = "docs/validation/part-2745"
& $sdk build tests/Erlang.Tests/Erlang.Tests.csproj -c Release -m:1 -p:UseSharedCompilation=false -p:NuGetAudit=false -o $release
py -3 "$v/managed/run.py" $sdk $escript
py -3 "$v/gen/run.py" $sdk $escript $reference
py -3 "$v/kernel-refc/run.py" $sdk $escript $reference
py -3 "$v/nif/run.py" $release $sdk $escript
py -3 "$v/queue/run.py" $release $sdk $escript artifacts/p63-replay/queue
py -3 docs/validation/part-2744/run.py $release $sdk $escript
py -3 docs/validation/part-2720/verify.py $escript $release $sdk
py -3 docs/validation/part-2735/run.py $release $sdk $escript
py -3 docs/validation/part-2735/roots.py $release $sdk $escript
py -3 docs/validation/part-2738/run.py $release $sdk
py -3 docs/validation/part-2744/catalog.py $release $sdk artifacts/p63-replay/regression
```

The Release catalog and the stripped probes have different assembly identities. The catalog driver checks all DLL hashes before and after every disjoint group and fails if any name is missing or duplicated. The [source bindings](bindings.json) and [native bindings](native-bindings.json) identify revised dependencies. The [registration inventory](../../remaining-work/OTP_RUNTIME_INVENTORY.md) counts the union of separate library profiles. The [readiness ledger](../../mfa-compatibility.json) retains the existing acceptance decisions.
