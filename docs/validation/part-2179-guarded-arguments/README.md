# Part 2179 — Guarded arguments and callback continuations

Base f997f36b527b432db7ff44f44f3dd00312c73030. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 105A94541F8E3F0778A7AC40A47E372D65618A4CF6C22848763F2D8C3C543D36.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2178 parent](initial/baseline/report.json) | 4 | 44 | 0 | 0 | 34.910 |
| [Fresh candidates](package/byte-check.json) | 5 | 43 | 0 | 0 | 50.911 |
| [Fresh controls](controls/byte-check.json) | 257 | 0 | 0 | 0 | 40.355 |

The 48 candidates are unchanged. snmp_ex2_manager joins the four earlier matches with no losses. All 257 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The additional 122 controls come from snmp, kernel, eunit, ssh, common_test and stdlib. Total 262 equal and 43 different on 305 distinct paths. 1,061 paths are outside this run, including 545 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2178. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 774 to 792 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe checks state projection, five local callback messages and failure on invalid arguments. No live network is required. Four independent fixtures exercise register cycles, self/0 in list operands, rejected guards, alternate projections, mixed constant callers, failing append, caught effects, option reads, malformed tuples, tag and arity failures, record updates and a shared list continuation. All exit codes and output bytes agree. Fixture instruction comparisons are diagnostic only. 43/45 bodies agree after source path normalization. Two differences remain in independent fixtures, the map key type in manager_groups:pick/3 and the intermediate cons destination in column_replies:list_effect/2. Malformed input, return value and effect checks are bounded.

The [initial test build](initial/) reported CS0102 and CS0111 because the new test reused an older helper name. The renamed helper keeps the assertions and both calls. The [parent regression](initial/parent-focused.json) exposed the missing argument swap. [First iteration](initial/a/report.json) matched 36/36 functions and all bytes. [Selected tests](selected-tests.txt) passed 651/651. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
