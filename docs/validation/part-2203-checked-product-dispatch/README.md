# Part 2203 — Checked products and list dispatch

Base ae0a2067916415a6f7b1b7c90a1b4d5c9cfe58d3. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 0E163AA48B43D8EFFAF19FDDD0CE14A865B0AD168E4BA7433A6CD1736F20CDCB. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2202 parent](initial/baseline/report.json) | 23 | 25 | 0 | 0 | 25.215 |
| [Fresh candidates](package/byte-check.json) | 24 | 24 | 0 | 0 | 26.857 |
| [Fresh controls](controls/byte-check.json) | 286 | 0 | 0 | 0 | 47.908 |

Independent reads checked 334 distinct whole files. 310 match and 24 differ. erl_kernel_errors is newly equal. No previous match was lost. The remaining 1,032 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1124 to 1136 of 1649 reference functions, 0 lost. All 23 functions in erl_kernel_errors match, up from 11. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised two pairs in isolated VMs. Error formatting covered bad maps, invalid environment values, trace options, coverage and bad ports. An independent source fixture checked open and closed inputs, duplicate bindings, improper lists, callback selection, tuple tags and exception paths. The synthetic fixture has different line metadata and is a behavior check only.

The [initial test](focused-0.log) failed when the default test decoder rejected an external function literal. Using the existing external function reader made the [parent](reader/parent-tests.json) fail the expected frame assertion. The harness blocked a partial report named tests.json before execution. The [affected case](reader/affected.json) passed on the new compiler. [Focused checks](selected-tests.txt) passed 476/476 distinct cases with that isolated rerun. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
