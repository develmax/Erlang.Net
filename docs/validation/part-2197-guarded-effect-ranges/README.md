# Part 2197 — Guarded effects and quotient ranges

Base 6a147f61cc3faf7447de0c3ba40bf7ebde90be3e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 4BEA2715C88A1FE629AA02419694A8984C97B6E77B30271963F022F3062B10E9.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2196 parent](initial/baseline/report.json) | 18 | 30 | 0 | 0 | 26.160 |
| [Fresh candidates](package/byte-check.json) | 19 | 29 | 0 | 0 | 24.579 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 41.005 |

The 48 candidates are unchanged. group_history joins the eighteen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 304 equal and 29 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2196. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 1051 to 1067 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe sets disabled shell history in a fresh VM before loading history or adding lines. No history file was written. Synthetic examples exercise arithmetic boundaries and failure, duplicate suppression, exact tuple matching, malformed producer responses, retry, provider exceptions, and unmatched error classes. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First build](initial/a/delta.json) matched 36/39. The remaining paths included dynamic provider calls and an apply argument list ending in another explicit list. [Second build](initial/b/delta.json) handles both forms. The corrected build matched all 39 functions. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 754/754. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
