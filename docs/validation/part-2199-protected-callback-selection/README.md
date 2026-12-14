# Part 2199 — Protected callback selection and nested record checks

Base edc1ba1bd97a2619cd77616f4d0441b9a1830600. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 B728685BEA32CE70C2D2BE708000BD7ABED2207B5DFF4614A94F246D7FFA3B22.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2198 parent](initial/baseline/report.json) | 20 | 28 | 0 | 0 | 24.498 |
| [Fresh candidates](package/byte-check.json) | 21 | 27 | 0 | 0 | 24.415 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 42.772 |

The 48 candidates are unchanged. ssh_fsm_userauth_server joins the twenty earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 306 equal and 27 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2198. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 1077 to 1084 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe covers callback mode and code change without starting a network service. Synthetic fixtures exercise protected calls, invalid nested records, missing map keys, exact member comparisons and ordered updates. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

An [initial build error](initial/a-build.log) used an operand-taking writer for return. [The first candidate](initial/b/delta.json) matched 12/13. Handling a protected explicit fun_info call and retaining the outer test on uncertain inputs completed the [last function](initial/c/delta.json). The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 726/726. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
