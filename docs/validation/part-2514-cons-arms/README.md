# Part 2514 — Share the cons decision before assigning continuation slots

Base 76322327098c21074d8fca24e88e63493f3aee99. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 da37ce7c5b8c528585fcebf9076f049ac1f2c394e56129eedcbd28c34ab34b20. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 6 | 0 | 0 | 40.912 |
| [Candidates](package/byte-check.json) | 0 | 6 | 0 | 0 | 40.913 |
| [Focused controls](controls/byte-check.json) | 269 | 0 | 0 | 0 | 253.434 |

269 of 275 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a nonempty-list test, get_list, put_list and call in one function. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 463 to 478 of 1377. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 15 complete functions now agree across all six modules. Twelve generated-only keys are listed separately from the reference denominator.

Select the cons before the disjoint tuple and nil paths. A singleton check reads both fields once into X. Without that check the list can split directly into X and Y. Keep the context only across the call that clobbers it. When every closed incoming path proves the same literal, exchange the tail with the first result and materialize the context again.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 101/101 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent stored the selector in an entry frame and decomposed it twice. The initial preview build had a pattern type ambiguity and a shadowed name. Explicit pattern discard and distinct names fixed the build. The compact encoders still save the context for the action reply continuation.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers improper lists, argument order, constant and unknown contexts, bad tags and empty input. Each release pair executed encode_message/2 with singleton and repeated action replies, tagged reentry and malformed input. OTP v1 and v2 require an error descriptor for this empty command list. Both parent and oracle rejected the initial v3-only record shape. The corrected input repeats just those four pairs. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
