# Part 2340 — Tail exits before frame allocation and covered boolean guards

Base 2b47b24dcb6d2ebe0d16b1b814edebd2dbcfd4d9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 556222116b4b841f23c8dca9ad47276e9f3488c79e66d5e1d1815b2fb2b5c29e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2339](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 23.553 |
| [First attempt](initial/first/package/report.json) | 40 | 8 | 0 | 0 | 24.037 |
| [First controls](initial/first/controls/byte-check.json) | 213 | 1 | 0 | 0 | 228.254 |
| [Second attempt](initial/second/package/report.json) | 40 | 8 | 0 | 0 | 23.876 |
| [Second controls](initial/second/controls/byte-check.json) | 64 | 0 | 0 | 0 | 36.095 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 28.078 |
| [Focused controls](controls/byte-check.json) | 64 | 0 | 0 | 0 | 41.472 |

104 of 112 whole files agree on the final build. No file gains or losses relative to the parent within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1478 to 1479 of 1649. See the [first mismatches](differences.tsv) and [groups](groups.json). The framed branch of diameter_capx cs/2 now needs one slot. The failed nil check rules out nil without proving a cons.

[Parent failure](initial/parent-focused.json) shows the redundant spill. The first attempt [missed the prepared selector](initial/first/focused-0.json) and [lost a list tail](initial/select_by_keylen.gen) when allocation moved ahead of an argument copy. The corrected pass checks the live width on both schedules and preserves the old list when failure can observe it. The [second attempt](initial/second/focused-0.json) restored the control but missed the type on a directly returned hd. The final pass runs after argument placement. Controls first covered frameless calls and boolean results. The corrected build covers both argument schedules, nil tests reaching hd and list predicates. The [selected tests](combined-tests.json) passed 22/22. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover successful and rejecting guards and unknown results. [Public execution](native/public/results.json) covers four recv_CEA/3 negotiations and four dh_gex_group/4 list selections. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
