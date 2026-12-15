# Part 2275 — Deferred list products and checked call results

Base 7c5110094b459919d6b6e124f705d85896826662. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 34112a099a00df60b8a00c8ac310f93c08ea3e0460cbef04818eaa99a466762c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 32 | 16 | 0 | 0 | 26.146 |
| [Candidates](package/byte-check.json) | 32 | 16 | 0 | 0 | 22.71 |
| [Controls](controls/byte-check.json) | 162 | 0 | 0 | 0 | 32.716 |

Direct byte checks confirm 194 of 210 files. No complete file gained or lost. Controls contain bad_generator, both badmatch and is_ne_exact, or a nullary external Erlang call with put_list in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1347 to 1349 of 1649. diameter_dist gained '-init/1-lc$^0/1-0-'/1, init/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates. application_master:start_it/2 also changed but remains different.

[Parent failure](initial/parent-focused.json) on delayed construction and checked result lifetime. The [initial pass](initial/first/package/delta.json) gained both functions but placed a line before nodes/0 instead of the local mapper in the fixture. [Early scheduling](initial/second/focused-0.log) failed to restore the correct location until the stack trim was visible. Carry the inherited line over nonthrowing list construction and frame cleanup. Require a literal comparison before removing the temporary. [Selected tests](combined-tests.json) passed 244/244. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise node table creation and initial state in a fresh VM, a 120-key hash probe, routing, empty and proper lists, improper tails and conversion failure before a second error. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
