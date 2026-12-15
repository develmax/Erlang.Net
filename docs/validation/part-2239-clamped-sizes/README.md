# Part 2239 — Register lifetimes for clamped sizes

Base 7953782ddf41dcfac917d505557e60db40bbbede. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fed1b40df3a64c245ed59e6c688e2f84f0429d849abe05962b621f2479310b26. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 21.46 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 23.319 |
| [Controls](controls/byte-check.json) | 31 | 0 | 0 | 0 | 10.361 |

Direct byte checks confirm 59 of 79 files. No gains or losses. Controls had gc_bif byte_size or bif max in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1255 to 1257 of 1649. tls_record_1_3:pending_early_data_size/2 and approximate_pending_early_data_size/3 now match. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the unnecessary early frame. A [build error](initial/trial-build.log) required disambiguating the Pattern type. [First comparison](initial/fixed/tls_record_1_3.gen) missed the binary field in a record construction. Expand it through the existing record expression converter. [Selected tests](combined-tests.json) passed 152/152. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise the public plaintext alert path in the release module. A separate fixture executes clamped subtraction with and without an intervening call, non-byte-aligned data, recursion, mismatched tags and invalid inputs. The two private release functions were compared by disassembly only. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
