# Part 2304 — Tuple field lifetimes in list arguments

Base 7503d77e231f3e8bd50c293491820f3fb01a9549. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5d2453d0627c45cb57ef4f8bb9257a0b2a14f67033174beb91f0d6b26f6de23a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 22.354 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 21.206 |
| [Controls](controls/byte-check.json) | 23 | 0 | 0 | 0 | 63.942 |

Direct byte checks confirm 59 of 71 files. No complete file gained or lost. Controls contain two or more tuple arity tests, external tail calls, field reads and list construction in short functions or two-argument functions with two arity tests in earlier disassembly. One candidate worker and two control workers recompiled each selected path. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850 separately.

[Normalized functions](delta.json) rose from 1404 to 1408 of 1649. ttb_et gained '-funcs_and_procs/1-fun-0-'/2, '-functions/1-fun-0-'/2, '-mods_and_procs/1-fun-0-'/2, '-modules/1-fun-0-'/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on early projection and excessive stack use. [Intermediate disassembly](initial/first/package/tuple_fields.gen) still showed the older layout for lifted functions. Added a direct regression assertion on the lifted body. [Selected tests](combined-tests.json) passed 44/44. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and direct, nested, repeated-variable, malformed and lifted tuple cases in tuple_fields. The private ttb_et callbacks were compared by disassembly. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
