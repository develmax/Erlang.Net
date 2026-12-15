# Part 2375 — Map tests and receive markers

Base 53373e2eb3bcf68d83b7df1411f83f4c1574c861. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 a8f3f1f04dc8f848b1dc58188bbde4f3aa5be3538755ac334d3f41511c0b3df9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2374](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 22.624 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 24.9 |
| [Focused controls](controls/byte-check.json) | 15 | 0 | 0 | 0 | 8.316 |

56 of 63 whole files agree. No file gains or losses. The [controls](affected.txt) include a receive loop and at least one closure, marker reservation or map projection. One worker per list, serial execution. Source and output directories were separate. Only reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1538 to 1540 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). In logger_simple_h, adding_handler/1 can accept a worker acknowledgement without the monitor reference. removing_handler/1 requires that reference and can skip older messages.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) check pre-frame map checks, selective marker reservation, timeout cleanup and frame sizes. The same test host ran against each compiler. 22/22 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) covers registration, invalid inputs, a duplicate start, shutdown and preservation of an unrelated DOWN. [Public calls](native/public/results.json) exercise adding_handler/1 and removing_handler/1 in isolated VMs. [Loading](native/smoke.json) is separate. Timeout cleanup was checked in instructions only. Full regression and uncached corpus acceptance are pending.
