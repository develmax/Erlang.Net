# Part 2193 — Protected receives and record filters

Base 1db20d474950a5acce027ec045c515ff88bf76fc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 822F1FDE6856646DB6985AC87A4D7B0DF2E57A620EA37CDC21AEA06716BCD221.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2192 parent](initial/baseline/report.json) | 14 | 34 | 0 | 0 | 27.224 |
| [Fresh candidates](package/byte-check.json) | 15 | 33 | 0 | 0 | 32.348 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 48.507 |

The 48 candidates are unchanged. ssh_system_sup joins the fourteen earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The controls also include 150 other files from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 300 equal and 33 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2192. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 971 to 987 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe checks debugging flags, invalid argument rejection and absent supervisor paths. No sockets are opened. Independent fixtures exercise reply selection with an older message, timeout cleanup, exception propagation, optional results, list rejection and short-circuit record filters. Every pair produced identical output. The instruction layouts of independent fixtures still differ in some functions.

[First iteration](initial/a/delta.json) matched 27 of 30 ssh_system_sup functions. A redundant line remained on the safe make_ref call. [Build b](initial/b-build.log) failed with CS1955 because a jump opcode was used as a method. [The corrected emitter](initial/c/delta.json) uses the ordinary opcode writer and handles filtered comprehensions. It reached 29/30 because tuple read scheduling moved a live sibling past a nested test. The final frame-entry lifetime annotation preserves that value before the check. The [parent regression](initial/parent-focused.json) uses the new test with the prior compiler. [Selected tests](selected-tests.txt) passed 599/599. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
