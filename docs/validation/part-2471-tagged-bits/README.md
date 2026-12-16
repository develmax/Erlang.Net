# Part 2471 — Construct bit fields on the selected tuple edge before allocating a frame

Base 094f5a838c531a4e8ab67c97163932e03a5d5941. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a564b7dbf24ff586f81180eef4f86248fc959d21123b0c878e6cfe02e495709f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.76 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 16.726 |
| [Focused controls](controls/byte-check.json) | 1 | 0 | 0 | 0 | 4.164 |

3 of 25 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple arity selection with field extraction and binary construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 432 to 433 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). encode_msg/1 now matches in the normalized comparison.

Reuse the grouped tuple dispatcher and binary segment encoder. Separate numeric upper bounds from integer intervals. Join selected constants with guarded identity results, allocate heap together with the binary and defer projections that survive a call. Keep case failure on the original selector.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 25/25 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained up to six slots for fields and constants, built list cells separately and did not propagate segment bounds. The [first build](initial/failed-compile.log) hit CS0119 because a method hid the pattern type. Qualifying the literal pattern resolved the collision.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct sizes, negative truncation, invalid floating input, unsupported numeric values, bad selection before generator failure, skipped elements and unknown tags. Windows ERTS checks all six message encodings. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
