# Part 2214 — Nested map row projections

Base 24114f0bc16e500e219413c7518c016d84ea3329. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 D1511AC92E82CB74AFAECE0A96B03D110C03F81F96666DBAD60A5A752AFCEBE3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2213 parent](initial/baseline/report.json) | 26 | 22 | 0 | 0 | 22.418 |
| [Fresh candidates](package/byte-check.json) | 26 | 22 | 0 | 0 | 20.584 |
| [Fresh controls](controls/byte-check.json) | 49 | 0 | 0 | 0 | 10.275 |

Independent reads checked 97 distinct whole files. 75 match and 22 differ. No whole files gained or lost. The remaining 1,269 paths are outside this run. Selected controls include 49 modules with maps:to_list/1 or list comprehension helpers in the retained Part 2211 disassembly of candidate controls. One candidate worker and up to two control workers used isolated output roots without result reuse.

[Normalized instructions](delta.json) rose from 1199 to 1205 of 1649 reference functions, 0 lost. The changes are confined to diameter_reg:subs/0 and waits/0 plus their four recursive helpers, now 32/47 functions overall in this module. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded two pairs in isolated VMs. A local server returned a mixed notification list to subs/0 and waits/0. The synthetic test exercises cons projection, alias filtering, empty maps, improper tails, bad maps and unproven outer lists. Synthetic file bytes are outside the release comparison.

The [original test](initial/invalid/parent-focused.log) keyed functions only by name and collided on module_info. Restricting it to arity one fixed that test issue. The first [focused run](initial/invalid/focused-0.log) passed 278/279 overall. The linked reader rejected a recursive call target in the synthetic program. The [original probe](initial/invalid/package-native.json) hung in the generated image and was terminated after checking its PID and input. The [disassembler](initial/invalid/package/raw-disasm.log) could not resolve label 28. A parallel diagnostic attempted to recreate an existing output. The [isolated test build](initial/invalid/recheck/package-test-build.log) also lacked Erlang.Runtime.dll. Staging the runtime dependencies and resolving the emitted local entry instead of using a planned label allowed a targeted rerun. The initial 48 and 49 release counts were unchanged. The [parent](initial/parent-focused.json) fails the permanent regression. [Focused rerun](selected-tests.txt) passed 56/56. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
