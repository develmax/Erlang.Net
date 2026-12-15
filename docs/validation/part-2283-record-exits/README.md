# Part 2283 — Record projections across dynamic callback exits

Base d4e70d54a3577cce80a8958e6cac372ae94d413e. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 afea4132670fa66738cd4754eaf1dd0d88ed6534f7a4e2a213415197fe74a6bb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 24.758 |
| [Candidates](package/byte-check.json) | 33 | 15 | 0 | 0 | 26.83 |
| [Controls](controls/byte-check.json) | 27 | 0 | 0 | 0 | 13.341 |

Direct byte checks confirm 60 of 75 files. No complete file gained or lost. Controls contain apply_last or both is_tagged_tuple and apply in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850 separately.

[Normalized functions](delta.json) rose from 1365 to 1367 of 1649. ct_gen_conn gained reconnect/1, terminate/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on redundant frame and field moves. Exporting the private receiver must retain the shape test. [Selected tests](combined-tests.json) passed 151/151. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise record projection, effect order, function_clause, undef, callbacks, missing processes and timeouts. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
