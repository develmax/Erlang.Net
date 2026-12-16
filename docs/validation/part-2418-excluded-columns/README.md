# Part 2418 — Carry guard exclusions into tuple continuations

Base 8b61f09c87f3067059699be1514e9d29f9921292. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 91ddacc09d4a0431a51a8e0a30e94d4e43cb9d8e5db6614caf54922c249daa53. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.181 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.098 |
| [Focused controls](controls/byte-check.json) | 1 | 0 | 0 | 0 | 4.304 |

46 of 49 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects arity five, selection, tuple extraction, trim, list construction and local plus external calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1612 to 1613 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). write_error/5 now matches in the normalized comparison.

On a proven fixed-width selector, exclude the accepted atom set on the other edge. Remove the dead second column and delay the record read until after dispatch. Reuse dead slots for ordered calls and compact the frame before the final result.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 54/54 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained unreachable choices, repeated the arity test and allocated eight slots for five live values.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. A fixture changes both tag values and the local tail, checks success, missing keys, an invalid input and both excluded tags. A separate compiler case keeps a reachable guard. Public events verify formatted error output. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
