# Part 2341 — Private map arguments and final stack reads

Base 4a9dc3de24ad62939711202a4f63073fd277b3a9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5fef23a05f3bd1117f0b7d61a73148f5eb652ace069b4763d301cf4cde9c07d3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2340](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 28.078 |
| [Additional survey on parent](probe/probe/byte-check.json) | 0 | 24 | 0 | 0 | 16.865 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 26.022 |
| [Focused controls](controls/byte-check.json) | 69 | 0 | 0 | 0 | 18.252 |

109 of 117 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately. The [survey](probe/probe/queue.json) covers a disjoint 24 of the remaining 516 on the parent only.

[Normalized functions](delta.json) increased from 1479 to 1480 of 1649. See [parent groups](ranked.json), [first mismatches](differences.tsv) and [groups](groups.json). logger_simple_h replay_buffer/1 now matches. diameter_capx app_union/1 still spills individual tuple fields.

[Parent failure](initial/parent-focused.json) exercises a recursive map with mixed, exported and escaped controls. [Earlier fixture](initial/external-fun/parent-focused.json) exposed an external fun literal that the managed test decoder rejects despite successful ERTS execution. Retain that separate limitation. Using a local fun reproduces the live closure. The first diagnostic retry [found stale output](initial/external-fun/stale/fx-diagnose.log), archived before disassembly. The [selected tests](combined-tests.json) passed 31/31. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover recursion, missing keys, mixed inputs and the handler lifecycle with a buffered event. [Public execution](native/public/results.json) covers four recv_CEA/3 negotiations. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
