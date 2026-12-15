# Part 2300 — Nested state fallbacks and fresh record transfers

Base 1f6a71a60c4493ac468ef68e1ee99d77db11ed56. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 2a02ef98313d7a3485a706165e3e5ad2bd1f61336635bcd44104c60c5f29b3e9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 22.705 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 21.488 |
| [Controls](controls/byte-check.json) | 65 | 0 | 0 | 0 | 120.497 |

Direct byte checks confirm 100 of 113 files. No complete file gained or lost. Controls contain record updates alongside a tuple dispatch, map probe or list fold in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1400 to 1401 of 1649. sys_core_alias gained post/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on the missed ownership transfer from Part 2298. [Selected tests](combined-tests.json) passed 39/39. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, state restoration, same-tag retries, wrong shapes, forwarded unique records, public inputs and bad maps. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
