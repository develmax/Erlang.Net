# Part 2481 — Place literal inputs of a join directly into their shared stack slot

Base 96f21a55762e2c78978704864fca820ef61a5a01. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d6edebd53907e4135bae9ae545b20935ec3c29b2527e879dc554d019ae25a51f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 18.133 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.708 |
| [Focused controls](controls/byte-check.json) | 36 | 0 | 0 | 0 | 131.925 |

40 of 60 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects jumps and two literal atom moves into Y slots. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 454 to 455 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). confirm/2 now matches in the normalized comparison.

Require two distinct incoming edges, each ending in a literal copy to the same untyped X0 register. The join must immediately spill it to a Y register and overwrite X0 with an independent register copy. Lower both literals to the destination and preserve the subsequent copy and trim.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 41/41 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent stored the joined value in X0 on both edges before spilling it in the continuation.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks the two choices, cleanup and a sibling that consumes the result for a side effect. Windows ERTS checks text conversion and invalid input without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
