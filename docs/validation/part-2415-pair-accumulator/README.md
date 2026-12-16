# Part 2415 — Share reply projections across recursive pair folds

Base be1a76e572dc37b5506e7bb54fd6e3eaad856c9f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 088395d81bb92f740e81ae32474530dfa8b924bb0988a29da9e877cdf09a8992. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.612 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.685 |
| [Focused controls](controls/byte-check.json) | 40 | 0 | 0 | 0 | 258.93 |

85 of 88 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list and tuple extraction, select_val, call_last and case_end. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1609 to 1610 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). do_open_files/2 now matches in the normalized comparison.

Project checked head fields directly into the frame. Read the shared payload once before selecting a tag, keep the selector live for case failure and place the exception after the empty arm.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 30/30 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent projected in each branch, extended the live input prefix and placed the case failure before the empty alternative.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises the opposite tag order from the release module, recursion, malformed input and an unexpected selector. Public update events open and close an actual log, preserve record ordering and reject a missing path. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
