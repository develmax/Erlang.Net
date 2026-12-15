# Part 2274 — Shared fixed list prefixes and tuple-directed tail calls

Base 196f88e3257a751e942ec3bce1e4ccc74d762ff6. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f19f2d7a2167e8dbcc35e98e669d1d20fb43ceefab3fde23c406530f11fc0c72. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 32 | 16 | 0 | 0 | 28.362 |
| [Candidates](package/byte-check.json) | 32 | 16 | 0 | 0 | 26.146 |
| [Controls](controls/byte-check.json) | 64 | 0 | 0 | 0 | 17.873 |

Direct byte checks confirm 96 of 112 files. No complete file gained or lost. Controls contain apply/3 or both get_map_elements and is_nonempty_list in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1345 to 1347 of 1649. diameter_dist gained dispatch/3, node_of_session_id/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on the shared list traversal and frame-free callback. [First pass](initial/first/package/delta.json) missed the tail type on the private edge. Refine a case selector to [] after an empty match, excluding non-list alternatives only after a successful cons test. [Selected tests](combined-tests.json) passed 282/282. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise the 120 key hash probe, routing with discard and explicit callback, callback arguments in an undef stack, improper and empty lists, map misses and membership success or failure. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
