# Part 2309 — Captured receive tails and declared callbacks

Base 6f90d6f9806b3cab46fb77b2b5dd46b49ee36a94. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0c5baedfdd1fd846cec4d42ef0117e1b4b853ee6ca0bb4c4093a3eacef810fa3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 20.389 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 20.207 |
| [Controls](controls/byte-check.json) | 27 | 0 | 0 | 0 | 6.402 |

Direct byte checks confirm 63 of 75 files. No complete file gained or lost. Controls below 350000 disassembly bytes use both loop_rec and make_fun3. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Normalized functions](delta.json) rose from 1418 to 1420 of 1649. ttb_et gained handler/4, init_et/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on receive projection order and closure allocation. [Selected tests](combined-tests.json) passed 21/21. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and a skipped message, two successful spawn paths and a failing match in spawn_wait. Private ttb_et functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
