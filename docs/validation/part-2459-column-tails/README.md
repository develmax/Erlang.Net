# Part 2459 — Share record projections at disjoint arity and tag decisions

Base b94c5624a6f7f1cefbb642e44c510995c03314ec. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c005f8fcf2fa7c45c83c262d937702c9695ee010ac12c29df1949b460c135739. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 17.197 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 25.939 |
| [Focused controls](controls/byte-check.json) | 31 | 0 | 0 | 0 | 291.257 |

32 of 55 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple arity and value dispatch with nil tests and local tails. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 413 to 414 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). to_ref/1 now matches in the normalized comparison.

Group rows by arity and tag before inspecting optional fields. Schedule the shared projection before tag selection, keep the remaining tuple available through the first nil test and share identical local projection tails without merging external call lines.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 24/24 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated slots for disjoint tag choices and duplicated an identical tail across arity partitions.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture and Windows ERTS exercise all optional field paths, nested recursive transfers, missing tags, invalid arities and non-tuples. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
