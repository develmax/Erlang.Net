# Managed OTP contracts

Branch `feature/managed-otp-contracts` targets [OTP 29.2.1](../../reference-baseline.json). Publication is restricted to this branch. Use the Windows oracle and the immutable tag at `6c3c93a67d57d665c2fe204fcf587cb22eaf328f`. Do not change the sibling OTP checkout.

## Current checkpoint

The last confirmed publication at entry was [Part 2743](https://github.com/develmax/Erlang.Net/commit/23118385939f97a637c9309fae7e43f3fb2e9387). Resolve the most recent published checkpoint with `git ls-remote origin refs/heads/feature/managed-otp-contracts` and compare with `git rev-parse HEAD`. A commit cannot contain its own hash.

[Part 2744](../validation/part-2744/README.md) fixed a sender publishing after a receiver had consumed its DOWN. Local sends check logical sender termination under the publication lock. The paired 12 × 128 probe first observed 105 late messages. The expanded run passed 804 pairs per engine with 2,412 DOWN signals each. The earlier Part 2743 replay passed 804 pairs and 1,608 DOWN signals per engine. The permanent PID, name and alias regression passed. All 24 inherited regression cases passed on the rebuilt assemblies. Their broader acceptance criteria remain open.

The rebuilt [Release catalog](../validation/part-2744/full.json) passed all 10,747 cases in three disjoint groups. [Assembly and report hashes](../validation/part-2744/coverage.json) and [5,465 raw source and evidence checks](../validation/part-2744/bindings.json) passed. The [readiness report](../MODULE_READINESS.md) compares the default registry with Part 2649. Reproduce with the [Windows commands](../validation/part-2744/README.md#reproduction).

## Measured starting point

The Windows distribution has 36 library directories, 35 application descriptors and 34 libraries with primary images. 1,321 primary BEAM files match the packaged copies. There are 43,369 non-metadata exports. Direct C# registrations across the observed profiles cover 1,741 signatures in 41 modules across four libraries. Of those modules, 38 have all non-metadata exports registered. All 41 still need standalone acceptance. No entire application or module is certified for standalone execution here. 1,280 modules are BEAM-only at the public boundary and 41,628 MFA lack a direct registration. No primary image is missing. Fourteen native entry points need additional providers in the catalog probe. The exhaustive functional stub count is unknown.

The [default ledger](../mfa-compatibility.json) covers 745 MFA in 22 modules. Its 180 verified entries, 541 pending entries and 24 known differences are separate from executable export counts. Review historical evidence referring to earlier OTP releases. No inherited signature has been promoted.

## Work queue

1. Enforce managed-only execution at construction, preparation, dynamic dispatch, private runtime paths and external loaders. Verify both rejection and successful execution without packaged images. Keep explicit mixed selection.
2. Compare load_nif/2 direct and computed calls, filenames, diagnostics and authorization. Preserve dynamic invocation denial. Continue ABI, upgrade, callback, lifecycle and platform tests.
3. Implement the gen dependency of gen_server, gen_statem and gen_event, then kernel_refc. Verify termination, request aliases, timeouts, registration and cleanup. Cover scheduler_wall_time with explicitly selected erts_internal. Add sets, dict and calendar in dependency order.
4. Implement remaining process_info selectors and account for owned memory, off-heap messages, dictionary and links. Compare all default and explicit projections, then repeat spawn policy, GC, hibernation and crash-report tests. Verify limits during relocation and forced teardown.
5. Use the complete module inventory to drive the next batches. Keep generated C#, direct managed code, private primitives and original BEAM distinct. Close a signature only after complete source partition review, differential evidence, regression coverage and documented residual scope.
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
$release = "artifacts/p62/tests"
& $sdk build tests/Erlang.Tests -c Release -m:1 -p:NuGetAudit=false -o $release
py -3 docs/validation/part-2744/run.py $release $sdk "$oracle/bin/escript.exe"
& $sdk "$release/Erlang.Tests.dll" --case runtime/process-liveness/interrupted-send-after-down --report artifacts/interrupted.json
```

The sibling clone lacked the pinned tag at startup. A separate ignored shallow clone under `artifacts/otp2921` provides the verified source. The SDK under `artifacts/sdk400` is the pinned 10.0.400 with runtime 10.0.11. No persistent Codex goal API was available. This file and the inventory are the restart record.
