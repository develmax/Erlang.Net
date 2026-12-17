# Part 2241 — Measured list headers and pair folds

Base 6e1ccb88430245737eb4a8a0305ca8b49f978484. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a4491853dec72564d2867f3c4ae0276481e03284946bed014f7c63d5a3d4d366. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 26.987 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 22.341 |
| [Controls](controls/byte-check.json) | 82 | 0 | 0 | 0 | 17.067 |

Direct byte checks confirm 110 of 130 files. No gains or losses. Controls had bs_create_bin or the combination of get_list, get_tuple_element and lists:reverse/1 in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1260 to 1262 of 1649. tls_record_1_3:encode_iolist/4 and encode_tls_cipher_text/3 now match. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on extra slots and header construction. [First comparison](initial/trial/tls_record_1_3.gen) still retained two unnecessary slots when the final row named its unused argument. Check irrefutable variables for distinctness, including the returned state and accumulator. [Selected tests](combined-tests.json) passed 347/347. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) check the bytes and updated sequence numbers of plaintext data and alert records. They also cover map failures and an invalid iolist. A separate fixture exercises tuple constants, an exported parameter, a malformed pair, recursive inputs and improper lists. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
