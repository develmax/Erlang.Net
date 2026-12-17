# Part 2280 — Fresh monitor replies

Base aa5dec7aefdd47c2f4c425358e16e8cc0947858d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d019f805cdad2207e4d4b0a9e4fbbeb1e2c79491e756b8839cad4dd8346bd635. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 23.085 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 25.607 |
| [Controls](controls/byte-check.json) | 342 | 0 | 0 | 0 | 59.122 |

Direct byte checks confirm 375 of 390 files. No complete file gained or lost. Controls contain loop_rec or make_fun3 in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1357 to 1358 of 1649. ct_gen_conn gained call/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on missing receive markers. An extra accepting clause must exclude a marker on the entry edge. [Selected tests](combined-tests.json) passed 57/57. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise infinite and finite synchronous requests, a captured closure, a stale DOWN message, logging and options. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
