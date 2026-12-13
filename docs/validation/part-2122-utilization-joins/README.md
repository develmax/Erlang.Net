# Part 2122 — Preserve guarded pair roots and delay fold construction

Parent `70fad8eecc53b6e5c2f42e619fa1b6c83d411ae6`. SDK 10.0.400. Compiler SHA-256 `2913CFCAAA2DD5631D9F47EB835F8258DC4D8AC22A9752BE3D8F51D8DFBFD4E2`. Windows OTP 29.1.1 at `ad05823719d77c8faee87348ea39513d4e2f99c5`.

| Fresh Erlang.BeamCorpus run, one worker | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | --- | --- | --- | --- | --- |
| [Same twelve](sample/modules.txt) | 6 | 6 | 0 | 0 | 4.1349114 |
| [Controls](controls/modules.txt) | 3 | 0 | 0 | 0 | 0.9340671 |

[Whole-file comparison](sample/byte-check.json) and [controls](controls/byte-check.json) show one gain, no losses. Only [scheduler changed](final-physical-delta.json), from 9,468 to 9,424 bytes. SHA-256 `ff7c2aad938e6fef33b6b3a0eb93f090510d833a7b22a5f304bff4c72dfbdebe` agrees with the [isolated comparison](single/byte-check.json). Exit 1 on the cohort reflects six remaining differences.

[Parent failure](parent-focused.log) exposed timer and fold frames. After the change [46 explicit cases](focused.log) passed. The negative fixture has an integer fallback that prevents an unboxed float assumption. The accumulator check remains for the inner tuple. A closed callback and a pair seed establish the outer pair. The callback builds its result after the reduction and preserves the original call order.

[Instructions](instructions/scheduler.actual) match on 20/20 entries, gaining utilization/1, utilization/2 and the fold callback. Overall 204 to 207 of 266, two extra and none missing. [Cumulative comparison](instructions/entry-delta.json) uses Part 2109. [Remaining work](instructions/differences.tsv) includes 59 different reference entries and two extra functions. [Opcode ranking](final-rank.terms) is diagnostic. Only unchanged disassemblies were reused.

[Windows ERTS](native/scheduler.eval) exercised the timer, alias entry, both tag conversions, zero denominator, unequal generator lengths and invalid arguments. [Reference](native/reference.log) and [candidate](native/candidate.log) agreed. Source admission passed 13/13 and Resource529 passed 5,779 rows. [Readiness](readiness-result.json) retains Part 2071 as the previous full test snapshot. Full regression and 1,366-image acceptance remain open.
