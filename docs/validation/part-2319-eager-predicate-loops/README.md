# Part 2319 — Eager predicates and short-circuit list traversal

Base c330ab39040bdc9fc9606fee5bb989c6157de05a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ffd16df5ebd5d409cb4196e1654196e62504e8f82e306197cd190e6a3d18a8bd. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 37 | 11 | 0 | 0 | 23.022 |
| [Candidates](package/byte-check.json) | 38 | 10 | 0 | 0 | 21.334 |
| [Controls](controls/byte-check.json) | 87 | 0 | 0 | 0 | 23.975 |
| [Other controls](remaining/byte-check.json) | 715 | 0 | 0 | 0 | 275.5 |

Direct byte checks confirm **840 of 850 files**. One gain, pubkey_ocsp.beam, 21112 bytes, SHA-256 34d5b172244d05a6119fd61fc71e6b82b4659393b33d48452b6a8e5fa4ecc5f3. No loss against the parent candidates or the 802 controls. The first controls contain list decomposition with tagged tests and a framed tail call or multiple selections with a badarg exit in earlier disassembly. One candidate worker and two control workers recompiled every selected path. The same compiler covered all three disjoint sets. [Part 2311](../part-2319-eager-predicate-loops/README.md) measured 839/850. This run excludes 516 other release files.

[Normalized functions](delta.json) rose from 1439 to 1440 of 1649. pubkey_ocsp gained match_single_response/4. [Residuals](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent failure](initial/parent-focused.json) on unshared list entry and excess predicate slots. [First attempt](initial/first/package/delta.json) matched the synthetic loop but missed the release case. Unused named parameters are unconditional when distinct. The repeated-variable control must preserve its equality check. Both loop emitters now use the common parameter test. [Selected tests](combined-tests.json) passed 36/36. Layout, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise find_single_response/3 with empty, malformed, stale, wrong serial and matching inputs, as well as handle_trace/3, status/2 and nonce cases. The match_rows fixture checks numeric equality, eager calls and message order, short-circuit suppression, both badarg exits and badrecord. [Exports](native/smoke.json) match. Complete regression and release acceptance pending.
