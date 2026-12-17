# Part 2286 — State dispatch across projections and callback failures

Base c6c074664a4f4103d617a9f6c2d8fe88e9ed3c56. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 3cfccae03c1153a88aa673bcf169bd5020bba6e70ea86c3782a8d0f84991f265. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 33 | 15 | 0 | 0 | 25.347 |
| [Candidates](package/byte-check.json) | 34 | 14 | 0 | 0 | 26.201 |
| [Controls](controls/byte-check.json) | 329 | 0 | 0 | 0 | 53.804 |
| [Other controls](remaining/byte-check.json) | 473 | 0 | 0 | 0 | 256.213 |

Direct byte checks confirm **836 of 850 files**. One gain, ct_gen_conn.beam, 16244 bytes, SHA-256 2b5f96648f63c766ebc9106112f072c81e01f7a94bd3fa9a9570f165d97d60c7. No loss against the parent candidates or the 802 controls. The first controls contain apply or update_record in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled every selected path. The same compiler covered all three disjoint sets. [Part 2278](../part-2278-tagged-effects/README.md) measured 835/850. This run excludes 516 other release files.

[Normalized functions](delta.json) rose from 1369 to 1371 of 1649. ct_gen_conn gained handle_call/3, handle_info/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on frame placement and reply edges. [First attempt](initial/first/package/delta.json) reached 37/38. Late scheduling moved a checked projection across the next shape test. Eleven Code bytes differed, along with derived FunT and Attr values. Preserve the frame-entry projection and check its order permanently. A guarded scalar row must keep its PID check. [Selected tests](combined-tests.json) passed 133/133. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise scalar and nested requests, callback updates, process signals, successful and failed renewal, badmatch and case_clause. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
