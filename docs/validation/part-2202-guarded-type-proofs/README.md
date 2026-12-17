# Part 2202 — Guard tests, protected length and function calls

Base 8945779db8bda531e53facdea4a4d08c19b0d9d2. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 87F0F7A81F4992E9531C0170A576FBFCD4AB409AEC95550E6B29C4551D91F7F8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2201 parent](initial/baseline/report.json) | 23 | 25 | 0 | 0 | 22.846 |
| [Fresh candidates](package/byte-check.json) | 23 | 25 | 0 | 0 | 25.215 |
| [Fresh controls](controls/byte-check.json) | 286 | 0 | 0 | 0 | 46.437 |

Independent reads checked 334 distinct whole files. 309 match and 25 differ, zero new or lost. The remaining 1,032 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1120 to 1124 of 1649 reference functions, 0 lost. erl_kernel_errors gained coverage/1, must_be_boolean/1, must_be_list/2 and must_be_option_list/1. erts_code_purger now tests a boolean directly but still uses different stack slots. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised three pairs in isolated VMs. The error formatter produced identical diagnostics for improper lists, non-lists and a non-boolean option. The code purger probe exercised pending_purge_lambda/3 with a local function. No system purge was requested. The independent fixture checks mixed callback targets, non-functions, valid booleans and list shape. These are selected behavior checks.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 222/222. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
