# Part 2238 — Size guards before call frames

Base 482a1809dea315c9b124eb62cd4ac7372de764bc. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 93be5c5023f583ae2d90249edc39f3b4375542316d0741ce8d74bf53d13d311c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 23.529 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 21.46 |
| [Controls](controls/byte-check.json) | 27 | 0 | 0 | 0 | 8.082 |

Direct byte checks confirm 55 of 75 files. No gains or losses. Controls had gc_bif byte_size in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1253 to 1255 of 1649. pubkey_ocsp:hash_equals/2 and decode_response/1 now match. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the unnecessary early frame. [Selected tests](combined-tests.json) passed 321/321. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise the oversized and nonbinary inputs to the release decoder. A separate callback fixture covers equal, unequal and invalid measurements, the exact bound, a failed record test and projection on success. Private hash_equals/2 was checked by disassembly only. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
