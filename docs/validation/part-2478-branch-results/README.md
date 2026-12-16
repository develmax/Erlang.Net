# Part 2478 — Reuse disjoint frame slots for successive call results

Base 6d48e69032c0cf34ca9e80b9a11ee56f1e373d85. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ddf1c10febcff8540281aaf43b4faa7b891a9045abf8a943517df1ab43229ed8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.541 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.876 |
| [Focused controls](controls/byte-check.json) | 125 | 0 | 0 | 0 | 165.699 |

129 of 149 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a swap and multiple frame allocations with an ordinary call. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 450 to 451 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). get_internal_help_doc/1 now matches in the normalized comparison.

Extend the existing straight-line exchange proof to a frame owned by a sibling branch. Include a nullary first call when both arguments end at a two-argument tail call. Bound the rewrite at that exit, preserve every other frame and keep the saved input when a later expression needs it.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 30/30 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent rejected the exchange because an earlier branch allocated an independent frame and used the same physical slot. The [first comparison](initial/initial-package/delta.json) showed no gain. The late pass already sees a trim splitting the input and result lifetimes. Extend the existing exchange pass before trimming, with the original two-slot owner and a proven frame-retiring tail.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks call order, the constant and dynamic branches, exact numeric patterns and an additional retained input. Public callback checks execute cdv_wx without a GUI. Private path construction is compared by instructions and the fixture. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
