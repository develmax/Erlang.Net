# Part 2204 — Positioned scalar matches and terminal arguments

Base f017693b5d6a38d1dcea0408470413ae263609cd. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400 on 2026-12-14. Compiler SHA-256 D0CAEB52A91A28ECAF5077B72778BE8C59E48CFC89C9292B2384F14D0C10C621. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Part 2203 parent](initial/baseline/report.json) | 24 | 24 | 0 | 0 | 26.857 |
| [Fresh candidates](package/byte-check.json) | 24 | 24 | 0 | 0 | 23.44 |
| [Fresh controls](controls/byte-check.json) | 287 | 0 | 0 | 0 | 42.93 |

Independent reads checked 335 distinct whole files after the correction. 311 match and 24 differ. One control was recovered, no candidate was lost or gained. The remaining 1031 paths are outside this run. One candidate worker and up to two control workers used isolated output roots and no compilation reuse. Reference decoding was reused.

[Normalized instructions](delta.json) rose from 1136 to 1147 of 1649 reference functions, 0 lost. Six scalar codecs, attach/1, detach/1, avps/1, make_opts/2 and binary_caps/1 now match. [Residuals](differences.tsv) and [diagnostic groups](groups.json) include extra functions.

[Windows ERTS](native/results.json) loaded and exercised six pairs in isolated VMs. Five release programs exercised numeric round trips, infinities, truncated data, function clause arguments, capability conversion, invalid options, pure supervisor configuration and local process messages in a disconnected VM. A separate fixture covers 16-bit bounds, arbitrary bit offsets, float fallback, an overlapping binary guard, a nullary BIF and local fold callback. Synthetic file bytes are outside the release comparison.

The [first compiler](initial/regression/package/receipt.json) matched 24/48 candidates in 22.355 seconds. Of 802 controls, 286/286 passed in 42.838 seconds and [515/516](initial/regression/remaining/byte-check.json) in 235.029 seconds. These separate runs had zero unsupported and zero rejected sources. The initial compiler passed 471 targeted cases and five ERTS pairs. The [failure](initial/regression/reg/megaco_sup.gen) was the relative order of put_list and put_tuple2. Recompilation of this input at Parts [2200](initial/regression/col75/report.json), [2201](initial/regression/col76/report.json) and [2203](initial/regression/col78/report.json) isolated a regression introduced by the delayed append planner. The corrected compiler checks all 48 candidates, the original 286 controls and megaco_sup. The other 515 controls were outside this retry.

The [initial compiler](initial/parent-focused.json) fails the new append regression. [Focused checks](selected-tests.txt) passed 408/408. Source admission, source plans, style and [readiness](readiness-result.json) passed. Part 2129 remains the full regression baseline. A final connected regression and uncached release comparison are pending.
