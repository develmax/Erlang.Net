# Part 2413 — Keep one live slot in pair mappers

Base c7ab3a7ae4c487c6ebbf7027ce031f8ba2f32add. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e824db91b5754d422d47ab46674edd3fd6fd282c06c6ec759e994f1b759dced7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.9 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 18.486 |
| [Focused controls](controls/byte-check.json) | 8 | 0 | 0 | 0 | 6.28 |

53 of 56 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list and tuple extraction, allocate_heap, call_only, put_list and swap. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1607 to 1608 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The recursive formatting helper now agrees.

Guard the element before allocating the mapper frame. Preserve the tail in the recursive argument register for rejection, then exchange it with the successful call result. Construct list operands in the source order.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 30/30 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated two slots and trimmed a transient result that could be exchanged with the saved recursive argument.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. A fixture exercises both argument permutations, improper input and nonmatching rows. Public error_report handling through an IO server verifies formatted output and omission of a non-pair element. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
