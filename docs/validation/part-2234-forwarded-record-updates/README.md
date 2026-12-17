# Part 2234 — Forwarded record updates

Base 46330d34ce9d1333073e1f1db04d5ae069543b3f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c484dddceb687ae76c462ea7fa5342536b71d371fd8ffba094975f2cb8a59712. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 38.003 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 25.163 |
| [Controls](controls/byte-check.json) | 140 | 0 | 0 | 0 | 21.891 |

Selected controls contained update_record or badrecord in the previous disassemblies up to 150000 bytes. Explicit lists with one candidate and two control workers. Fresh compilation per file. No whole gains or losses. Direct byte checks confirm 167 of 188 files. 1178 paths outside this measurement. The [earlier 850-file run](../part-2231-tagged-transfers/previous/README.md) applies to Part 2230.

[Normalized functions](delta.json) rose from 1248 to 1249 of 1649. megaco_messenger_misc reached 18/22 with encode_segment/5. [Remaining differences](differences.tsv) and [groups](groups.json) cover the candidate list.

[Parent regression](initial/parent-focused.json) reproduced a redundant record test on a checked caller path. [Final tests](combined-tests.json) passed 205/205. Style, source plans, admission and readiness passed.

[Windows ERTS](native/package-native.json) loaded and exercised each version of the candidate and independent fixture. A local callback checks singleton and multiple segments, the exact size threshold and a thrown failure. Fixture instructions still differ on the unprotected throw edge and frame trim. The fixture checks a changed seed, field layout and tag, a thrown result, a failed match and an unchecked exported input. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
