# Part 2345 — Integer guard exits, record matching and safe call locations

Base b8f09344d84d1f2c65446b08e41822c01de17981. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 bfd29fc49d0a8a69c3b1c212bd980060a089a161166e6ab4026663f19f9b9c45. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2344](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 33.447 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 38.526 |
| [Focused controls](controls/byte-check.json) | 16 | 0 | 0 | 0 | 252.595 |

56 of 64 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1484 to 1486 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). application_master kill_all_procs/0 drops the extra location. ram_file copy/3 now tests the record fields from left to right and compares a proven integer to the adjacent bound. All 26 lines of the normalized helper match. The parent still uses a different source register and copy order. The synthetic helpers differ on the source path because erlc used a relative path and the test passed a bare filename.

The [parent failure](initial/parent-focused.json) shows the order on the old compiler. The negative cases retain a comparison for arbitrary numbers and a source line for a possibly failing operation. The [selected tests](combined-tests.json) passed 23/23. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover guard alternatives, a large integer, rejection of floats and numeric comparisons without proof. [Public execution](native/public/results.json) covers a zero-byte copy, a partial copy, the remaining bytes, invalid lengths and descriptors, start and stop of a temporary application with a local callback, get_child/1, stop/1 and a dead peer. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
