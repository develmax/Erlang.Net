# Part 2291 — Closure table allocation and private reason selection

Base 7bb73e598f684565ba73d61d54c106c8fc8a673d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0661497442cf8774c6f4f07e29b08920bb77fb7213d855ceda4d4e6eed5fe090. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 34 | 14 | 0 | 0 | 29.679 |
| [Candidates](package/byte-check.json) | 34 | 14 | 0 | 0 | 24.348 |
| [Controls](controls/byte-check.json) | 341 | 0 | 0 | 0 | 63.499 |

Direct byte checks confirm 375 of 389 files. No complete file gained or lost. Controls contain make_fun3 or erlang:raise/3 in previous disassembly below 260000 bytes. One candidate worker and two control workers recompiled each selected path. [Part 2286](../part-2286-state-dispatch/README.md) measured 836/850 separately.

[Normalized functions](delta.json) rose from 1383 to 1385 of 1649. edoc_macros gained std_macros/1, throw_error/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on repeated record tests and split reservations. Exporting the reason selector restores both atom tests. [Selected tests](combined-tests.json) passed 56/56. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise EDoc expansion and callback entries, both optional prefixes, invalid records, closure invocations and all four reason routes. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
