# Part 2248 — Shared map reads before frame placement

Base 9881a68a4765d646cd465d1bf3e3e0c8f07a3b93. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 164968d0c4cea5895da3a2d3e5d494a9cfa816088bba82e09fa4703b1e1080b0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 26.589 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 21.448 |
| [Controls](controls/byte-check.json) | 56 | 0 | 0 | 0 | 13.246 |

Direct byte checks confirm 84 of 104 files. No gains or losses. Controls had put_map_exact or get_map_elements in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1267 to 1268 of 1649. tls_record_1_3:encode_plain_text/4 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on early frame placement and repeated map reads. [Selected tests](combined-tests.json) passed 305/305. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) encode a data record, decode it with early data enabled and verify the updated sequence and remaining balance. A smaller budget produces the exact alert and deficit. The independent fixture covers resource reuse, creation, a fallback, missing state, invalid binary and arithmetic errors. Fixture line annotations use different source directory paths in erlc and C#. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
