# Validating the updated manifests

## Parent failures

The integration parent is `e401c60b11f43d1ed8fa7118d5b95e1f017ea0ef` in [PR 175](https://github.com/develmax/Erlang.Net/pull/175). The [Windows artifact list](windows-lanes.json) covers 11 jobs. Each downloaded artifact matched the recorded SHA-256 and contained the same 39 failures. The [first failure record](ci-initial.json) is retained. A [clean Windows checkout](windows.json) reproduced all 39 before the correction. Git had converted two historical LF files to CRLF. The [attributes](../../.gitattributes) preserve those exact bytes. The original hashes, historical reports and verifier are unchanged. The repeat checkout passed the raw binding check.

The [style job](https://github.com/develmax/Erlang.Net/actions/runs/52111492208/job/161135319113) completed compilation and reported 41 layout violations. The SDK formatter corrected spacing in the affected files. The [descriptor poll job](https://github.com/develmax/Erlang.Net/actions/runs/52111492068/job/161135319106) failed at the raw plan pin. The previously admitted source at `106064be8b24d90e651bd15582630f79f43384d7` was used to check the displaced inputs. The candidate [descriptor plan](../../../../tools/Validation/Erlang.DescriptorPollVmValidation/source-plan.json) and its [admission](../../../../.github/validation/descriptor-poll-admission.json) now describe the production tree that contains the runtime fixes.

## Checks for this revision

[Net changes](net-bindings.json) compare parent and candidate directly. Repeated work on the same approval contributes once per occurrence in the final comparison. Counts include nested references to another plan. Digest and length changes can apply to the same input. The deleted ProcessSpawnRequestEntry declaration had no callers. Only its four actual plan memberships were removed. Added dependencies include partial type implementations, related runtime owners and library registration. Updating a source digest cannot change a compatibility status.

Run the passive checks from the repository root. The checks inspect files and manifests without loading the native pending-image fixture.

```powershell
$ErrorActionPreference = "Stop"
$PSNativeCommandUseErrorActionPreference = $true
py -3 -B docs/validation/merge-pr-175/admission.py artifacts/part-2747-admission
$head = git rev-parse HEAD
$admission = Get-Content .github/validation/descriptor-poll-admission.json -Raw | ConvertFrom-Json
$env:GITHUB_EVENT_NAME = "workflow_dispatch"
$env:GITHUB_SHA = $head
py -3 -B tools/Validation/Erlang.DescriptorPollVmValidation/verify-ci.py --expected-head $head --expected-src-tree $admission.ProductionSourceTree --plan-sha256 $admission.RawSourcePlanSha256
```

Run the second check against a clean Git checkout of this commit using the checkout scope in the descriptor poll workflow. It reads the committed tree. The [local census](census.json) also bound the staged input list to real file contents before commit. The [raw bindings](bindings.json), [nested plans](plans.json) and [resource audit](resource.json) cover different scopes. These checks assess source identity. Guest behavior needs the separate [runtime comparisons](../INTEGRATION.md).

The remote jobs on the parent and the local checks on the candidate are distinct. Check the current PR head and individual workflow results before integration.

## Async plan caller

The Windows [catalog job](https://github.com/develmax/Erlang.Net/actions/runs/52138606429/job/161221981515) reached the CI policy checks on `b8f9b0f0`. The positive integrated dependency test raised `PowerShell async source-plan pin differs`. That earlier failure also masked the expected ENV709 rejection. The [caller](../../../../tools/validate-async-microstates.ps1) still supplied the digest from the main snapshot at `3f59e389`. The [current plan](../../../../tools/Validation/Erlang.AsyncMicrostateValidation/source-plan.json) had different bytes.

| Snapshot | SHA-256 of the raw plan |
| --- | --- |
| Main at integration | `429820CF7ED028A9FD05781BDE69B5AF234A15C7E85DE3C27A1509A0C3D6F19B` |
| Feature branch | `357D8478F4FEE91A1F75EB8AF5EF07AB749F5DF26BDB607782C0DA7377D90FB4` |

Checked all 100 entries, including lengths and each declared raw or LF-normalized digest, before changing the single literal. The guard continues to reject a stale or missing value. Use a clean checkout with the original directory structure.

```powershell
py -3 -B -m unittest discover -s tools/Validation/Erlang.CiReuse -p 'test_*.py' -v
```

The isolated reproduction had one failure and one error among 26 cases. After updating the caller, all 26 passed. The local harness ran the source-binding cases first because environment restoration by another test can drop empty Git configuration values from a Windows child process. An initial sparse checkout also omitted historical files under `docs/validation/native-gc825`. The full input set was present for the successful validation. This passive check did not launch the async observer or a native fixture. Remote workflow conclusions remain separate.

## Monitor input after the caller update

The [catalog run on 8c839b16](https://github.com/develmax/Erlang.Net/actions/runs/52140087140/job/161226921979) passed the async caller check. The independent source check found a stale script digest in the monitor input. The downloaded validation-catalog archive matched GitHub's SHA-256 `17b195ea661b6bbac57f355964c8ea684c4a2ee261c41975c3079a06c883c7c6`. Its source-plan566 report identified one failed plan out of thirteen. The earlier source checks on the developer machine preceded the caller edit.

The [new snapshot](monitor-caller-source.json) records its [predecessor](../monitor-current-source.json) and preserves its ordered set of 538 paths. Only `tools/validate-async-microstates.ps1` changed bytes. Its old SHA-256 matched the parent of the caller edit. The new digest is `3656456460ADFD30F3847CF82FAAE77D404AAF93FD3F6DBBD22D43601646F977`. The monitor input points to the new file. The owned-guest, pending-varargs and reallocation consumers and two workflow pins follow the new hashes and lengths. Checkout attributes preserve the raw JSON on Windows.

Reproduce in a fresh checkout with all historical evidence present. From the repository root run

```powershell
py -3 -B docs/validation/merge-pr-175/admission.py artifacts/monitor-caller
```

An intermediate local run with only the monitor entry updated correctly rejected both dependent inputs. After updating the chain, all 13 plans, 5,465 raw evidence bindings and 5,003 resource dependencies passed on Windows. These checks do not build or execute a native fixture. The production source tree, validation rules and compatibility ledger are unchanged.

## Publish, trace and counter checks on the integrated branch

On 2026-12-27 the Windows [library job](https://github.com/develmax/Erlang.Net/actions/runs/52142302435/job/161233847257) rejected the new Managed `sets` choice. The packaging check now verifies its actual selection, keeps a negative case for the original-only `qlc` module and still requests the unmodified BEAM images for the default collection startup. The missing image, undeclared dependencies and invalid backend cases remain.

The [platform job](https://github.com/develmax/Erlang.Net/actions/runs/52142302435/job/161233847231) ran the Debug build and failed the magic-reference snapshots and shared counter header case. In [OTP 29.2.1](https://github.com/erlang/otp/blob/OTP-29.2.1/erts/emulator/beam/erl_bif_counters.c) the `CountersRef` structure adds `UWord ulen` under `DEBUG`. The instrumentation in Erlang.Net has the same extra word. The independent counter prefix test fixes the first cell offset at 64 or 72 bytes and the original binary payload starts at byte 32. With two schedulers and a base copy, seven cells require three cache lines. The saved five-stage OTP tuple still has to match the release expectation of 224 bytes exactly, including the reference counts and empty endpoints. The check compares all five actual snapshots against 224 bytes in Release and 232 in Debug. For 131,072 counters the per-reference pressure is 393,220 words in Release and 393,221 in Debug. Both shared references, the alias, heap cutoff and final retirement checks remain.

The [Linux GC observation job](https://github.com/develmax/Erlang.Net/actions/runs/52142302526/job/161233847232) completed 25 of 28 modes on `4d0943c4`. The three stale reflective calls reached the old receive signature or a removed frame method. The checks now pass the current mailbox reset revision and use the heap import operation with the real source frame and `reuseExport` set to its default `false`. These changes keep the memory and trace assertions. The native GC input manifest, three dependent source plans and three workflow digests follow the new test sources. No runtime or provider code changed.

On Windows with SDK 10.0.400 and runtime 10.0.11, all three GC modes passed in Release. Both ordinary and privately owned captures of the 164-row append observer matched the local OTP 29.2.1 run in normal and deterministic encoding. All four files have 63,467 bytes and SHA-256 `3B92D7EE8A3ADB4D88ED1EBCE1AF01F0D69AD4EACFAA63EE5EB85164FBF9E0A3`. The Debug packaging run passed 242 assertions and 20 focused process and counter cases passed. All 13 source plans, 5,465 evidence rows and 5,003 resources matched. These Windows measurements leave the independent Linux rerun to CI.

From the repository root with the pinned SDK and runtime installed, use a new output directory.

```powershell
$env:DOTNET_PROCESSOR_COUNT = '2'
$env:DOTNET_DefaultStackSize = '2000000'
$work = Join-Path $pwd 'artifacts/part2747-observers'
New-Item -ItemType Directory -Path $work -ErrorAction Stop | Out-Null
dotnet run --project tests/Erlang.Otp.Library.Tests -c Debug
dotnet run --project tests/Erlang.Tests -c Debug -- --case runtime/counters591/cacheline-grouping-and-base-physical-cells --case runtime/counters596/real-process-headers-share-live-prefix --case runtime/process-info/magic-reference-lifetime --report "$work/debug.json"
dotnet build tests/Runtime/Erlang.NativeGc.Observations -c Release -o "$work/out"
$env:ERLANG_APPEND206_OUTCOME_PREFIX = "$work/append"
foreach ($mode in @('tokenLiteral814','sourceLiteral819','controlRoots826')) {
    dotnet exec --fx-version 10.0.11 "$work/out/Erlang.Tests.dll" $mode
    if ($LASTEXITCODE) { throw $mode }
}
py -3 -B docs/validation/merge-pr-175/admission.py "$work/admission"
```

The original comes from [native_append206_observer.erl](../../../../tests/Runtime/Erlang.NativeGc.Observations/Resources/NativeAppend206/native_append206_observer.erl) and the [collector](../../../../tools/Runtime/Erlang.NativeGc825Observations/collect.py) defines its exact compilation, monitored worker and external term options.
