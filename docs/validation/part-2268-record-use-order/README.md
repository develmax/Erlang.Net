# Part 2268 — Record projections across sends and short-circuit calls

Base aea0856b64abac7f2e225ca0eeff7371c3a3e7b4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 74cd1bc0b0cbfb0bc2efce26f80daf845b383c59b30a6bb54e06ad63dd65eea4. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 31 | 17 | 0 | 0 | 21.346 |
| [Candidates](package/byte-check.json) | 31 | 17 | 0 | 0 | 21.637 |
| [Controls](controls/byte-check.json) | 110 | 0 | 0 | 0 | 16.493 |

Direct byte checks confirm 141 of 158 files. No complete file gained or lost. Controls have badrecord and call_ext in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2257](../part-2257-offset-scans/README.md) measured 833/850 separately.

[Normalized functions](delta.json) rose from 1334 to 1336 of 1649. eunit_server gained is_watched/2, start_job/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on duplicate record checks and retained frame slots. [Selected tests](combined-tests.json) passed 153/153. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a local EUnit server with valid and invalid regular expressions, message delivery before an invalid record, field order, boolean and nonboolean results, badarg and badrecord. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
