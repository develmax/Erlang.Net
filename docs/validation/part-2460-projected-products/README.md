# Part 2460 — Place product frames after selecting the record tag

Base e33ede81a18477ee7dbb0cce3e3d1eb2666c872b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e2187d2eec5cb25bb170ab190a77115ef90fcd4e88be6ec297d41ece45ac0fbb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 25.939 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 17.125 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 7.03 |

13 of 36 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions with arity and value dispatch, closure construction and cons cells. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) stayed at 414 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The three-element tuple partition in to_xml/3 matches after rebasing its internal labels. The complete function still differs.

Keep the common tuple projections live through tag dispatch. Reuse the terminal case planner for flat leaves. Delay closure creation until the consuming call, then recycle dead fields and trim the continuation. Keep the nested record retry on its own edge.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 38/38 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent split the tag table early and allocated a shared 15-slot frame for the residual alternatives.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers direct and mapped calls, nested record success and fallback, errors and effect ordering. Windows ERTS checks argument names, lists, unions, tuples and a local definition. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
