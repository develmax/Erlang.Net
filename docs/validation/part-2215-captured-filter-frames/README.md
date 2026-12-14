# Part 2215 — Captured filter frames

Base 8cb04660ea59a5121a42ea9feb84ad5c1248e25a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 3C787ACB9164F626E60781CF149371F1AE1670807063B4902629E4AD5AFD317B. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2214 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 20.584 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 20.105 |
| [Fresh controls](controls/byte-check.json) | 49 | 0 | 0 | 0 | 9.488 |

Independent reads checked 97 distinct whole files. 75 match and 22 differ. No whole files gained or lost. The remaining 1,269 paths are outside this run. Selected controls include 49 modules with maps:to_list/1 or list comprehension helpers in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1205 to 1208 of 1649 reference functions, 0 lost. The three gains are the recursive filters of diameter_reg:flush/3, flush/4 and notify/5, reaching 35/47 reference functions. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded two pairs in isolated VMs. The release check initializes a registry, subscribes a process, adds a key, receives the notification and reports a process exit. The independent program exercises accepted and rejected elements, numeric equality, bad filters, exceptions, improper tails and a negated BIF. Synthetic file bytes are outside the release comparison.

The [initial build](initial/build/package-build.log) failed with CS0119 because the emitter method Pattern hid the AST type in a negative type test. Qualifying the type fixed the build. The control launcher timed out waiting for that build before executing any comparisons. It ran after the corrected build. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused checks](selected-tests.txt) passed 242/242. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
