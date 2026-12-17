# Part 2519 — Track callback arguments across recursive list construction

Base c83bf99d96d81990548c35a6642f127870ebff70. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 1e5c598b29d15ada7e4818a68876d03c7f990748724d9040d8916531f1733603. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-callback/report.json) | 0 | 8 | 0 | 0 | 47.546 |
| [Candidates](package/byte-check.json) | 0 | 8 | 0 | 0 | 50.968 |
| [Focused controls](controls/byte-check.json) | 18 | 0 | 0 | 0 | 31.121 |

18 of 26 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a cons test, get_list, call_fun or call_fun2 and put_list in one function. One candidate worker and two control workers. Source and output directories were separate. The parent and candidate were both compiled for this list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 592 to 593 of 1248. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 1 complete function now agree in the eight-module scope. Four generated-only keys are listed separately from the reference denominator.

Decompose a nonempty cell after placing its frame. Save only its tail and the captured argument. Exchange registers when the head is the function and reuse the result slot before recursion. Require an unexported helper, exact restoration of the capture and a unique caller with an unmodified unary lambda to specialize the call. Keep unknown call targets dynamic.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) include the original failing test and the expanded regression. 69/69 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a third slot and lacked the known lambda annotation. The first candidate lost an existing direct call in the demo init mapper and rewrote the exchange in the reverse application. Preserve direct zero-capture targets and keep callback argument cycles out of both list reload passes. A closed source proof now requires a proper list of unary functions on every incoming path. The extended fixture checks those cases.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers two callback positions, captured closures, callback order before bad_generator, badfun, badarity and the empty case. All eight module pairs executed module_info/1. Four also exercised syntax export attributes, formatting, mask expansion and an in-memory zip round trip. GUI and network operations were not tested. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
