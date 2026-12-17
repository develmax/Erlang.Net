# Part 2242 — Dynamic bit prefixes and fixed integer suffixes

Base 790fc63d5a6fc06e25b38ad0eadb87261d49dc82. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c269a4a062124c88ff2b66771c3cc2c94362754386aaa20f42c5b5371682e911. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 22.341 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 22.837 |
| [Controls](controls/byte-check.json) | 19 | 0 | 0 | 0 | 9.096 |

Direct byte checks confirm 47 of 67 files. No gains or losses. Controls had bit_size or bs_create_bin in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1262 to 1263 of 1649. tls_record_1_3:nonce/2 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the unnecessary early frame. [Selected tests](combined-tests.json) passed 77/77. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise the private suffix failure through an exported function and check the returned value, stack origin and plaintext records. A separate fixture covers success with byte and fractional-byte prefixes, negative integers, an incompatible declared length, arithmetic and size failures. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
