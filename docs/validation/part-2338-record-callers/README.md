# Part 2338 — Recursive record arguments and exceptional returns

Base 4e5f8efdad7f547b5bf4374d92b04124e5048085. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 043cd001a25a827fc48580ab97893e97d3b48760c923a850e48acddefc7b901d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2337](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 21.718 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 21.381 |
| [Controls](controls/byte-check.json) | 518 | 0 | 0 | 0 | 287.236 |

558 of 566 whole files agree. No file gains or losses. The controls have local calls and tagged tuple checks in their reference disassembly. One candidate worker and two control workers. No compiled output reused for either measurement. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1476 to 1477 of 1649. The 12 changed functions span application_master, ct_conn_log_h, diameter_capx and erts_code_purger. cpc_request/2 now agrees. See [first mismatches](differences.tsv) and [groups](groups.json).

[Parent failure](initial/parent-focused.json) shows the original redundant checks. [MSB4018](initial/failed-compile.log) occurred in GenerateDepsFile in an empty output directory. Restored [unchanged dependencies](dependencies.json) and resumed the compiler build. The [first test run](initial/initial/focused-single.json) expected two checks in a private cycle. The [pinned listing](native/cycle/safe/beam_transitive_record_checks.S) retains only the public check. The [changed tag](native/cycle/unsafe/beam_transitive_record_checks.S) requires both checks. The updated test also exercises both rejection paths in the managed runtime. Only [the affected test](repaired.json) was rerun. The [selected tests](combined-tests.json) passed 169/169 across these runs. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover recursive arguments, successful and caught returns, a changed tag and an escaping function. [Cycle results](native/cycle/results.json) include the rejecting function identity. [Module loading and export calls](native/smoke.json) agree for the four release modules. This does not cover every release function's behavior. Final regression and uncached acceptance remain pending.
