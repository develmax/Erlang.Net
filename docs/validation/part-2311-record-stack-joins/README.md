# Part 2311 — Record stack branches and a shared continuation

Base ed45203ff719394f96de375becadc466f7c4c199. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 afb3408a6cc519186467016c5ec58c1b164ce0afb13b234e78636f4d1ed2f9e0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 36 | 12 | 0 | 0 | 19.827 |
| [Candidates](package/byte-check.json) | 37 | 11 | 0 | 0 | 20.82 |
| [Controls](controls/byte-check.json) | 33 | 0 | 0 | 0 | 10.107 |
| [Other controls](remaining/byte-check.json) | 769 | 0 | 0 | 0 | 272.856 |

Direct byte checks confirm **839 of 850 files**. One gain, ttb_et.beam, 14932 bytes, SHA-256 1ef6bcf229c98d6b4e3649c6873232792e764e34a2f3cd2d8f9718b1cdace236. No loss against the parent candidates or the 802 controls. The first controls contain list decomposition, record updates and closure allocation in earlier disassembly. One candidate worker and two control workers recompiled every selected path. The same compiler covered all three disjoint sets. [Part 2303](../part-2303-guarded-state-traversal/README.md) measured 838/850. This run excludes 516 other release files.

[Normalized functions](delta.json) rose from 1421 to 1422 of 1649. ttb_et gained collect_return_info/3. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on redundant head tests and unreleased branch temporaries. The first build matched all 32 normalized functions but [differed at byte offset 14928](initial/identifier-failure.json). The identifier join now encodes pid, port and reference in the type table. This corrects the interpretation in Part 2308. [Selected tests](combined-tests.json) passed 51/51. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise a rejected collector event in ttb_et and a stack fold with zero, one and two linked elements, a mismatched second item, ordered message delivery and an append error in row_stack. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
