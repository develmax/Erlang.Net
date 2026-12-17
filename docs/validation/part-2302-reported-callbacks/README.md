# Part 2302 — Protected callbacks and raw exception forwarding

Base 033f68c0c0616c878d07eb4957c095da3d43ef20. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4f887608f36b5affd9539a3387d8bd5435edc7fc5285617848a94c7ec0348a53. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 22.005 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 21.892 |
| [Controls](controls/byte-check.json) | 24 | 0 | 0 | 0 | 23.214 |

Direct byte checks confirm 59 of 72 files. No complete file gained or lost. Controls contain raw rethrows or fun creation with an explicit raise in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1402 to 1403 of 1649. sys_core_alias gained def/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on building the stack trace before reporting. [Selected tests](combined-tests.json) passed 123/123. The [intermediate schedule](initial/first/package/sys_core_alias.gen) moved a sibling read past the tag guard. [Pass tracing](initial/order.log) isolated return sharing after correcting a diagnostic scope error. Keep both live inputs in the same entry projection group. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, successful cleanup, failed result matching, original throw frames and function entry failures. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
