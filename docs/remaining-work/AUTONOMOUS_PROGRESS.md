# Managed OTP contracts

Branch `feature/managed-otp-integration` starts at the [main merge of PR 175](https://github.com/develmax/Erlang.Net/commit/51ea2b751997a50144fe4ec2835632d053891fd7) and targets [OTP 29.2.1](../../reference-baseline.json). Use the Windows oracle and the immutable tag at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. Do not change the sibling OTP checkout.

## Current checkpoint

[PR 176](https://github.com/develmax/Erlang.Net/pull/176) contains [Part 2749](https://github.com/develmax/Erlang.Net/commit/ca371223bad5a241c950b145744b43ca8a8e3760). Resolve the Part 2750 commit with the command below and compare the current remote head before resuming.

[Part 2750](../validation/part-2750/README.md) passes 11,408 Release tests after the compiler reflection and ETS growth test fixes. The four hosted dictionary signatures now match on the tested inputs. The register has 24 inherited and nine additional open signatures, 38 additional bounded fixes and 15 further order observations. Keep the failed cold loading diagnostics alongside the 14 passing default profiles. Verify CI and review on the latest commit before merging.

### Part 2749

This branch tracks [PR 176](https://github.com/develmax/Erlang.Net/pull/176). The [published parent](https://github.com/develmax/Erlang.Net/commit/bae7144dd265d1e755a858ab833cc9a967dee009) contains the tuple changes. Resolve the Part 2749 commit with the command below, then compare it with the remote branch before resuming. Verify the latest GitHub jobs, comments and head separately.

The [promotion and driver checks](../validation/part-2749/README.md) cover physical rejection, small heap requests and retirement after an actual child kill. Of 420 mature-worker observations, 280 differed on merged main, 28 on the parent and zero on this build. All 15 refused probes retained their original physical capacity. The new observers also passed six accepted controls and repeated 16,978 earlier observations unchanged. The catalog measured 1,321 modules across 34 image-bearing applications and all 23 async controls passed locally. See the [first attempt](../validation/part-2749/initial.json) and [complete Release coverage](../validation/part-2749/coverage.json) for the test history.

The [inventory](../validation/part-2749/inventory.json) still records 190 C# registrations with 3,120 distinct APIs, 178 export-complete rows, 12 partial rows, 1,131 BEAM-only modules and 40,249 missing direct APIs. No whole module has a managed-only compatibility certificate. The original 24 open contracts, ten additional open signatures and 14 order observations remain separate. Extend the generated providers and instrument archive, local file and logger selections separately. Keep the 80-word segmented allocation, wake timing and 256 MiB replies as real runtime targets.

### Earlier checkpoints

The [tuple and collection follow-up](../validation/part-2748/tuple-heap/README.md) builds on [PR 175](https://github.com/develmax/Erlang.Net/pull/175), merged at [51ea2b75](https://github.com/develmax/Erlang.Net/commit/51ea2b751997a50144fe4ec2835632d053891fd7). Its tree matches [a71e36aa](https://github.com/develmax/Erlang.Net/commit/a71e36aa397275b11ecf20310e341e68de235a11), which repaired the [Windows DETS failures](../validation/part-2748/ci-windows/README.md). The 38 successful GitHub checks and five skipped publication jobs belong to that earlier head. The merge includes [Part 2746](https://github.com/develmax/Erlang.Net/commit/e458f36ce892796971d09b34d67e778742c9bc81). Use the commands below to locate this checkpoint and verify the new branch independently.

The [Release catalog](../validation/part-2748/tuple-heap/coverage.json) passed 11,141 cases. All 16,978 ordinary and limited worker observations match the OTP reference. Of these, 7,922 differed on the parent. All 78 physical controls passed. The [Windows Debug run](../validation/part-2748/tuple-heap/windows.json) retained both original deadlines and passed 123 managed and 124 original checks. The [fresh inventory](../validation/part-2748/tuple-heap/inventory.json) changes assembly identities only.

[Part 2747](../validation/part-2747/README.md) completed its [10,924-case catalog](../validation/part-2747/full.json) and [five comparison groups](../validation/part-2747/receipts/observations.json). The [coverage record](../validation/part-2747/coverage.json) identifies the replayed partitions. The [development history](../validation/part-2747/development.json) keeps the failures. Use [these commands](../validation/part-2747/INTEGRATION.md) for a new build. The last remote feature and PR tip confirmed at that stage is [e401c60b](https://github.com/develmax/Erlang.Net/commit/e401c60b11f43d1ed8fa7118d5b95e1f017ea0ef). Recheck both refs as described below.

[PR 175 integration](../validation/merge-pr-175/README.md) combines that feature history with main at `3f59e3890b6fe0e9a06315b6a41ffa6d06175837`. The [catalog](../validation/merge-pr-175/full.json) contains 10,794 passes from three complete partitions on the same Release binaries. Four initial platform timeouts are preserved. The [guide](../validation/merge-pr-175/README.md#reproduction) includes the validation commands. All seven scheduler runs and the source checks passed locally. Verify the current integration commit with `git ls-remote origin refs/heads/feature/managed-otp-contracts refs/pull/175/head` and compare with `git rev-parse HEAD` before applying the next package.

[Part 2746](../validation/part-2746/README.md) passed the [complete Release catalog](../validation/part-2746/full.json). The [three partitions](../validation/part-2746/coverage.json) passed 7,878, 1,697 and 1,219 cases on the same binaries. The [first Release](../validation/part-2746/development.json) reproduced one graph timeout. The replacement Release in `artifacts/p64b/tests` passed the unchanged deadline, [ten focused cases](../validation/part-2746/integrated/early.json), [19 controls](../validation/part-2746/runtime/controls.json), [358 paired calls](../validation/part-2746/runtime/results.json) and [13 related scripts](../validation/part-2746/integrated/related.json). The verified parent is [Part 2745](https://github.com/develmax/Erlang.Net/commit/9cf8cb174dd982c435916163b9640a5469f6914a). [Part 2746](https://github.com/develmax/Erlang.Net/commit/e458f36ce892796971d09b34d67e778742c9bc81) was verified on the remote feature branch and [PR 175](https://github.com/develmax/Erlang.Net/pull/175).

The parent publication of Part 2745 is [Part 2744](https://github.com/develmax/Erlang.Net/commit/71aed21327a5d3187f9cf9065f9ce551c3824b2a). The remote branch and local HEAD were both checked at that commit with a clean worktree. Recheck with `git ls-remote origin refs/heads/feature/managed-otp-contracts` and `git rev-parse HEAD` before integrating new work.

[Part 2745](../validation/part-2745/README.md) passed the [full Release catalog](../validation/part-2745/full.json). The [three groups](../validation/part-2745/coverage.json) contain 7,872, 1,697 and 1,200 tests. All [5,465 source and evidence bindings](../validation/part-2745/bindings.json) matched. The [API verifier](../validation/part-2745/api.json) checked 139 pages and 1,273 links. The integrated Release output is under `artifacts/p63c/tests`. Its 10,769-test catalog adds 22 permanent tests. Rerun the [strict probes](../validation/part-2745/managed/README.md), [gen](../validation/part-2745/gen/run.py), [kernel_refc](../validation/part-2745/kernel-refc/README.md), [queue sharing](../validation/part-2745/queue/README.md) and [filename comparisons](../validation/part-2745/nif/README.md) after any source change. The collections, calendar, VM flags and process-memory changes are isolated from this build.

The first build exposed a queue timeout and a changed signature in the GZip loader. The next build corrected queue sharing. Its first group failed four timing checks under load. The debug comparisons recorded timeouts in separate own-state and stack captures. A subsequent build of the updated source passed all 18 connected cases under the original deadlines, including GZip, all ten policy controls and both debug comparisons. Retain failed catalog reports separately. Only accept a complete matching catalog on the final source.

[Part 2744](../validation/part-2744/README.md) fixed a sender publishing after a receiver had consumed its DOWN. Local sends check logical sender termination under the publication lock. The paired 12 × 128 probe first observed 105 late messages. The expanded run passed 804 pairs per engine with 2,412 DOWN signals each. The earlier Part 2743 replay passed 804 pairs and 1,608 DOWN signals per engine. The permanent PID, name and alias regression passed. All 24 inherited regression cases passed on the rebuilt assemblies. Their broader acceptance criteria remain open.

The rebuilt [Release catalog](../validation/part-2744/full.json) passed all 10,747 cases in three disjoint groups. [Assembly and report hashes](../validation/part-2744/coverage.json) and [5,465 raw source and evidence checks](../validation/part-2744/bindings.json) passed. The [readiness report](../MODULE_READINESS.md) compares the default registry with Part 2649. Reproduce with the [Windows commands](../validation/part-2744/README.md#reproduction).

## Registration measurements

The [Part 2750 inventory](../validation/part-2750/inventory.json) counts 223 registered modules including 133 generated and 90 other providers across 25 of 34 applications with images. There are 206 complete export sets, 17 partial, 1,098 BEAM-only and zero certified modules. Of 43,369 public exports, 3,680 have direct registrations, 39,689 lack them and 43,165 remain unverified in the separate compatibility ledger. There are 14 unbound native entries, 13 unsupported markers, zero NotImplementedException markers and no exhaustive functional stub count.

### Part 2748 measurements

[Part 2748](../validation/part-2748/inventory.json) has 3,120 distinct non-metadata exports in 190 modules across 25 of 34 image-bearing libraries. Of those modules, 113 are generated C# and 77 use manual or host implementations. There are 178 complete export sets, 12 partial sets, 184 strict startup selections and zero certified modules or libraries. Of 1,321 modules, 1,131 still have only an original image at the module boundary. No primary module is missing both an image and a direct registration. Of 43,369 non-metadata exports, 40,249 lack direct C# registration and 43,165 remain unverified outside the known-divergence group. Fourteen native entries are unbound under catalog selection alone. The runtime and managed libraries contain zero NotImplementedException markers, and the managed libraries contain 13 NotSupportedException markers. No exhaustive functional stub count is established.

Relative to Part 2743 this adds 149 modules and 1,379 direct functions. The [current inventory](OTP_RUNTIME_INVENTORY.md) and [module changes](../validation/part-2748/modules.md) separate source coverage from tested execution. The [register](divergences.json) retains 24 inherited open signatures. Another 31 signatures have corrections for the measured cases. Ten additional signatures remain open, including [three large ram_file replies](../validation/part-2748/ci-windows/large.json). Another 14 ordering observations remain separate. The 110 startup rows now matching OTP span seven inherited and eight additional signatures. Rows, signatures and modules have independent denominators.

### Prior measurements

[Part 2747](../validation/part-2747/inventory.json) has 2,053 direct MFA (+19) across 54 modules (+3) in five libraries. There are 51 complete non-metadata registration sets, three incomplete sets, 48 strict startup choices and no standalone module or application certifications. The remaining 1,267 modules use original images at the public boundary. There are 41,316 API entries without a direct C# registration and 43,165 unverified entries outside the historical and known-divergence groups. The exact functional stub count is unknown. Fourteen native stubs need additional providers. The [register](divergences.json) records 24 inherited open signatures and 19 additional corrections in their measured scopes.

The [Part 2746 audit](../validation/part-2746/README.md) reported 2,034 direct MFA (+255) in 51 modules (+8) across four libraries. There are 48 complete and three incomplete non-metadata export registrations. All 51 remain partially managed pending standalone acceptance. There are 1,270 BEAM-only modules (down eight), 41,335 API entries without a direct C# registration and 43,165 unverified API entries outside the known differences and historical verification categories. The [register](divergences.json) retains all 24 inherited gates. The 15 additional corrections include seven ETS operations and three Windows time conversions measured against Part 2745. Separate the measured behaviors from general compatibility.

Part 2745 had 1,779 direct MFA (+38) in 43 modules (+2) and four libraries. Forty modules have complete non-metadata export registrations and three have incomplete registrations. All 43 remain partially managed until standalone acceptance. 1,278 modules are BEAM-only (down two), 41,590 API entries have no direct C# registration and 43,165 are unverified outside the two ledger categories of known divergence and historical verification. The register retained 24 inherited gates and five additional local corrections including queue:in/2 and queue:out/1.

### Part 2744 baseline

The Windows distribution has 36 library directories, 35 application descriptors and 34 libraries with primary images. 1,321 primary BEAM files match the packaged copies. There are 43,369 non-metadata exports. Direct C# registrations across the observed profiles cover 1,741 signatures in 41 modules across four libraries. Of those modules, 38 have all non-metadata exports registered. All 41 still need standalone acceptance. No entire application or module is certified for standalone execution here. 1,280 modules are BEAM-only at the public boundary and 41,628 MFA lack a direct registration. No primary image is missing. Fourteen native entry points need additional providers in the catalog probe. The exhaustive functional stub count is unknown.

The [default ledger](../mfa-compatibility.json) covers 745 MFA in 22 modules. Its 180 verified entries, 541 pending entries and 24 known differences are separate from executable export counts. Review historical evidence referring to earlier OTP releases. No inherited signature has been promoted.

## Work queue

1. Trace the [cold and unreserved controls](../validation/part-2750/DIAGNOSTICS.md). Compare controller ETS metadata with OTP and rerun the bucket and identifier controls on the resulting build.
2. Keep the original hibernation guards. Measure the first wake allocation and the next collections. Trace literal closures, delayed continuations, old generation size, heap fragments and live/max-heap charges through release. See [open cases](../validation/part-2748/process/README.md).
3. Replay ordinary wire and deterministic graph inputs, preserving the first atom admission and exact output order. Retain the ambient observations. Expand standalone generation using the actual dependency closure and retain explicit original alternatives.
4. Reproduce the three [256 MiB reply differences](../validation/part-2748/ci-windows/large.json). Track representation changes through slicing, serialization, process transfer and collection. Extend local file, archive, loader and I/O providers. Check callbacks, malformed input, timer cancellation, owner exit, path isolation, window and platform boundaries. Preserve the zlib suite timetrap separately from the exact stream replay.
5. Continue [each inherited contract](divergences.json), including complete process inspection, remote startup and crash reports, scheduling, tracing and physical storage after interruption. The 48 tested allocator threshold comparisons pass. Their coverage cannot prove every allocation site or counter.
6. Keep load_nif/2 open. Selected generations now match the failed-open controls. An earlier automatic review blocked executing an external initializer. No native initializer ran in the [new probe](../validation/part-2748/pending-nif/README.md). Real upgrades, callbacks, ABI, resource migration and unload remain separate.
7. Repeat mixed and stripped builds, actual route checks, upstream comparisons, inventory, all catalog groups and release-input checks on each package. Preserve raw failures, timeouts and untested platforms. Check the current PR head and all outstanding reviews and runs. Publish only verified changes to the feature branch.

## Resume on this Windows workspace

Use the contracts worktree. Inspect `git status -sb`, the branch tip, [current progress](../PROGRESS.md), [next tasks](../NEXT_STEPS.md) and the latest [changelog](../../CHANGELOG.md) before editing. Paths below are local build inputs. Rebuild after source edits.

```powershell
$sdk = (Resolve-Path artifacts/sdk400/dotnet.exe).Path
$env:Path = "$(Split-Path $sdk);$env:Path"
$oracle = "$env:USERPROFILE/otp-review-1221/oracle"
$reference = "artifacts/otp2921"
git -C $reference rev-parse 'OTP-29.2.1^{commit}'
Get-Content "$oracle/releases/29/OTP_VERSION"
git status -sb
git log -1 --format=%H -- docs/validation/part-2750/full.json
git ls-remote origin refs/heads/feature/managed-otp-integration refs/heads/main
$dotnet = $sdk
$otp = $oracle
$otpSource = (Resolve-Path $reference).Path
$part = "docs/validation/part-2748"
py -3 -B "$part/ci-windows/verify.py" --parent
py -3 -B "$part/ci-windows/verify.py"
py -3 -B "$part/tuple-heap/verify.py"
py -3 -B docs/validation/part-2749/verify.py
py -3 -B docs/validation/part-2750/verify.py --source
py -3 -B tools/Validation/Erlang.OtpInventory/check-divergences.py docs/validation/part-2750/full.json
```

Continue with [the build, oracle and catalog commands](../validation/part-2748/INTEGRATION.md). The repository under `artifacts/otp2921` supplies the verified tag that was missing in the sibling checkout. SDK 10.0.400 includes runtime 10.0.11. Preserve the ignored staged inputs while they are in use. No persistent Codex goal API was available. This file and the inventory are the restart record.
