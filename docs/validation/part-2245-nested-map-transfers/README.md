# Part 2245 — Nested map continuations after local calls

Base 3c039f38e4d45bdcab9be1135fd8950b4b4240e2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 83eeb6794da24aceb817ccc379fb630fc4eeb4aa02df609d0f314eaf2f47674d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 28 | 20 | 0 | 0 | 32.631 |
| [Candidates](package/byte-check.json) | 28 | 20 | 0 | 0 | 23.412 |
| [Controls](controls/byte-check.json) | 47 | 0 | 0 | 0 | 12.603 |

Direct byte checks confirm 75 of 95 files. No gains or losses. Controls had put_map_assoc or put_map_exact in previous disassembly up to 150000 bytes. Fresh compilation per path with one candidate and two control workers. The [previous broader run](../part-2237-measured-products/README.md) covers 850 distinct files on its own build.

[Normalized functions](delta.json) rose from 1264 to 1265 of 1649. tls_record_1_3:ignore_early_data/6 now matches. [Residuals](differences.tsv) and [pass groups](groups.json) cover the candidates.

[Parent test](initial/parent-focused.json) failed on redundant slots and map checks. [Selected tests](combined-tests.json) passed 251/251. Style, source plans, admission and readiness passed.

[Paired ERTS checks](native/package-native.json) reach the trial-data branch via decode_cipher_text/2 with a short IV. They verify the updated state at zero and the alert with the exact deficit below zero. A separate fixture tests an unknown outer map, a non-map child and arithmetic failure precedence. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
