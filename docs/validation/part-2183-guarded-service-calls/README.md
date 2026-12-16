# Part 2183 — Guarded lookups and interrupted monitor copies

Base b9ba45132cc109321e3c12c1b54f84db722b927c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 and .NET 10.0.11 on 2026-12-14. Compiler SHA-256 22A6ED9F2CEF7CECEBF9540BC3FA7438C90E6783282C4FFB414D6EE04B958D2A.

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2182 parent](initial/baseline/report.json) | 8 | 40 | 0 | 0 | 27.216 |
| [Fresh candidates](package/byte-check.json) | 9 | 39 | 0 | 0 | 24.827 |
| [Fresh controls](controls/byte-check.json) | 285 | 0 | 0 | 0 | 42.061 |

The 48 candidates are unchanged. httpd joins the eight earlier matches with no losses. All 285 controls remain byte-identical, including the first 12, original 48, subsequent 72 and three controls. prim_eval uses the assembly input. The additional 150 controls come from erts, kernel, common_test, stdlib, compiler, ssl and inets. Total 294 equal and 39 different on 333 distinct paths. 1,033 paths are outside this run, including 517 previously matching controls. The [earlier census](../part-2161-guarded-scans/census/README.md) used a different compiler.

One candidate worker and two control workers used separate output paths without compilation reuse. The parent observations are from Part 2182. Independent reads checked whole bytes, lengths and hashes for every candidate and control. The [normalized function count](delta.json) rose from 838 to 853 of 1649, 0 lost. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) and [groups](groups.json) include extra definitions.

[Windows ERTS](native/results.json) loaded and exercised both images for five pairs in separate single-scheduler VMs. The release probe checks function_clause on invalid info and stop_service arguments, without starting a server. Four independent fixtures exercise proper and improper lists, repeated bindings, key comparisons, badmatch, throw, exit, exception cleanup, deferred constructors and selective receive including an unrelated DOWN. All exit codes and output bytes agree. Some fixture instruction layouts still differ. See [diagnostics](initial/package/).

[First iteration](initial/a/report.json) matched 31/33 normalized functions. [Projected pair lists](initial/b/report.json) brought this to 32/33. The monitor branch still exchanged registers in a swap instruction. Compare the [pre-block moves](initial/monitor-codegen.txt) with [block output](initial/monitor-block.txt). OTP checks adjacency before sorting loads. Keeping the intervening load at the code generation stage instead of moving it early restored [33/33 and whole-file equality](initial/c/report.json). The optional +S listing argument was rejected as a bad term. The separate +dcg and +dblk invocations produced the two requested stage traces. The [parent regression](initial/parent-focused.json) checks protected argument frame size. [Selected tests](selected-tests.txt) passed 764/764. Source layout, admission, source-plan checks and [readiness](readiness-result.json) passed. Workflow changes are checksum-only. Part 2129 remains the full regression baseline. The final connected regression and fresh 1,366-path acceptance are pending.
