# Part 2307 — Shared nested tag checks and case failure values

Base 6eb4d7d5cc89281dd61372e1066fe4b74665f970. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ec669d3ddcb72f375d4c483fc62368d4bd2dc5fafc23faf3d7d36093108fbeb8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 22.537 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 21.668 |
| [Controls](controls/byte-check.json) | 48 | 0 | 0 | 0 | 11.296 |

Direct byte checks confirm 84 of 96 files. No complete file gained or lost. Controls below 320000 disassembly bytes include keysearch or nested tag tests with record updates and case failure. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Normalized functions](delta.json) rose from 1414 to 1416 of 1649. ttb_et gained get_caller/1, label/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on repeated tag tests and stack slots. [Selected tests](combined-tests.json) passed 34/34. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and a missing key, matching and nonmatching payloads, record updates, malformed outer tuples and original case failure terms in key_views. Private ttb_et functions were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
