# Part 2518 — Defer total list constructors across recursive mapping

Base c9f9e8f694c3492de377cebff087b3b7de30fa7c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 3ea7808592b0d5d52e5614e3189033358a9e6181c21c630fb5e55bfa8ced0aac. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-spine/report.json) | 0 | 6 | 0 | 0 | 64.864 |
| [Candidates](package/byte-check.json) | 0 | 6 | 0 | 0 | 41.427 |
| [Focused controls](controls/byte-check.json) | 7 | 0 | 0 | 0 | 4.095 |

7 of 13 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a list comprehension with get_list, a cons test, a call and at least three cons cells. One candidate worker and two control workers. Source and output directories were separate. The parent and candidate were both compiled for this list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 478 to 506 of 1377. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 28 complete functions now agree in the six-module scope. Twelve generated-only keys are listed separately from the reference denominator.

Delay a pure list prefix and its enclosing result until both calls have returned. Preserve capture lifetime across recursion only when the constructor still needs it. Rematerialize a proven constant at the recursive edge or trim the dead input before the recursive call. Share the slot transfer with guarded list results. Preserve bad_generator on an invalid source.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 90/90 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent constructed the prefix before evaluating the mapper and used an extra frame slot.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers an open context, nested prefix, closed constant, improper tail and side effects before failure. The release pairs exercised encode_message/2 with one, two, three and wrapped action replies and invalid input. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
