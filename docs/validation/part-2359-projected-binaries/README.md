# Part 2359 — Delayed field projection across binary construction

Base f74ec285663101b5f9131b5f18e98558f9197e53. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 56570b9f9e674340e5237c614f384ed740f1ea897d642d42e60ebbe81afde279. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2358](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 28.998 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 29.84 |
| [Completed before memory exhaustion](controls/byte-check.json) | 5 | 0 | 0 | 0 | 82.028 |
| [One remaining control](resume/byte-check.json) | 1 | 0 | 0 | 0 | 32.121 |

46 of 54 whole files agree. No file gains or losses within this scope. One candidate worker and two initial control workers. The control process exited with -532462766 and [Out of memory](controls/stderr.log). The readiness process also failed to start with System.OutOfMemoryException. After [memory recovered](recovered-memory.json), the only outstanding file ran alone. Readiness then ran separately. The two control lists are disjoint, cover the six selected modules and use the identical compiler. The original progress log and both receipts are preserved. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1508 to 1510 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, allocate/3 and advise/4 match. No previously matching function was lost. The packet_fields fixture checks closed and open fallbacks, a direct tail call and dispatch with binary suffixes. See the independent [assembly](native/fixture-reference/packet_fields.S) and [direct output](native/package/packet_fields.gen).

The [parent failure](initial/parent-focused.json) reproduces unnecessary spills and a longer carrier lifetime. The first binary is built before dispatch even on unknown selector values. The [selected tests](combined-tests.json) passed 20/20. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise signed truncation, branch order, failures outside the record domain and binary errors before dispatch. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, run all six advice modes, exercise three allocation argument sets, reject malformed records and distinguish invalid modes from unsupported carriers. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
