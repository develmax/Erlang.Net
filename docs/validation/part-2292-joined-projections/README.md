# Part 2292 — Joined tuple projections and record context

Base ffc6d5a0ce895ddd08e7dbb2afcd686c4de270b5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 74580935935ded4f21b70ef6445367e88f7b805394284e9431255f9f01050461. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 34 | 14 | 0 | 0 | 24.348 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 22.738 |
| [Controls](controls/byte-check.json) | 200 | 0 | 0 | 0 | 29.852 |
| [Other controls](remaining/byte-check.json) | 602 | 0 | 0 | 0 | 251.565 |

Direct byte checks confirm **837 of 850 files**. One gain, edoc_macros.beam, 15832 bytes, SHA-256 c85d87ad51ed03a4371477bc5676ff3c6e58f93d916b3468c3198aa4c7f91b59. No loss against the parent candidates or the 802 controls. The first controls contain call_fun2, append or update_record in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled every selected path. The same compiler covered all three disjoint sets. [Part 2286](../part-2286-state-dispatch/README.md) measured 836/850. This run excludes 516 other release files.

[Normalized functions](delta.json) rose from 1385 to 1387 of 1649. edoc_macros gained expand_macro_def/6, link_macro/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on retained pairs and context dispatch. [First attempt](initial/first/package/delta.json) matched 25/25 functions and 34/48 whole files. Type lacked the lower bounds of the numeric part at two joins, shifting Code indexes and changing FunT and Attr. [Added regression](initial/bounds-focused.json) failed before the repair. The first 225 tests and 200 controls passed before the additional range checks. Exposing the helper must preserve badrecord. [First oracle probe](initial/probe.log) failed with badfun because the environment lacked the module resolver. The corrected probe supplies lookup functions and file suffix per edoc.hrl. [Selected tests](combined-tests.json) passed 44/44. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise list and callback alternatives, reentry, absent keys, if_clause, both formatting branches, macro expansion and EDoc link rendering. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
