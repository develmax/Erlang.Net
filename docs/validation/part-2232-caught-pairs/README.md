# Part 2232 — Guarded returns after catch

Base 5ddac21ac72a9500fcd77cb4149e64867fd5e66d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f42ce7a56bc5112dcea864e77557b62c0f901cbe329ed9d3c7a201dd3ac99627. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 27 | 21 | 0 | 0 | 26.622 |
| [Candidates](package/byte-check.json) | 27 | 21 | 0 | 0 | 26.378 |
| [Controls](controls/byte-check.json) | 229 | 0 | 0 | 0 | 38.671 |

Selected controls had catch_end or both apply and select_val in previous diagnostics up to 150000 bytes. One candidate and two control workers wrote to separate directories. All modules in the two lists were compiled again. No whole gains or losses. Direct byte checks confirm 256 of 277 files. 1089 paths were outside this measurement. The [earlier 850-file run](../part-2231-tagged-transfers/previous/README.md) applies only to Part 2230.

[Normalized functions](delta.json) rose from 1244 to 1247 of 1649. megaco_messenger_misc reached 16/22 with encode_transaction/2, encode_actions/3 and encode_body/3. [Remaining differences](differences.tsv) and [pass groups](groups.json) cover all candidates.

[Parent regression](initial/parent-focused.json) reproduced the missing live result. [First build](initial/trial-build.log) failed with CS0119. Qualifying the type Erlang.Pattern.Variable fixed it. The [first comparison](initial/check/megaco_messenger_misc.gen) exposed the handler-wide trim exclusion and nested list syntax in the prefix. [Final tests](combined-tests.json) passed 433/433. Style, source plans, admission and readiness passed.

[Native ERTS](native/package-native.json) loaded both versions of the candidate and independent fixture. A local callback and a VM-local ETS table verify success, missing function, exact error, ordinary error, failed binary guard, unexpected value and six counted failures. The fixture changes tags and field indices, including an atom guard outside the optimized path. [Exports](native/smoke.json) match. No full regression or release acceptance in this iteration.
