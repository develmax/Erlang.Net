# Part 2243 — Share measured binary prefixes

Base b05b3d227b963f34494478645c2517d5f25f91b5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9eb4de5cadb19a0dc251ecca0d4ebbbda6f31619926ceb319d9c60cd3d563f92. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 22.837 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 23.422 |
| [Controls](controls/byte-check.json) | 28 | 0 | 0 | 0 | 9.759 |

Direct byte checks confirm 56 of 76 files. No gains or losses. Controls had byte_size or bs_get_binary2 in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1263 to 1264 of 1649. tls_record_1_3:decode_inner_plaintext/1 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the unnecessary early frame. [Selected tests](combined-tests.json) passed 185/185. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise public plaintext records and a separate short suffix failure. A standalone decoder exercises a guarded binary return, empty input, repeated padding, a tag outside the accepted set, exact and oversize payloads. The private release decoder was compared by disassembly only. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
