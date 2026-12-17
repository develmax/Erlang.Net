# Part 2523 — Keep generator locations through external calls and terminal block removal

Base ad6ea8e6a350afcbba36e3242e8fbd5abf099152. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ef782819e1471584aee397df3a5d5382e8074f33802ab2e0605a3ee8f3deea1d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 16 | 0 | 0 | 75.533 |
| [Candidates](package/byte-check.json) | 0 | 16 | 0 | 0 | 76.368 |
| [Focused controls](controls/byte-check.json) | 135 | 0 | 0 | 0 | 120.434 |

135 of 151 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a list comprehension helper with a cons test, put_list, a local call and either an external call or a swap. One candidate worker and two control workers. Source and output directories were separate. Parent disassembly, comparison and paired execution were reused from Part 2522 with identical inputs. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 976 to 985 of 2280. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 9 complete functions now agree in the sixteen-module scope. 75 generated-only keys are listed separately from the reference denominator.

Restore the generator location for recursion after a statically resolved unary call. Preserve exceptional calls and arguments. During label cleanup, remove an unreferenced terminal tail call and its private line only after a non-fallthrough predecessor at the next function boundary. Preserve interior line dependencies and label targets.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 58/58 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained the terminal failure block when a source line preceded its tail call and restored the source location too late for recursion.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. All four normalized loop bodies agree after removing path metadata. The isolated fixture covers external reverse and sort calls, proper and open inputs, improper tails and failing mapped calls. All sixteen module pairs executed module_info/1. Five also exercised validation of an empty module, list tag extraction, Mnesia status, BEAM digest computation and syntax trees. GUI and network operations were not tested. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
