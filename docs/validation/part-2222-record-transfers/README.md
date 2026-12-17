# Part 2222 — Record transfers into private folds

Base 68a891835e43c373497c2f5ec73d7f36cfdc954c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-15. Compiler SHA-256 A117C6F79A6B4ABC23E333FF25E9F1E1596D9C8069524612BD721953ED086047. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2221 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 19.248 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 22.28 |
| [Fresh controls](controls/byte-check.json) | 40 | 0 | 0 | 0 | 12.171 |

Independent reads checked 88 distinct whole files. 66 match and 22 differ. No whole files gained or lost. The remaining 1278 paths are outside this run. All 40 controls with both update_record and make_fun3 in the earlier disassembly of 802 controls were included. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1227 to 1228 of 1649 reference functions, 0 lost. Changed modules include diameter_reg. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) ran diameter_reg through init, registration, subscription, notification, code_change and process death. The independent record_transfer_probe checked the original record after an equal update, a new field value, a shared input, escaped function, callback alias, bad record, function clause and bad map. Both pairs loaded and ran with equal output. A diagnostic [eexist](initial/probe/fx-diagnose.log) from the write-once disassembly destination was resolved using a fresh directory. The [trial](initial/trial/receipt.json) on diameter_reg measured 0 Equal, 1 Different, 0 Unsupported and 0 SourceRejected in 4.864 seconds.

The 802 controls were screened using an earlier build. Only the listed 40 were recompiled here. The private fold in diameter_reg:flush/2 now matches the reference. The producer down/2 now copies but still differs in frame layout and exception handling.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 334/334. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
