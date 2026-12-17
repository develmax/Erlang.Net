# Part 2235 — Guarded record alternatives

Base fba064c09b8666026c021efb3c609155f3bbeee3. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 db72ea5bb4df46ecd53ac93ee0198e63c868af475692960964c3f195e6de140f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 25.163 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 26.559 |
| [Controls](controls/byte-check.json) | 234 | 0 | 0 | 0 | 39.088 |

Selected controls contained is_tagged_tuple with either catch_end or is_integer in the previous disassemblies up to 150000 bytes. Explicit lists with one candidate and two control workers. Fresh compilation per file. No whole gains or losses. Direct byte checks confirm 261 of 282 files. 1084 paths outside this measurement. The [earlier 850-file run](../part-2231-tagged-transfers/previous/README.md) applies to Part 2230.

[Normalized functions](delta.json) rose from 1249 to 1250 of 1649. megaco_messenger_misc reached 19/22 with encode_trans_reply/2. [Remaining differences](differences.tsv) and [groups](groups.json) cover the candidate list.

[Parent regression](initial/parent-focused.json) reproduced the shared frame above the guard. [Final tests](combined-tests.json) passed 379/379. Style, source plans, admission and readiness passed.

[Windows ERTS](native/package-native.json) loaded and exercised each version of the candidate and independent fixture. A local callback checks singleton and multiple segments, the exact size threshold and a thrown failure. The release also checks the fixed and open tuple alternatives, empty tuple failure and finite positive limit. The fixture checks short-circuiting with invalid later fields, each boundary, the two callbacks and unmatched arities. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
