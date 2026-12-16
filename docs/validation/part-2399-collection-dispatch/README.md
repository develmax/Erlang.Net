# Part 2399 — Place closure frames after disjoint collection tests

Base bc49cbe3740c3f94f3dd6debf07c5a245f25ae92. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c60dafba8faf5d78a504571b89194bb8f7aa9dc0f1720158e44724144b2958d3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 17.894 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 17.505 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 4.824 |

46 of 51 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects closure creation with an external tail call and either map projection or a cons test. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1583 to 1584 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). display_report/1 now agrees.

Group disjoint map and cons rows before allocating. Keep the original subject live on suffix and map failures. Delay allocation until the predicate closure and share its heap check with the frame. Use the boolean result contract of lists:all/2 and check captures before selecting the plan.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 21/21 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated ahead of both collection tests and split the literal tail into additional tests. The first local checksum refresh selected the previous source. Three admission checks detected the missing update. See [original failure](initial/initial-admission/source-admission.json). Reusing the existing output path was refused. Refreshing the changed source and its dependent pins and writing [fresh admission](source-admission-recovered.json) passed.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers recursive projection, the literal tail, both predicate exits, an improper list, the default and effects. Public calls exercise three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
