# Managed OTP contracts

Branch `feature/managed-otp-contracts` targets [OTP 29.2.1](../../reference-baseline.json). Publication is restricted to this branch. Use the Windows oracle and the immutable tag at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. Do not change the sibling OTP checkout.

## Current checkpoint

[Part 2747](../validation/part-2747/README.md) completes the local [10,924-case catalog](../validation/part-2747/full.json) and [five comparison groups](../validation/part-2747/receipts/observations.json). The [coverage record](../validation/part-2747/coverage.json) identifies the replayed partitions. The [development history](../validation/part-2747/development.json) keeps the failures. Use [these commands](../validation/part-2747/INTEGRATION.md) for a new build. The last remote feature and PR tip confirmed before this commit is [e401c60b](https://github.com/develmax/Erlang.Net/commit/e401c60b11f43d1ed8fa7118d5b95e1f017ea0ef). Recheck both refs as described below.

[PR 175 integration](../validation/merge-pr-175/README.md) combines that feature history with main at `3f59e3890b6fe0e9a06315b6a41ffa6d06175837`. The [catalog](../validation/merge-pr-175/full.json) contains 10,794 passes from three complete partitions on the same Release binaries. Four initial platform timeouts are preserved. The [guide](../validation/merge-pr-175/README.md#reproduction) includes the validation commands. All seven scheduler runs and the source checks passed locally. Verify the current integration commit with `git ls-remote origin refs/heads/feature/managed-otp-contracts refs/pull/175/head` and compare with `git rev-parse HEAD` before applying the next package.

[Part 2746](../validation/part-2746/README.md) passed the [complete Release catalog](../validation/part-2746/full.json). The [three partitions](../validation/part-2746/coverage.json) passed 7,878, 1,697 and 1,219 cases on the same binaries. The [first Release](../validation/part-2746/development.json) reproduced one graph timeout. The replacement Release in `artifacts/p64b/tests` passed the unchanged deadline, [ten focused cases](../validation/part-2746/integrated/early.json), [19 controls](../validation/part-2746/runtime/controls.json), [358 paired calls](../validation/part-2746/runtime/results.json) and [13 related scripts](../validation/part-2746/integrated/related.json). The verified parent is [Part 2745](https://github.com/develmax/Erlang.Net/commit/9cf8cb174dd982c435916163b9640a5469f6914a). [Part 2746](https://github.com/develmax/Erlang.Net/commit/e458f36ce892796971d09b34d67e778742c9bc81) was verified on the remote feature branch and [PR 175](https://github.com/develmax/Erlang.Net/pull/175).

Next integrate the physical arena, binary scratch storage and timer work. Check process lifetime and hibernation, sofs, Core Erlang, the filesystem and the generated C# sources. Rerun the oracle and inventory on the integrated binaries. Staging worktrees and their counts remain separate until those checks pass.

### Earlier checkpoints

The parent publication of Part 2745 is [Part 2744](https://github.com/develmax/Erlang.Net/commit/71aed21327a5d3187f9cf9065f9ce551c3824b2a). The remote branch and local HEAD were both checked at that commit with a clean worktree. Recheck with `git ls-remote origin refs/heads/feature/managed-otp-contracts` and `git rev-parse HEAD` before integrating new work.

[Part 2745](../validation/part-2745/README.md) passed the [full Release catalog](../validation/part-2745/full.json). The [three groups](../validation/part-2745/coverage.json) contain 7,872, 1,697 and 1,200 tests. All [5,465 source and evidence bindings](../validation/part-2745/bindings.json) matched. The [API verifier](../validation/part-2745/api.json) checked 139 pages and 1,273 links. The integrated Release output is under `artifacts/p63c/tests`. Its 10,769-test catalog adds 22 permanent tests. Rerun the [strict probes](../validation/part-2745/managed/README.md), [gen](../validation/part-2745/gen/run.py), [kernel_refc](../validation/part-2745/kernel-refc/README.md), [queue sharing](../validation/part-2745/queue/README.md) and [filename comparisons](../validation/part-2745/nif/README.md) after any source change. The collections, calendar, VM flags and process-memory changes are isolated from this build.

The first build exposed a queue timeout and a changed signature in the GZip loader. The next build corrected queue sharing. Its first group failed four timing checks under load. The debug comparisons recorded timeouts in separate own-state and stack captures. A subsequent build of the updated source passed all 18 connected cases under the original deadlines, including GZip, all ten policy controls and both debug comparisons. Retain failed catalog reports separately. Only accept a complete matching catalog on the final source.

[Part 2744](../validation/part-2744/README.md) fixed a sender publishing after a receiver had consumed its DOWN. Local sends check logical sender termination under the publication lock. The paired 12 × 128 probe first observed 105 late messages. The expanded run passed 804 pairs per engine with 2,412 DOWN signals each. The earlier Part 2743 replay passed 804 pairs and 1,608 DOWN signals per engine. The permanent PID, name and alias regression passed. All 24 inherited regression cases passed on the rebuilt assemblies. Their broader acceptance criteria remain open.

The rebuilt [Release catalog](../validation/part-2744/full.json) passed all 10,747 cases in three disjoint groups. [Assembly and report hashes](../validation/part-2744/coverage.json) and [5,465 raw source and evidence checks](../validation/part-2744/bindings.json) passed. The [readiness report](../MODULE_READINESS.md) compares the default registry with Part 2649. Reproduce with the [Windows commands](../validation/part-2744/README.md#reproduction).

## Registration measurements

[Part 2747](../validation/part-2747/inventory.json) has 2,053 direct MFA (+19) across 54 modules (+3) in five libraries. There are 51 complete non-metadata registration sets, three incomplete sets, 48 strict startup choices and no standalone module or application certifications. The remaining 1,267 modules use original images at the public boundary. There are 41,316 API entries without a direct C# registration and 43,165 unverified entries outside the historical and known-divergence groups. The exact functional stub count is unknown. Fourteen native stubs need additional providers. The [register](divergences.json) records 24 inherited open signatures and 19 additional corrections in their measured scopes.

The [current distribution audit](OTP_RUNTIME_INVENTORY.md) reports 2,034 direct MFA (+255) in 51 modules (+8) across four libraries. There are 48 complete and three incomplete non-metadata export registrations. All 51 remain partially managed pending standalone acceptance. There are 1,270 BEAM-only modules (down eight), 41,335 API entries without a direct C# registration and 43,165 unverified API entries outside the known differences and historical verification categories. The [register](divergences.json) retains all 24 inherited gates. The 15 additional corrections include seven ETS operations and three Windows time conversions measured against Part 2745. Separate the measured behaviors from general compatibility.

Part 2745 had 1,779 direct MFA (+38) in 43 modules (+2) and four libraries. Forty modules have complete non-metadata export registrations and three have incomplete registrations. All 43 remain partially managed until standalone acceptance. 1,278 modules are BEAM-only (down two), 41,590 API entries have no direct C# registration and 43,165 are unverified outside the two ledger categories of known divergence and historical verification. The register retained 24 inherited gates and five additional local corrections including queue:in/2 and queue:out/1.

### Part 2744 baseline

The Windows distribution has 36 library directories, 35 application descriptors and 34 libraries with primary images. 1,321 primary BEAM files match the packaged copies. There are 43,369 non-metadata exports. Direct C# registrations across the observed profiles cover 1,741 signatures in 41 modules across four libraries. Of those modules, 38 have all non-metadata exports registered. All 41 still need standalone acceptance. No entire application or module is certified for standalone execution here. 1,280 modules are BEAM-only at the public boundary and 41,628 MFA lack a direct registration. No primary image is missing. Fourteen native entry points need additional providers in the catalog probe. The exhaustive functional stub count is unknown.

The [default ledger](../mfa-compatibility.json) covers 745 MFA in 22 modules. Its 180 verified entries, 541 pending entries and 24 known differences are separate from executable export counts. Review historical evidence referring to earlier OTP releases. No inherited signature has been promoted.

## Work queue

1. Preserve the managed-only guards and extend negative controls to each new profile. Retain explicit mixed selection. Review gen, proc_lib and kernel_refc behavior on real callers.
2. Keep load_nif/2 open. A separate attempt to exercise a native upgrade fixture was stopped during automatic safety review. No initializer from that attempt ran. When a new on_load generation is pending, a missing filename returned load_failed on OTP and a PendingCurrentAmbiguous admission exception locally. Preserve the known loader ambiguity until the generation is selected from the active code frame. ABI, callbacks, upgrades and platform parity remain open.
3. Expand the strict and original collection replays with new callers. Keep ordered results, exception stacks and ETS table lifetimes intact. Continue the source-guided ports of sofs, Core Erlang utilities, file and operating system modules. Verify generated C# separately from direct manual ports.
4. Implement remaining process_info selectors and account for owned memory, off-heap messages, dictionary and links. Compare all default and explicit projections, then repeat spawn policy, GC, hibernation and crash-report tests. Verify limits during relocation and forced teardown.
5. Check each threshold with a physical owner. Extend trace tests to linked and remote lifetimes and compare all statistics participants. Keep generated C#, direct managed code, private primitives and original BEAM distinct. Close a signature only after complete source review, differential evidence, regression coverage and documented residual scope.
6. Run the full Windows catalog on the final assemblies and all applicable validation lanes. Track unexecuted platforms, external dependencies and unresolved failures per batch. Preserve prior results in immutable validation folders.

## Resume on this Windows workspace

Use the contracts worktree. Inspect `git status -sb`, the branch tip, [current progress](../PROGRESS.md), [next tasks](../NEXT_STEPS.md) and the latest [changelog](../../CHANGELOG.md) before editing. Paths below are local build inputs. Rebuild after source edits.

```powershell
$sdk = (Resolve-Path artifacts/sdk400/dotnet.exe).Path
$env:Path = "$(Split-Path $sdk);$env:Path"
$oracle = "$env:USERPROFILE/otp-review-1221/oracle"
$reference = "artifacts/otp2921"
git -C $reference rev-parse 'OTP-29.2.1^{commit}'
Get-Content "$oracle/releases/29/OTP_VERSION"
$release = "artifacts/p64b-replay/tests"
& $sdk build tests/Erlang.Tests -c Release -m:1 -p:NuGetAudit=false -o $release
py -3 docs/validation/part-2746/runtime/run.py $sdk "$oracle/bin/escript.exe" $release artifacts/p64b-replay/runtime
py -3 docs/validation/part-2746/runtime/controls.py $sdk $release artifacts/p64b-replay/controls $oracle
py -3 docs/validation/part-2746/profile/measure.py $sdk $release artifacts/p64b-replay/profile
py -3 docs/validation/part-2744/catalog.py $release $sdk artifacts/p64b-replay/regression
& $sdk "$release/Erlang.Tests.dll" --case runtime/process-liveness/interrupted-send-after-down --report artifacts/interrupted.json
```

The sibling clone lacked the pinned tag at startup. A separate ignored shallow clone under `artifacts/otp2921` provides the verified source. The SDK under `artifacts/sdk400` is the pinned 10.0.400 with runtime 10.0.11. No persistent Codex goal API was available. This file and the inventory are the restart record.
