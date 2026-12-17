# Part 2524 — Carry list results across private generator call sites

Base ae3fe750df8557144fcecf3ec8ebb850281c2ddd. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 37eb73e232b9109aa1f9996434ba371c9d1d6737edb2100ec57441c0fac3b713. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 16 | 0 | 0 | 76.368 |
| [Candidates](package/byte-check.json) | 0 | 16 | 0 | 0 | 75.774 |
| [Focused controls](controls/byte-check.json) | 142 | 0 | 0 | 0 | 122.091 |

142 of 158 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a list comprehension helper with a cons test, put_list and a local call. One candidate worker and two control workers. Source and output directories were separate. Parent disassembly, comparison and paired execution were reused from Part 2523 with identical inputs. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 985 to 990 of 2280. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 5 complete functions now agree in the sixteen-module scope. 75 generated-only keys are listed separately from the reference denominator.

Use the shared return analysis to prove a nil-terminated spine on every input to a private mapper. Recognize successful unary list producers and resolved conversions. Preserve the producer call, exceptional edges and element types. Never infer proper elements from a proper outer spine. Leave mixed callers and public inputs open.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) include the original failing case and the expanded regression. 111/111 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a nil test and bad_generator on a successful reverse call forwarded by a private function. The first candidate missed the closed mapper representation and the fixture still failed. Both representations now request the same proof. The expanded fixture also exercises tuple and binary conversions, map keys and reverse/2 with an improper suffix. One of 109 tests expected a nil test on an untyped collection. The pinned closure_site and generated loop both omit is_nil on reverse/1 success and keep is_tuple and test_arity. Assert all three properties and retain the nil test on an open generator. Both ERTS runs returned [3,2] in the probe, correcting its initial [2,3] expectation. Rebuilt the test host and reran the failed case plus the two pending cases, retaining 108 passes on the same compiler.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers a private relay, a mixed relay, empty input, an improper element, a failed producer and public failure cases. All sixteen module pairs executed module_info/1. Five also exercised validation of an empty module, list tag extraction, Mnesia status, BEAM digest computation and syntax trees. GUI and network operations were not tested. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
