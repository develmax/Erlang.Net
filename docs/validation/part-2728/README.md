# Part 2728 - Windows full regression

Release build of 562e94618 with .NET runtime 10.0.11 and existing OTP 29.2.1 provider metadata. The test runner listed 10,746 distinct cases. Each lane ran in a separate invocation, sequentially, using the same output directory. The join checked ordered lane membership, disjoint names, complete coverage and unchanged DLL hashes. The full run took about 46 minutes.

| Lane | Passed | Failed |
| --- | ---: | ---: |
| Platform | 7,729 | 132 |
| Terms | 1,688 | 8 |
| Tooling | 1,182 | 7 |
| Total | 10,599 | 147 |

[Coverage and post-fix checks](coverage.json) record the raw report hashes and assembly digests. [Results](results.jsonl) contain block, name, status and elapsed milliseconds in catalog order. [Original failures](failures.json) retain the errors with the local repository prefix removed. Local raw reports remain under artifacts/p31.

## Collection selection

The original library390 refusal test treated orddict as BEAM-only. The runtime already registers its managed implementation on explicit selection. The updated test checks that selection on an isolated runtime, preserves the four BEAM-only refusals and still rejects an original orddict image with an unselected lists dependency. A separate Release rebuild passed all 11 library390 and orddict cases. These passes do not replace rows in the original full report.

## Follow-up verification

The [Windows port rerun](ports-rerun.json) passed all 146 unique tests. The executed names match ports.txt and exactly equal the original failures outside the orddict retest. All 147 original failures now have passing follow-up results. This accounts for all 10,746 tests across runs. A single uninterrupted post-fix run remains unverified.

## Original port environment

The [146 port cases](ports.txt) exercise real port operations, including halt and profiling paths. A standalone .NET 10.0.11 probe successfully launched a process with redirected standard streams. Using the native Windows port flags, CreateNamedPipeW succeeded and CreateFileW on its write end failed with error 5 (access denied). WindowsPortChildProcess maps this setup failure to einval. The separate Windows run confirmed all affected cases.

From PowerShell in the checkout on a machine allowing local named pipes, run the following command. The defaults use the local pinned host and post-fix build. Supply -DotNet and -Tests for a different checkout with the same runtime, Release harness and Debug port probes.

    ./docs/validation/part-2728/retry-ports.ps1

ListOnly verified exact selection of 146 cases on the rebuilt harness. Each invocation writes a fresh report under artifacts. A clean full gate remains pending. No compatibility classifications changed.
