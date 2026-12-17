# Part 2408 — Split transient and retained projections across pair dispatch

Base b0c4711953933f0cb12b80f972193f1e168329e4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 7ac15bdf9dab8fea62516e3e030280144de51966c65d4194602c54f6ae2e3427. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 17.269 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 18.1 |
| [Focused controls](controls/byte-check.json) | 42 | 0 | 0 | 0 | 100.629 |

86 of 90 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple extraction, select_val, trim, case failure and a local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1599 to 1600 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). codec/2 now agrees.

Prove exact producer arity before splitting projections between an argument register and a slot. Project the payload before dispatch, retain the selector for identity and case failure, then reuse the dead context slot on the consuming edge.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 81/81 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled a transient field across an adjacent call, cleared it, then reused its slot on a single branch.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers both tags, unexpected selectors and an unproven producer with a failing match. Public calls exercise parsing and flattening with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
