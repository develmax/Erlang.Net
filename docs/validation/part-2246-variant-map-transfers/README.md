# Part 2246 — State transitions from proven tuple variants

Base e049f46f515505391b5d2ff802604366f08cde3b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 02db9bfbbe1d1dd1f41991a0083bca901fb14df83d699cce4ef9372834af6c60. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 23.412 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 22.032 |
| [Controls](controls/byte-check.json) | 44 | 0 | 0 | 0 | 11.812 |

Direct byte checks confirm 72 of 92 files. No gains or losses. Controls had put_map_assoc or bs_get_binary2 in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1265 to 1266 of 1649. tls_record_1_3:process_early_data/6 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on redundant slots and tag checks. [Selected tests](combined-tests.json) passed 350/350. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) encode a data record, decode it with early data enabled and verify the updated sequence and remaining balance. A smaller budget produces the exact alert and deficit. The fixture covers both accepted tags, mismatched prefixes, a missing case and an invalid child map. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
