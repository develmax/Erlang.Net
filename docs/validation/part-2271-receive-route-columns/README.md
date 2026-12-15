# Part 2271 — Shared receive columns and guarded fallbacks

Base a79cc57779728bf8bbb0f35e06fb860c34923454. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 655c7978d049627d46d78dd8fceba15fa23234d3908c4d50bc10d4c18078c4a0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 23.479 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 19.704 |
| [Controls](controls/byte-check.json) | 49 | 0 | 0 | 0 | 8.213 |

Direct byte checks confirm 80 of 97 files. No complete file gained or lost. Controls have loop_rec in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1339 to 1340 of 1649. eunit_server gained main/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on the shared receive frame, tag switch and outgoing trims. [Selected tests](combined-tests.json) passed 49/49. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, literal and fallback routes, guard success and failure, both predicate results and retention of unmatched messages. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
