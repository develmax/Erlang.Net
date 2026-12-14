# Part 2188 — Guarded calls and recursive response fields

Base cc801f80d53af96b53a3a1b69158e8c838d2866a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 56434D2B5467BF738F3DB685DF936A51A5E2FFE8C69E610F44D012F16198A462.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2187 parent](initial/baseline/report.json) | 11 | 37 | 0 | 0 | 24.960 |
| [Fresh candidates](package/byte-check.json) | 12 | 36 | 0 | 0 | 23.205 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 39.283 |

The 48 candidates are unchanged. application joins the eleven earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 297 equal and 36 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2187. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 900 to 916 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe calls get_supervisor and get_application for absent names and checks invalid inputs to get_application, set_env and permit. No applications are started or stopped. Independent fixtures cover aliases, mismatched repeated keys, conditional compensation, invalid modes, cleanup failure, badmatch, case_clause, an open improper generator and a multi-step queue. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[Initial call changes](initial/a/report.json) matched 49 of 53 functions. [Recursive dispatch](initial/b/report.json) reached 52. The [planning change](initial/c/report.json) alone left load1/2 unchanged. Terminal carrier reuse had already replaced tuple reconstruction with an alias. An incomplete replacement left a duplicate pattern and [build d](initial/d-build.log) failed with CS1513. After removing the duplicate, reading the alias in [build e](initial/e/report.json) preserved the selector across the compensating call and removed a redundant reload. The [parent regression](initial/parent-focused.json) captures the earlier frame mismatch. [Selected tests](selected-tests.txt) passed 669/669. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
