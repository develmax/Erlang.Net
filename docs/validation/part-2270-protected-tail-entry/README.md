# Part 2270 — Protected tail entry and catch lifetimes

Base 2ce80ca08b85a174951b3671613452f58fc86a5f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 553d7e9ebff9d9664db773d471a900ddcae5d434a0d424c6883a7815cd4436fc. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 21.917 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 23.479 |
| [Controls](controls/byte-check.json) | 135 | 0 | 0 | 0 | 33.935 |

Direct byte checks confirm 166 of 183 files. No complete file gained or lost. Controls have try_case in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1338 to 1339 of 1649. eunit_server gained server_start/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on unconditional frame allocation before an unprotected clause. [Selected tests](combined-tests.json) passed 138/138. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, unregistered and registered calls, registration failure, a catch-all and a narrower badarg handler. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
