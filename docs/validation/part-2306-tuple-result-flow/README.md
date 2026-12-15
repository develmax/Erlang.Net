# Part 2306 — Tuple result proofs and paired case dispatch

Base e65c2d65cdd486f7871f523a4f3c5af096b7a0b4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 90e16fb4e6ac502c8b4553415ddfff56e629af07d5204a811acd97260a6ea94a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 22.555 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 22.537 |
| [Controls](controls/byte-check.json) | 158 | 0 | 0 | 0 | 27.67 |

Direct byte checks confirm 194 of 206 files. No complete file gained or lost. Controls below 230000 disassembly bytes include repeated arity tests, badrecord and badmatch before tail calls or tuple reconstruction from stack projections. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Normalized functions](delta.json) rose from 1411 to 1414 of 1649. ttb_et gained calltrace_filter/2, get_actors/2, get_mfarity/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on pair proofs and shared failure paths. [Selected tests](combined-tests.json) passed 48/48. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and matched pairs, one-sided matches, two misses, passthrough terms, badrecord and a remote badmatch in pair_views. Private ttb_et functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
