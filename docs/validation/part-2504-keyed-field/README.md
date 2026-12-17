# Part 2504 — Share pair key tests and defer the frame to the converting branch

Base b017794e6078cf9b24ea0ab1f0a344e747007182. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 82ce25d097ae18250115348b850bad981e75b0453e7065ed0d795bfba55d53a3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 19.44 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 18.358 |
| [Focused controls](controls/byte-check.json) | 20 | 0 | 0 | 0 | 10.695 |

24 of 44 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a literal selection, tuple read, atom guard and allocation. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 481 to 482 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. transform/1 now matches in the normalized comparison.

Read the common two fields once. Dispatch literal atoms by Erlang atom order, with the original pair live in X0 for the final identity guard or a function-clause failure. Allocate only when a unary conversion must preserve the second element. Reject duplicate tags, repeated variables, additional guards and nonidentity last results.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 41/41 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent placed the frame before literal discrimination and repeated the value read in each branch. The first preview reversed the source and destination of the payload spill. The second preview still used deallocate 0 instead of the allocated width. The permanent case checks both the live count and deallocation width.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls cover known and unknown atoms, list keys, rejected types and arities and a reversed result control. Loopback HTTP header probes cover built-in, custom atom and list headers with both protocol versions and connection modes. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
