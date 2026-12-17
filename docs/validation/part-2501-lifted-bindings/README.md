# Part 2501 — Use the Core binding order of anonymous function parameters in single continuation frames

Base 9b62776d4d533515aa7b8f9d2fb491f6371c9f82. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 2d9d37f03f73d8c77649238cd9543d47c1902c18386cbcbaa17b65020e078483. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.832 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.111 |
| [Focused controls](controls/byte-check.json) | 273 | 0 | 0 | 0 | 240.76 |

277 of 297 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects allocation, move, local call and framed external tail. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 478 to 479 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. '-create_buttons/2-fun-5-'/3 now matches in the normalized comparison.

When only formal parameters of an ordinary lifted fun survive the nested call, use ascending input positions for tied last uses. v3_core creates those parameters in reverse order. reserve_yregs sorts the variables and reverses the slot numbering. Keep existing handling for captures, destructuring, additional continuations and ordinary functions.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 50/50 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent sorted lifted parameters by descending input position, like arguments of ordinary top-level functions. Changing the early call-chain allocator alone left the generated registers unchanged. The late pass now requires a complete permutation of independent saved formals and a single use of each across one call.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover two placements of the nested result, duplicate keys, an empty collection, a non-map failure and an ordinary function control. Public callbacks cover code change, termination and an invalid event. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
