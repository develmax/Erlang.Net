# Part 2503 — Trim the consumed result at an exclusive fallback call entry

Base 241331d879f6888ae087fb2c0da21f0cd4313698. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d4c36ec5776fbf569ef9008bb0aee17eeae993642995882ea2bb11449279227c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 21.022 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 19.44 |
| [Focused controls](controls/byte-check.json) | 364 | 0 | 0 | 0 | 409.449 |

368 of 388 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a trim, an external call, a register clear and a move. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 480 to 481 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. find_icon/1 now matches in the normalized comparison.

Use the backward liveness and frame-use sets at a selected label. Recover a dead low slot after the sibling returns its value only with a unique selector edge, a live higher slot and no later reference or write to the low slot. Move an independent literal X0 setup past that boundary. Reuse the normal slot rewriting for all later loads, kills, saves and deallocation.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 51/51 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a dead low slot on the alternative call path after returning it on the first path. The earlier parent check exposed a missing trim in the preceding branch-reader change, retained in early-parent-focused.log. The first early trim preview did not recover the selected path. Re-check the suffix after frame compaction.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover both decisions and a control where the fallback still needs both slots. Public probes cover term formatting and a rejected window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
