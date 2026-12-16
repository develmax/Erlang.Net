# Part 2452 — Keep only the live list tail after a tuple conversion

Base 2374112aa683cb441ac570a6eddd6903d53c2c43. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c22ad42716d1133e86056aa65e3c6f0ae8685479924b1f5d243fca6d791c1646. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 17.587 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 20.922 |
| [Focused controls](controls/byte-check.json) | 31 | 0 | 0 | 0 | 166.165 |

32 of 55 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple_to_list with cell extraction or list_to_tuple in the same function. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 402 to 403 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). mod/1 now matches in the normalized comparison.

Check all direct tuple aliases and retain the first cons test for a small record set, an unknown caller, or a function reference. Preserve the conversion result through both possible failures. Extract only the tail of a skipped cell after reserving the result heap.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 54/54 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent tested both cons cells even with a widened nonempty tuple input and retained the discarded head across the heap test.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both images exercise three and fourteen tuple tags, an exported function and an escaped function. Badmatch values retain the original list and invalid tuple inputs still raise badarg. Local ERTS return tracing checks the private transformation from the public message callback using a terminated local process. No SSH connection is opened. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
