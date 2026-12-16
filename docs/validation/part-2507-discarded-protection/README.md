# Part 2507 — Release the exception tag before consuming surviving record fields

Base 15def71e7b0f81d70b66b1a8dc4ea6f2a300a6f7. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c7aa9531866240fcd1e5ff6c9ef488621c491178a1c6ad35fef3d69512e199f6. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.883 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.096 |
| [Focused controls](controls/byte-check.json) | 230 | 0 | 0 | 0 | 220.206 |

234 of 254 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects try, try_end and try_case or tuple construction with a record update. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 485 to 486 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. terminate/2 now matches in the normalized comparison.

Use try_end on the normal edge and try_case on the exceptional edge when the discarded result needs no EXIT tuple. Check record tag and width before the frame. Extract only continuation arguments into Y, consume the protected field through X and trim the frame after the join. Keep ordinary catch handling for observed values. Retain proven tuple tag and width after successful construction as long as the binding still refers to its slot.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 91/91 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent constructed an unused catch result, kept the whole record and an unrelated argument in the frame and missed the post-handler trim. An initial parent test build used the outdated preceding test assertion. The corrected host reproduced this separate failure. In the first preview, the extra join label shifted an absolute call_fun2 target from 77 to 78. Local disassembly identified an independent redundant badrecord edge following construction in init/1. The second preview covered tuple expressions but missed record construction nodes. Propagating the same tuple proof for the explicit record representation removes that edge and restores the original closure label.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Paired ERTS calls check success, failure, a retained effect, an invalid tag and observed exits. Both public terminate calls reject the invalid state and reach the second effect despite an invalid first receiver. Neither probe opens a window. Successful updates on freshly constructed records and badrecord on unknown inputs are checked separately. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
