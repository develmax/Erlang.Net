# Part 2397 — Retain common map fields across recursive closure rows

Base 21fbae82d305eef3da61f404d961996d1bfad8ac. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e4c2790de31734f3f53a25083cca954f1e00d722e4b44cc0c9d8e1976ce45f6f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 17.775 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 18.36 |
| [Focused controls](controls/byte-check.json) | 23 | 0 | 0 | 0 | 11.43 |

66 of 71 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects map extraction with an exact update or a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1581 to 1582 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The recursive closure in replay_buffer/1 now agrees.

Reuse the selected map field in the second row of a named closure. Dispatch the finite tag set before projecting the payload. A matched key permits exact update and a tail jump when the closure has no captures.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 14/14 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent entered a stack frame before testing the map. The [initial build](initial/failed-compile.log) exposed a missing source location on the map node. The enclosing recursive application supplies the location.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks multiple wrappers, raw values, missing siblings and a non-map argument. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
