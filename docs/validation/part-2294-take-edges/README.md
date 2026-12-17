# Part 2294 — Shared map take failures and record alternatives

Base cd7a96d0c823f89193db4367899faf272e27d41f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9ba76ff42f746bb988579d453413cc376d6c3bb8a7c733024eac96b63d1a3005. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 23.015 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 23.288 |
| [Controls](controls/byte-check.json) | 75 | 0 | 0 | 0 | 17.228 |

Direct byte checks confirm 110 of 123 files. No complete file gained or lost. Controls contain maps:take/2 or both update_record and select_val in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1388 to 1391 of 1649. sys_core_alias gained nodes_to_alias/5, sub_take_keys/3, sub_unfold/1. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on duplicated pair checks and record branches. Switching to an opaque remote call preserves arity and case failure checks. [Selected tests](combined-tests.json) passed 59/59. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, consumed and missing keys, bad maps, nested record alternatives, incorrect arity and both fallbacks. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
