# Part 2402 — Lift nested list generators across singleton sources

Base 5813092c47cc3b99a1f52e209128d4791f872ae0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9735ca0c148878a4d0657ed4945c040aa7f3be4616cd116e79e7e557d8efeb85. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 17.78 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 18.434 |
| [Focused controls](controls/byte-check.json) | 11 | 0 | 0 | 0 | 5.927 |

55 of 59 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects closure construction, a local call, list decomposition and trim. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1586 to 1593 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The helper names and call sites in diameter_make were compared independently of the file result.

Number singleton generators in Core order before folding them to cases. Lift the two remaining traversals, pass only the outer tail, parameter and captured field and keep the predicate attached to its lexical parent. Preserve source order of calls and the distinct skip and bad_generator exits.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 12/12 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent lowered the group to inline reverse accumulators and created the predicate in the enclosing function.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks disjoint rows, a dynamic source, filtering, skipped tuples, empty input and invalid generators. Public calls exercise parsing and flattening with and without an inherited dictionary. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
