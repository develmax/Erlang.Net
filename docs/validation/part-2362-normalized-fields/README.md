# Part 2362 — Recursive normalization and integer tuple fields

Base 73d56ce118d42b9c0ac023c43e7fc1bcd752994a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fccdce3f4ffcae3d5fc25a4a38de41d6ad6e58ace3c4ab7d03b2d056a30e3135. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2361](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 27.635 |
| [First pass](initial/first/package/report.json) | 40 | 8 | 0 | 0 | 24.412 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 23.274 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 6.181 |

46 of 54 whole files agree. No file gains or losses within this scope. The selector uses reference test opcode pairs, tuple arity and terminal calls. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1515 to 1517 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). In ram_file, lseek_position/1 and position/2 match. No earlier matches were lost. The normalized_fields fixture covers reordered keys, different integer constants and a second producer with a conflicting result tag. See the independent [assembly](native/fixture-reference/normalized_fields.S) and [direct output](native/package/normalized_fields.gen).

The [parent failure](initial/parent-focused.json) checks atom and tuple dispatch and the caller type proof. The [first revision](initial/first/package/delta.json) gained only lseek_position/1. A later scheduling pass moved the frame input past the sibling test. The [stricter test](initial/first/order.json) failed on that compiler. Recording the live field in frameEntryTupleReads preserves the projection order. A local preparation script attempted a duplicate test edit and stopped before compilation. The intended test was already present and was checked on the parent separately. The counterexample retains the integer test and has a different instruction stream. The [selected tests](combined-tests.json) passed 44/44. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) exercise integer bounds, invalid tags and two different result producers. The [parent](initial/parent-public/results.json) and [package](native/public/results.json) open a RAM file, exercise advice and allocation, reject out-of-range positions and lengths, write and read binary data, check EOF and retrieve the contents. The probes also check absolute, relative and end-relative seeks, malformed tuples and out-of-range positions. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
