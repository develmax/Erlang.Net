# Part 2461 — Schedule a chain of mapped calls on shared projected fields

Base 6aa81acaad59f09fca86170d9c3037b3e096d342. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 f0231702072c1b721673d7df00df7a398b8fa1dd083b57ba5777319a7056eec4. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 17.125 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 18.244 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 7.195 |

13 of 36 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects functions with arity and value dispatch, closure construction and cons cells. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) stayed at 414 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The five-element tuple partition in to_xml/3 matches after rebasing its internal labels. The complete function still differs.

Compute field demand across tags. Keep the remaining projections and context across calls. Recycle argument slots in order of last use, then build tagged lists and the containing product after all effects.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 38/38 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a shared 15-slot frame across calls on mutually exclusive alternatives.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture covers shared arguments, an optional field, failed generators and effect order. Windows ERTS exercises map fields, definitions with and without a type and local declarations. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
