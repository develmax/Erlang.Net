# Part 2191 — Tagged list folds and nested callbacks

Base 40fe8c6d9e5b7b3fc4a4ce2b262e17db4e8b1d6e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 B65562E471804C01C2D28810304072C5B6B50B639A656D69BCAB03CFBC33BDF6.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2190 parent](initial/baseline/report.json) | 12 | 36 | 0 | 0 | 23.894 |
| [Fresh candidates](package/byte-check.json) | 13 | 35 | 0 | 0 | 26.235 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 43.354 |

The 48 candidates are unchanged. rec_env joins the twelve earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 298 equal and 35 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2190. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 924 to 946 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe calls rec_env for empty, ordinary and recursive environments, deletion, fresh keys and failed lookups. Independent fixtures exercise wrong arities, missing tags, an improper tail, map errors, a non-boolean short-circuit operand, mismatched lists, delayed callback errors and integer retries. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First iteration](initial/a/delta.json) matched 21 of 33 rec_env functions. [Callback and range changes](initial/b/delta.json) reached 30, leaving two map deletions and a global label reference. [Checked removal](initial/c/delta.json) closed both and brought the label into alignment. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 683/683. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
