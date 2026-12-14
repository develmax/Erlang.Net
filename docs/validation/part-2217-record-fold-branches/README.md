# Part 2217 — Record update branches

Base 848168fef2d40cbd80ca51102d4f995247894b9f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 E306F087B499DAF00BF5AE4913C5741F4A636406CA304F21DB4DB10D2F52B068. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2216 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 23.86 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 21.317 |
| [Fresh controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 10.118 |

Independent reads checked 80 distinct whole files. 58 match and 22 differ. No whole files gained or lost. The remaining 1,286 paths are outside this run. Selected controls include 32 modules with update_record or maps:fold/3 in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1213 to 1215 of 1649 reference functions, 0 lost. The gains are diameter_reg:add_monitor/2 and notify/3, now 38/47 reference functions overall in this module. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded two pairs in isolated VMs. The release check initializes a registry, subscribes a process, adds a key, receives the notification and reports a process exit. The independent program exercises the atom fallback, tuple capture, alias projections, invalid arguments, state updates and the effect count. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 230/230. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
