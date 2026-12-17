# Part 2308 — Identifier guards and projected record pairs

Base 2324d152d36163891f3ed397ea1c5f62b018be90. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 81f8efe31ab5a5142f01cab0418f11abb28c3966ee84d05b8b74dcc4cfad594a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 21.668 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 20.389 |
| [Controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 10.238 |

Direct byte checks confirm 68 of 80 files. No complete file gained or lost. Controls below 290000 disassembly bytes include port checks, pid tests with node calls or list construction with record updates and tuple tests. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Normalized functions](delta.json) rose from 1416 to 1418 of 1649. ttb_et gained get_proc/1, processes/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on duplicate tuple matching and retained record fields. [CS0103](initial/failed-compile.log) exposed missing fallback terms when extracting the shared choice plan. The plan now carries both terms. [Selected tests](combined-tests.json) passed 28/28. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and pid, tuple and passthrough cases, a bad input and two ordered record field conversions in selected_views. Private ttb_et functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
