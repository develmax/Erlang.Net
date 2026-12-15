# Part 2267 — Nested tuple dispatch and record transfers

Base 09f6b9a41acb528ec90efe68a6bfdb3c3759b3b8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a70517958c6dd06e484a733c52f5840f5d358ce777ddd944c9298378d4e9f724. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 22.499 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 21.346 |
| [Controls](controls/byte-check.json) | 57 | 0 | 0 | 0 | 13.482 |

Direct byte checks confirm 88 of 105 files. No complete file gained or lost. Controls have update_record and case_end in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1331 to 1334 of 1649. eunit_server gained auto_test_done/1, dequeue/1, handle_done/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on saved projections and redundant tuple reads. [Selected tests](combined-tests.json) passed 202/202. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, nested tuple dispatch, malformed input, repeated bindings, send and error paths, and persistence of the original record after a tail transfer. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
