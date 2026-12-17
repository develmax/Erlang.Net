# Part 2464 — Retain both bounds of closed integer arguments at arithmetic calls

Base 38466ea94c95e005f6e93a96f215f11c10447df0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8cd4d8123335990008763d4d1a83086d2c6a58f95127f9c9ec4de70785113a58. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 22.087 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 22.946 |
| [Focused controls](controls/byte-check.json) | 20 | 0 | 0 | 0 | 106.901 |

22 of 44 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short arithmetic bodies with local tail calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 419 to 420 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). create_flex_panel/2 now matches in the normalized comparison.

Use the closed local call graph to recover both endpoints before emitting typed operands. Preserve the existing widened proof when a nonconstant site prevents exact bounds. Keep exported and escaped functions unrefined.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 12/12 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained only a lower bound for private calls from integer literals.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct finite bounds on addition and subtraction, exported and escaped parameters, floating input and a failing arithmetic operation. The release module ran its code-change and termination callbacks without a graphical session. The private UI function was compared by disassembly only. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
