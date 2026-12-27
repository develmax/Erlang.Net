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
