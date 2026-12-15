# Part 2262 — Record lifetimes at shared continuations

Base e75e80632bdf9a787e60ce1f4e4c507f89624d26. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d3b77c8c2c1b6ea1cdf61af96d55a572aa64d5f178f6bb2293b039b6455ee994. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 26.103 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 27.279 |
| [Controls](controls/byte-check.json) | 76 | 0 | 0 | 0 | 19.036 |

Direct byte checks confirm 107 of 124 files. No complete file gained or lost. Controls have update_record and trim in disassemblies below 300000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1323 to 1325 of 1649. eunit_server gained enqueue/4, new_auto_test/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on repeated tests and missing trim. [Selected tests](combined-tests.json) passed 185/185. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server start, watch and stop, queue order, conditional sends, record updates and bad records. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
