# Part 2409 — Delay the frame past guarded cons and tagged tuple returns

Base eebb8aae20fd57ddf04ba9c65987cb67ee6fe550. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 54aba3176cd649aab96a929b606ae65cf840a7f9bcc6152cde58ef55d51252a7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 18.1 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 18.107 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 6.359 |

56 of 60 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects get_list, a tagged tuple test, tuple construction, allocate_heap and a local call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1600 to 1601 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). identify/1 now agrees.

Keep the original selector live for guard failure. Skip disjoint tuple rows on a cons input. Separate body exceptions from structural rejection and sink the frame to the remaining predicate call only when boolean exits are proven.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 50/50 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent placed a frame above the entire decision tree. The first diagnostic control query used the bare test name. The corrected query reads the test tuple.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks numeric equality with a float, missing and non-tuple cells, an error payload, a tagged pair and both predicate results. Public calls exercise parsing and flattening. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
