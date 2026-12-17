# Part 2509 — Walk short-circuit guards iteratively and merge exact integer alternatives

The [separate inventory at Part 2507](census/README.md) verified 854 whole-file matches, 510 differences, one source rejection and one process failure.

Base ae65a70abd32db1cce5e98df7c6f18f9cff2be4a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 5d084c3695ed87d80981c5fce318395c72472c6254f3630f03a9f48a43910ab1. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 23.468 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 16.893 |
| [Recovered json](recover-json/byte-check.json) | 0 | 1 | 0 | 0 | 8.526 |
| [Focused controls](controls/byte-check.json) | 595 | 0 | 0 | 0 | 305.715 |

599 of 620 whole files agree. The additional json comparison recovered one worker failure. No file gains or losses. The [control filter](controls.eval.txt) selects a select_val instruction. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) remained at 488 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. The previous json worker crash is fixed. The 112-way run/1 selection table matches OTP. An initial report assertion compared all selections in the fixture and failed. The separate step/2 behavior control still lacks two boolean selections. See the retained disassemblies. json still differs as a whole file.

Follow the right spine in a private environment without recursive stack growth. Preserve the skipped path, unreachable evaluated operands and nonboolean results. Collect only total exact comparisons on one bound integer selector. Keep general guards and entry guards on the same table builder and reject mixed targets or repeated values.

[Parent failure](initial/parent-focused.log) and [selected tests](combined-tests.json) use the same test host. 16/16 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent ran out of stack during private entry inference. A first version removed the overflow but missed a multi-clause selection. The initial fixture used a reserved keyword and was corrected before the compiler comparison.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated guard fixture checks exact integers against floats, both ends of a long selection, short-circuit evaluation, a nonboolean value and a map fallback. The two json images encode integers, atoms, plain and escaped ASCII, and decode strings and mixed lists. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
