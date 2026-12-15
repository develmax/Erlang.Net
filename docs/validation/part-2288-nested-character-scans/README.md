# Part 2288 — Nested character scans and preserved tails

Base f1139bbcadd2f3f89edc81c785bfbae853842b23. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b6abedca70072c35be2da014b63d0124fee3473c4cfe8fbd200cf0b3d43a2798. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 34 | 14 | 0 | 0 | 24.54 |
| [Candidates](package/byte-check.json) | 34 | 14 | 0 | 0 | 23.625 |
| [Controls](controls/byte-check.json) | 260 | 0 | 0 | 0 | 47.033 |

Direct byte checks confirm 294 of 308 files. No complete file gained or lost. Controls contain get_list and select_val in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2286](../part-2286-state-dispatch/README.md) measured 836/850 separately.

[Normalized functions](delta.json) rose from 1374 to 1376 of 1649. edoc_macros gained expand/5, macro_content/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on repeated list tests and misplaced allocation. A guarded second key must retain its type check. [Selected tests](combined-tests.json) passed 56/56. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise EDoc expansion, escaped characters, nested input, missing terminators, line increment and badarith, callbacks, missing processes and timeouts. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
