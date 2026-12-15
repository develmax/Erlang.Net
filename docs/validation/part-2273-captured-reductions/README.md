# Part 2273 — Captured reductions and mirrored head comparisons

Base a3066f0ac77c6ac2ea00bff434f4e54afacea39f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f7478c974e7b095d5aaa72199c2d88cd3dc685038c569d5fc83e1ebdcb8f6f69. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 32 | 16 | 0 | 0 | 26.582 |
| [Candidates](package/byte-check.json) | 32 | 16 | 0 | 0 | 28.362 |
| [Controls](controls/byte-check.json) | 378 | 0 | 0 | 0 | 66.798 |

Direct byte checks confirm 410 of 426 files. No complete file gained or lost. Controls contain make_fun3 or both is_ne_exact and is_nonempty_list in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1341 to 1345 of 1649. diameter_dist gained '-hash/2-fun-0-'/4, choose/3, hash/2, hash/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on the reduction frame and short-circuit join. The [first build](initial/first/package/delta.json) gained three functions and retained 378 controls but [failed the callback slot test](initial/first/focused-0.log). [Changing planner priority](initial/second/package/delta.json) left identical output and the [same failure](initial/second/focused-0.log). Isolated tracing found correct initial slots renumbered in ShareReturnBlocks. Preserve computed SSA copy order when all formal parameters cross a call and a captured value goes directly into the first tuple. A [renamed fixture](initial/trace/rename/keyed_reduce.S) confirms parameter spelling does not change this order. The trace-only build lacked Erlang.Runtime.dll at GenerateDepsFile. The diagnostic used the intermediate assembly with local dependencies. All measurements below use a clean compiler without tracing. [Selected tests](combined-tests.json) passed 202/202. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise empty, singleton and larger lists, 120 keys, missing service fallback, short circuit, taken failure and successful list lookup. The fixture uses a different literal range. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
