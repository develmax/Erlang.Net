# Part 2416 — Delay pure group construction across record field lookups

Base 98cc5f1da59a0630c364ce62afb7bdb4777afc30. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 0d579275b474e67c921d3bab48de1634c24212030a470fcd079975179d308779. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.685 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.549 |
| [Focused controls](controls/byte-check.json) | 10 | 0 | 0 | 0 | 115.337 |

55 of 58 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tagged tuple checks, list extraction, tuple construction, update_record, local plus external calls and a recursive tail. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1610 to 1611 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). open_files/3 now matches in the normalized comparison.

Keep the checked record live and read its field only on success. Preserve the intermediate tuple across both calls, delay pure list and tuple construction until their results are available and reserve the copy and spine together.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 48/48 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent projected early, repeated a checked record test, used three reservations and preserved partial results across the deletion call. The first preview matched only the anonymous wildcard. Paired probes differed only in the spelling of the unused argument. Both forms now preserve the unchecked empty arm while repeated variables still require equality. A second preview reordered a nested field after the record guard. The entry scheduler now preserves this live projection. The initial control query treated a test opcode as a bare atom. The corrected filter uses the tagged test and both call kinds.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The independent fixture moves the field and covers multiple updates, rejected input, malformed nested pairs, an invalid record and the unguarded empty case. Public events verify successful and failing updates. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
