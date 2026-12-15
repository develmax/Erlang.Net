# Part 2236 — Caught list folds

Base a49c915e40d9cce5255af31ab5560eb66d0fe9e5. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 cd83117f6d635f55f292c715686d789bb2ee4e344e0325023efd0a42dc8417dc. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 26.559 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 25.283 |
| [Controls](controls/byte-check.json) | 102 | 0 | 0 | 0 | 21.097 |

Selected controls contained catch_end or both gc_bif length and get_list in the previous disassemblies up to 150000 bytes. Explicit lists with one candidate and two control workers. Fresh compilation per file. No whole gains or losses. Direct byte checks confirm 129 of 150 files. 1216 paths outside this measurement. The [earlier 850-file run](../part-2231-tagged-transfers/previous/README.md) applies to Part 2230.

[Normalized functions](delta.json) rose from 1250 to 1251 of 1649. megaco_messenger_misc reached 20/22 with encode_action_replies/4. [Remaining differences](differences.tsv) and [groups](groups.json) cover the candidate list.

[Parent regression](initial/parent-focused.json) reproduced separate payload reads and an oversized recursive frame. The [first execution](initial/trial-megaco_messenger_misc-generated.log) found an empty ETS table. [First instructions](initial/trial/megaco_messenger_misc.gen) showed incNumErrors/1 calling module_info/0. The planning probe lacked the projected list entry fact, so it counted extra labels. Delegating to the emission source restores the local target. The [repeat](initial/layout-native.json) ran all paired probes. [Final tests](combined-tests.json) passed 300/300. Style, source plans, admission and readiness passed.

[Windows ERTS](native/package-native.json) loaded and exercised each version of the candidate and independent fixture. A local callback checks singleton and multiple segments, the exact size threshold and a thrown failure. The release also checks the fixed and open tuple alternatives, empty tuple failure and finite positive limit. The release and fixture check distinct failure paths, empty and multiple items, a failed binary guard and an unavailable callback. The fixture rejects an improper input before the fold. [Exports](native/smoke.json) match. Full regression and release acceptance pending.
