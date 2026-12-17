# Part 2391 — Defer frames past guarded tuple dispatch and retain the shared fallback

Base 6e391b803def496cf489553d08e846965b5536ec. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e9ce78fffc11a30a43bc403d239c41d8f16f21fa71dbc2362489bdcbd720911c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 18.399 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 17.723 |
| [Focused controls](controls/byte-check.json) | 13 | 0 | 0 | 0 | 5.764 |

55 of 61 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple arity selection with projection and send. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1573 to 1574 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). handle_request/2 now agrees.

Partition effectful tuple clauses by arity and disjoint tag. Preserve the original state on every failure edge. Project shared columns ahead of selection, split the singleton prefix at the last guard and schedule outgoing register cycles with the common move planner. Delay the state projection across each send only for proved pair results.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 31/31 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent reserved a shared frame ahead of the guards.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks both pair producers, a nested boolean, the argument cycle, an effect with unchanged state, seven rejected shapes or guards and absence of extra messages. Public calls cover a missing module, invalid arguments and a pending lambda. No active code was purged. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
