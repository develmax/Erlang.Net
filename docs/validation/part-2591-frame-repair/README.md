# Part 2591 — Recover the ten Windows compiler regressions in PR 150

This checkpoint combines the published branch at 65ed83f289993d3f8094d8a3c6ebb4b4640799f8 with main at f53eadd0b6e86699a92281d712192473b9f74842, including the selected transform host and scanner from PR 151. [Input identities](inputs.json) identify the Git tree before adding the reports and readiness documents. The [validated delivery inputs](production.json) preserve the parents' [workflow line endings](workflows.json) and the same canonical plan hashes. The [output identities](results.json) bind each test to its actual assembly. The reference is Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

## Failure and repair

The [original Windows job](https://github.com/develmax/Erlang.Net/actions/runs/50057546186/job/154319570781) passed 7,835 of 7,845 cases on the published head. Its dependent summary failed as well. Native GC825 succeeded. [The failure lines and stacks](before-main/pr150-original.log) identify ten exact tests, all reproduced in the [local baseline](before-main/pr150-baseline/report.json). The [first repair](before-main/pr150-candidatepr1/report.json) left one failure in the optional prefix join. The [ordering correction](before-main/pr150-order6/report.json) fixed that remaining case.

1. In the late Y-slot scan, retain the cons through both definitions of a fused get_list. OTP orders the projection bound to a Y register first. The second projection still needs its source. Single get_hd, get_tl and tuple projections retain last-use handling.
2. Respect the final X0 reload across init_yregs. Coalescing the reload into an earlier definition would undo move scheduling and change which live value survives the kill.
3. Preserve the heap boundary during call-result forwarding and trimming. Coalesce adjacent reservations through non-allocating projections after scheduling their registers. Continue to stop at calls, collecting instructions and unproved control-flow boundaries.

See [source locations](pinned-locations.txt). The three direct emitter edits use existing value, register and heap analysis. Neither the test assertions nor their deadlines changed. The separate local translation of the OTP release passes is outside this PR update.

## Integration scope

The 14 conflicts in the [input inventory](conflict-sha.json) affected seven documentation files, four nested manifests and three workflow digests. Keep both histories, retain all dependency paths from both parents, and recompute [only affected hash and size fields](source-bindings.json) in dependency order. The scanner and transform host are taken from main. No workflow logic, dispatch, public ABI or registered MFA changed.

The [13 admission checks](source-admission.json), [6,894 resource dependencies](resource.json), [5,400 current MFA source references](mfa.json) and [layout check](layout.log) over [27 C# files](style-inputs.json) passed. These input checks make no native execution claim.

## Local execution

After integrating main, 11/11 targeted tests passed in 13.100 seconds, including all ten original failures and the selected parse transform. The standard boot child passed 32 file-service comparisons in 43.301 seconds.

Build Erlang.Compiler, Erlang.Tests and Erlang.BeamCorpus with SDK 10.0.400 in Release using -m:1, --no-restore and --no-dependencies after building dependencies. Run dotnet exec --fx-version 10.0.11 Erlang.Tests.dll --report report.json with one --case for each entry in [urgent.txt](urgent.txt). The [test report](priority/report.json) records the exact selection. Use ERLANG_TEST_COMMENT_SCAN_STANDARD_BOOT=1 and --standard79-412-child with an isolated output directory and the official installation admission. [Boot result](boot/result/comment-scan-passed.txt).

The [52 other controls](controls.txt) and [78 distinct Windows paths](release.txt) are recorded for subsequent execution. The full comparison of the separate local pass implementation before integration is excluded from this checkpoint. No claim of full release parity or full project validation is made here.

## Resource and timing evidence

The [earlier 63-case run](before-main/pr150-combined6/report.json) on a separate pre-merge build passed all ten original cases but timed out on whole-module-matches-otp while three concurrent corpus workers were active. The [same case alone](before-main/whole-alone6/report.json) passed on the same binary without a timeout change. The [earlier full driver](diagnostics/earlier-started.json) stopped during compilation without a receipt. Windows recorded virtual memory pressure at 18:20:21 local time on December 17. The [truncated output](diagnostics/earlier-incomplete.log.gz) is retained separately.

The first integrated Release build hit [Roslyn OutOfMemoryException](diagnostics/build.log.gz) with a 1,664 MiB managed heap budget. Keep its [receipt](diagnostics/receipt.json). The bounded retry uses restored dependencies, a separate compiler invocation and a 2,432 MiB heap budget for the build. Omit the compiler PDB in this focused build. The isolated test build then compiled the suite but failed to copy four absent Release tools ([MSB3030](diagnostics/tests-first.log)). Build the [four required projects](required-tools.json) in dependency order, including Differential before [HaltProbe](diagnostics/halt-probe-first.log), before linking the tests again. Preserve all source and test inputs. [Original report hashes](diagnostics/original-digests.json) allow local logs to be identified after replacing workstation path prefixes in the public copies.

[Readiness by module](readiness.json) compares the immutable [Part 2129 report](../part-2129-connected-windows-gate/regression/full-managed.json) against itself for this checkpoint. Its 10,718 passes are historical. All 21 modules retain the same 733 registered MFAs, with 180 verified, 514 needing verification and 39 known differences.
