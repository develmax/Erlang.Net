# Part 2198 — Selected calls and captured fields

Base f17048a9ba99b53ca0f76fd22ecaf6d06bdd0311. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 25ACA6581A05B53331ADA1F105A0E33DC477F8ED60DEAA01AE07377DB39101C3.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2197 parent](initial/baseline/report.json) | 19 | 29 | 0 | 0 | 24.579 |
| [Fresh candidates](package/byte-check.json) | 20 | 28 | 0 | 0 | 24.498 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 42.474 |

The 48 candidates are unchanged. dbg_wx_break_win joins the nineteen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 305 equal and 28 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2197. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 1067 to 1077 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe covers a rejected selector and the fallback event without opening a window. Synthetic fixtures exercise alternate branch lifetimes, invalid tags, malformed lists, callback exceptions and strict numeric equality. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First build](initial/a/delta.json) matched 17/17 from 7/17. Preserved the initial fixture parser failure (reserved keyword), the auto-import warning, and the diagnostic build failure (missing runtime in the separate output folder). Corrected fixture identifiers and used the diagnostic assembly with its runtime dependencies to check path selection. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 755/755. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
