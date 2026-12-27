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
