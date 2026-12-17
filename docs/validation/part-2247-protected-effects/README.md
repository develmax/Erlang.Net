# Part 2247 — Protected call lifetimes and conditional effects

Base c9d00b7d1ab634d3cb3a1e3611b5c1f4d91b6199. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 61fd110c216288449b177d842828ce8bb6bd12565c644eacc1d102d083c747f6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 22.032 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 26.589 |
| [Controls](controls/byte-check.json) | 347 | 0 | 0 | 0 | 51.427 |

Direct byte checks confirm 375 of 395 files. No gains or losses. Controls had try_case or bif get in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1266 to 1267 of 1649. tls_record_1_3:decipher_aead/4 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on redundant stack writes, duplicated tests and heap reservations. [Selected tests](combined-tests.json) passed 168/168. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) encode a data record, decode it with early data enabled and verify the updated sequence and remaining balance. A smaller budget produces the exact alert and deficit. The independent fixture covers a binary success, a nonbinary response, exceptions from two calls, default and explicit settings, and a skipped effect. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
