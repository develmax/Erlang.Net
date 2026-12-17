# Part 2299 — Tuple dispatch for recursive record visitors

Base 4ce8bcf627826552883799e18326f1d7e457a808. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 27e446f9af1283f3ca7a2e6207e8ca557ab3eb641a4ab841d41caef724ea697c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 20.681 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 22.705 |
| [Controls](controls/byte-check.json) | 22 | 0 | 0 | 0 | 65.573 |

Direct byte checks confirm 57 of 70 files. No complete file gained or lost. Controls contain tuple arity dispatch and a list fold in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1398 to 1400 of 1649. sys_core_alias gained alias_pattern_keys/2, get_pattern_keys/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on recursive tuple dispatch and reconstructed record updates. Automatic inlining changes the small fixture, so its diagnostic run uses ordinary options. Candidate releases retain their build profiles. A [nullable compiler error](initial/failed-compile.log) was fixed by binding the sibling index inside the two-child branch. The first [diagnostic failure](initial/baseline/fx-diagnose.log) due to an existing file was isolated to a new directory. [Selected tests](combined-tests.json) passed 58/58. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, left-to-right recursion, retained children, different tag orders, fallback values and callback results. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
