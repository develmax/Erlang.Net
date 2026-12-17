# Part 2233 — Numbered list branches

Base ac95a66e86777915bbb3d486b7ab6feb17f885f1. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 77531e156a89b98baf10e25944e1086487b6fb83fd022bbcf431f35f55c90778. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 26.378 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 38.003 |
| [Controls](controls/byte-check.json) | 219 | 0 | 0 | 0 | 45.296 |

Selected controls contained get_list, put_list and call_last in the previous disassemblies up to 150000 bytes. Explicit lists with one candidate and two control workers. Fresh compilation per file. No whole gains or losses. Direct byte checks confirm 246 of 267 files. 1099 paths outside this measurement. The [earlier 850-file run](../part-2231-tagged-transfers/previous/README.md) applies to Part 2230.

[Normalized functions](delta.json) rose from 1247 to 1248 of 1649. megaco_messenger_misc reached 17/22 with encode_segments/5. [Remaining differences](differences.tsv) and [groups](groups.json) cover the candidate list.

[Parent regression](initial/parent-focused.json) reproduced the shared seven-slot frame. [Final tests](combined-tests.json) passed 355/355. Style, source plans, admission and readiness passed.

[Windows ERTS](native/package-native.json) loaded and exercised each version of the candidate and independent fixture. A local callback checks singleton and multiple segments, the exact size threshold and a thrown failure. The fixture checks a different seed, step and tag, empty input and an improper tail. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
