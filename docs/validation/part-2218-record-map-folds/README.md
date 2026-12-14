# Part 2218 — Record map defaults and callback frames

Base 0478addfab3b96ddcba9bb2a229c31b3d1645764. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 C6E1B3893811DB6EBD15485D667BD9D8BB7F7C84483B56EAED4F19A1AB02244B. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2217 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 21.317 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 21.594 |
| [Fresh controls](controls/byte-check.json) | 37 | 0 | 0 | 0 | 11.914 |

Independent reads checked 85 distinct whole files. 63 match and 22 differ. No whole files gained or lost. The remaining 1,281 paths are outside this run. Selected controls include 37 modules with update_record or lists:foldl/3 in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1215 to 1217 of 1649 reference functions, 0 lost. The changes are confined to diameter_reg. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded two pairs in isolated VMs. The release check initializes a registry, subscribes a process, adds a key, receives the notification runs the upgrade and fallback branches and reports a process exit. The independent program exercises both record entry domains, a missing key, a different read key, an improper list tail, a malformed record, a non-map and both callback branches. The initial eval used => in a match and failed in both VMs. [Correcting the pattern](initial/recheck-native.json) restored the parent behavior before compiling the patch. Synthetic file bytes are outside the release comparison.

The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 255/255. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
