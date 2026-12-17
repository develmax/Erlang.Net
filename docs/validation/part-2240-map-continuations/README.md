# Part 2240 — Map continuations and projected binary arguments

Base e146acf417823f9149a1f96684ac7bfb1622ab8f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ea5a3f74f3a1f064e73e2f38e11db07e7ac0869c238b68cc65c10393df2c9609. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 23.319 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 26.987 |
| [Controls](controls/byte-check.json) | 66 | 0 | 0 | 0 | 16.731 |

Direct byte checks confirm 94 of 114 files. No gains or losses. Controls had get_map_elements or bs_create_bin in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1257 to 1260 of 1649. tls_record_1_3:encode_handshake/2, encode_data/2 and encode_alert_record/2 now match. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on the unnecessary early frame. [Selected tests](combined-tests.json) passed 250/250. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise invalid maps, an empty data list, invalid iodata and plaintext alert decoding. A separate fixture executes both default branches, the size threshold, exact and malformed records, and invalid field values. Release alert encoding was compared by disassembly only. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
