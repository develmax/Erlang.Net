# Part 2744 — Interrupt a sender during local transfer

Windows x64, SDK 10.0.400, .NET 10.0.11, OTP 29.2.1. The reference tag resolves to `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. The starting runtime was built from `23118385939f97a637c9309fae7e43f3fb2e9387`.

## Failure and fix

The [pre-fix excerpt and post-fix output](results.txt) show a sender publishing another 105 messages after the receiver observed its DOWN. The initial 12 × 128 oracle run preserved order in both modes. The number of late messages in a failing run depends on scheduling.

The OTP signal ordering rule in `system/doc/reference_manual/ref_man_processes.md` (line 507) applies to one sender and one destination. The local ERTS path starts at `erts_send_message` in `erts/emulator/beam/erl_message.c` (line 698). A managed host callback can outlive logical process removal. It could enter a send after the monitor signal, or complete a staged copy in that interval. Testing cancellation before starting the copy leaves the second race open.

The runtime now checks sender termination under the same lock as process removal at admission, after a failed staging attempt and before publication. This includes aliases and the legacy local paths. The rejection unwinds the existing staged graph and borrows. Senderless host and timer delivery keeps its existing behavior. The [permanent regression](../../../tests/Erlang.Tests/Runtime/Processes/Lifecycle/InterruptedSendChecks.cs) deliberately resumes a callback after DOWN and attempts sync and async delivery by PID, registered name and reply alias. It also proves that rejected sends leave the one-shot alias available for host delivery. [Focused result](new.json).

## Differential evidence

Each receiver monitors its sender before it accepts a numbered prefix. It selectively receives the marker and collects while the prefix stays queued. The owner kills the sender either before the suffix, racing the entire suffix or racing its second half. Both the receiver and the owner validate the sender's killed DOWN. The owner also checks the normal receiver DOWN. The receiver collects again, checks every index and every byte of the 4 KiB payload, then checks for late messages. On .NET the probe also checks the backing reference count, waits for callback completion, and waits for retirement of the specific native backing.

| Rounds per mode | Prefix depth | Pairs per engine | DOWN per engine |
| ---: | ---: | ---: | ---: |
| 60 | 32 | 120 | 360 |
| 300 | 64 | 600 | 1,800 |
| 12 | 512 | 24 | 72 |
| 30 | 1 | 60 | 180 |
| 402 | All | 804 | 2,412 |

Both engines passed every trial. Each permits a different contiguous prefix within the phase bounds. The last number in each output row is the observed message count. It is deliberately allowed to vary. The check covers local PID sends, with name and alias coverage in the permanent test. It does not prove distributed signal ordering, physical equality with ERTS or freedom from all leaks.

The same Release output passed 125 paired observations from Parts 2731–2735, including the compound and root cases. Part 2734 checked 32 moves, shared identity, promotion, stale views and 1,024 cross-slab aliases. Part 2738 kept the minor collection in place at 931 words and promoted at 932. Parts 2741–2743 ran again with 16 rounds at depth 128. Part 2720 matched 62 exits and 58 crash reports. The six Part 2731 native filename controls in results.txt are OTP observations only. The [24 exact ledger regressions](ledger.json) passed. Their full [acceptance gates](../../remaining-work/divergences.json) remain open.

## Release catalog and reports

The [full catalog](full.json) passed 10,747 of 10,747 tests. The [hashes and disjoint blocks](coverage.json) bind the same Release DLLs before and after each run. The compiler, native, OTP, ports/distribution and process blocks contributed 7,862 passes, terms 1,696 and tooling 1,189. The runner checks catalog names, order, totals, overlap, coverage and return codes before constructing the combined report. This includes the port cases which previously failed in a restricted environment. The old 10,746-test Part 2649 report remains the comparison snapshot.

The first readiness run rejected ten stale native source bindings. Their previous bytes all matched `a5c562758027d7b6c46c51bf474808190e775037`. Review covered catch depth, shared-size traversal, copying and promotion, native cell moves, borrow pinning, hibernation and process publication. The [source changes](native-bindings.json) leave all 18 native evidence records and the fixed native inventory classifications unchanged. [Raw binding checks](bindings.json) and the readiness CLI then passed. The default ledger retained all 745 registrations across 22 modules and all 24 open signatures. See the [per-module delta](../../MODULE_READINESS.md).

The SDK layout check on touched production, test and tool files found three existing issues in ProcessRuntime.cs outside the two sender checks. The root validation pipeline, native platform matrices, remote CI and package tests were not run by this catalog.

Rendering the updated ledger into docs refreshed the generated evidence links. The [API checker](api.json) covered 745 commands, 139 pages and 1,273 local links. Generated text uses LF with trailing whitespace removed.

## Reproduction

Run from the repository root. Use an unused output directory. The installed runtime supplies the oracle. The source checkout needs the exact tagged objects. This workspace used a separate shallow clone under `artifacts/otp2921` because the sibling checkout lacked the required tag.

```powershell
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
$sdk = (Resolve-Path artifacts/sdk400/dotnet.exe).Path
$env:Path = "$(Split-Path $sdk);$env:Path"
$escript = "$env:USERPROFILE/otp-review-1221/oracle/bin/escript.exe"
$work = "artifacts/verify-2744"
$release = "$work/tests"
$part = "docs/validation/part-2744"
& $sdk build tests/Erlang.Tests -c Release -m:1 -p:NuGetAudit=false -p:UseSharedCompilation=false -o $release
py -3 "$part/run.py" $release $sdk $escript
py -3 docs/validation/part-2720/verify.py $escript $release $sdk
foreach ($n in 2731,2732,2733,2734,2735) {
    py -3 "docs/validation/part-$n/run.py" $release $sdk $escript
}
py -3 docs/validation/part-2732/compound.py $release $sdk $escript
py -3 docs/validation/part-2735/roots.py $release $sdk $escript
py -3 docs/validation/part-2738/run.py $release $sdk
foreach ($n in 2741,2742,2743) {
    py -3 "docs/validation/part-$n/run.py" $release $sdk 16 128 $escript
}
& $escript docs/validation/part-2731/nif.escript
py -3 "$part/catalog.py" $release $sdk "$work/regression"
py -3 tools/Validation/Erlang.OtpInventory/check-divergences.py "$work/regression/full.json"
py -3 tools/Build/Erlang.Tool/verify-mfa-source-bindings.py --repository . --output "$work/bindings.json"
& $sdk "$release/Erlang.Tool.dll" readiness docs "$work/regression/full.json" "$work/readiness"
node tools/Validation/check-api-documentation.cjs
```

The [inventory instructions](../../../tools/Validation/Erlang.OtpInventory/README.md) reproduce the independent distribution and registration audit. The historical registration ledger and the cross-profile union use different scopes. Quoted operators in bif.tab now contribute to the [source inventory](../../otp-inventory.md). All 553 static native signatures agree with the VM list.
