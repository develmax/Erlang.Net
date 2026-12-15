# Part 2303 — Guarded state traversal and pair result proofs

Base eedc15bf2102b3aedfe034dbd36d7ef5cce2301a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d21950423c734bd7b02b9365d0cab993820a0499332984ca497138962470e8ed. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 35 | 13 | 0 | 0 | 21.892 |
| [Candidates](package/byte-check.json) | 36 | 12 | 0 | 0 | 22.354 |
| [Controls](controls/byte-check.json) | 27 | 0 | 0 | 0 | 128.708 |
| [Other controls](remaining/byte-check.json) | 775 | 0 | 0 | 0 | 203.306 |

Direct byte checks confirm **838 of 850 files**. One gain, sys_core_alias.beam, 16472 bytes, SHA-256 d4b4e75fdeab8366c96320de75d5f3ca30b40c6b61620d7a3f0b6a091653d6b4. No loss against the parent candidates or the 802 controls. The first controls contain tuple arity selection, record updates and exact inequality in earlier disassembly. One candidate worker and two control workers recompiled every selected path. The same compiler covered all three disjoint sets. [Part 2292](../part-2292-joined-projections/README.md) measured 837/850. This run excludes 516 other release files.

[Normalized functions](delta.json) rose from 1403 to 1404 of 1649. sys_core_alias gained pre/2. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on guard dispatch, record updates and branch-local trims. [Selected tests](combined-tests.json) passed 26/26. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise state guard failure, empty and populated folds, multiple record widths, pair and atom lookup, case failure, empty modules and Core aliases. [Exports](native/smoke.json) match. The independent scope_visit fixture still differs in three instructions, a list type annotation and two constant replacements. Its behavioral checks passed. Complete regression and release acceptance pending.
