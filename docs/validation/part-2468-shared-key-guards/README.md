# Part 2468 — Share nested tuple tests and delay projections through guard failure

Base 52543e96ae59bbb8a54c528c9ef9ebdeeabc12a9. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d89d76bf3f6fab48a72244cbf2a4b963d922ff8fffdbb92331b40e0714aa4513. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.985 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.283 |
| [Focused controls](controls/byte-check.json) | 61 | 0 | 0 | 0 | 122.976 |

63 of 85 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tagged tuple and exact tests with a case failure and a framed external tail, or short list construction with atom selection and a swap. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 427 to 429 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). replace_val/3 '-do_parse_config/2-fun-0-'/2 now match in the normalized comparison.

Group disjoint atoms and tuple rows, retain the original value up to the final shape test and use the exact equality edge for the unchanged result. Keep both fold arguments live on failure and use a sorted atom selection followed by ordered tail moves.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 33/33 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated nested tests and saved the accumulator before it knew which row would run.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks duplicate keys, numeric exactness, missing keys, bad lists, nested arity mismatch, rejection and fallback for both a closure and an ordinary function. Windows ERTS checks replacement and configuration options. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
