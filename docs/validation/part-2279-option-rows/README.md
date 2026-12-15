# Part 2279 — Pair command selection and constant lookup guards

Base 2f3d0fe2acd17d3becd761115622ba35fbb1cb88. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9298c2f07dcb847296d772ca695403c9aa7e36ec76e28164fa73ca5e247de1ef. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 24.922 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 23.085 |
| [Controls](controls/byte-check.json) | 315 | 0 | 0 | 0 | 44.655 |

Direct byte checks confirm 348 of 363 files. No complete file gained or lost. Controls contain update_record or bif get in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1355 to 1357 of 1649. ct_gen_conn gained log/2, opt/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on redundant frames and tests. A repeated variable in a command clause retains the equality test. [Selected tests](combined-tests.json) passed 102/102. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise all five option fields, repeated keys, unknown options, badrecord, silent logging, apply argument order and termination. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
