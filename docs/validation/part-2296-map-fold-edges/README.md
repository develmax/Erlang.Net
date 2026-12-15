# Part 2296 — Map membership and record fold results

Base 9ba00ba32cb06b86c6a58df0161e662c566c3a23. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 823fa4b9c2b7f4e159e7b976eb0398f3bb162283ea05e16a33bb7122fe0e4db0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 25.322 |
| [Candidates](package/byte-check.json) | 35 | 13 | 0 | 0 | 23.232 |
| [Controls](controls/byte-check.json) | 16 | 0 | 0 | 0 | 9.866 |

Direct byte checks confirm 51 of 64 files. No complete file gained or lost. Controls contain is_map_key or a record update alongside a list fold in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850 separately.

[Normalized functions](delta.json) rose from 1393 to 1395 of 1649. sys_core_alias gained '-sub_add_keys/2-anonymous-0-'/2, sub_add_keys/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on fold frame size and conditional map insertion. The first run fixed the caller but missed its lifted callback, caught by the [extended regression](initial/early-focused.json). A [second regression](initial/hint-focused.json) caught a conservative reuse hint on a freshly allocated tuple. Ownership is checked at the final call boundary after register scheduling. The [disabled Core oracle](initial/no-core/unique_acc.S) retains ordinary calls. [Selected tests](combined-tests.json) passed 37/37. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise Core pattern aliases, empty modules, duplicate keys, empty lists, both boolean matches, non-map inputs and a different destination map. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
