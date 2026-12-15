# Part 2259 — Retained constructor operands and safe call locations

Base 3d7bf8e0e532d50de612b521db0a28f20a06647a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e6da0fd6b8b1613394e29be63776fc64a43a3e5a7c54c86709882c34ed1cd2c9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 24.169 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 22.724 |
| [Controls](controls/byte-check.json) | 7 | 0 | 0 | 0 | 4.762 |

Direct byte checks confirm 38 of 55 files, none gained or lost. Controls previously wrote node/0 or self/0 into Y. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 on a separate build.

[Normalized functions](delta.json) rose from 1318 to 1319 of 1649. diameter_dist gained abcast/1 (22/37). [Residuals](differences.tsv) and [pass groups](groups.json) cover all 48 candidates.

The [initial run](initial/initial-test/focused-0.log) failed the new test. BeamModule.Prepare starts function bodies after the entry label, so line counts exclude function headers. The corrected check also requires the throwing tail call to follow its line immediately. It [failed on the parent](corrected-parent.json) and [passed on this compiler](corrected-focused.json). [Combined](combined-tests.json) 368/368 passed after replacing only the failed test. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise message delivery, node lists, return values, a throwing list call, a guarded alternative and local hashing. Five selected fixture functions match after path normalization. The guarded function keeps a wider frame. [Exports](native/smoke.json) match. Full regression and uncached release acceptance remain pending.
