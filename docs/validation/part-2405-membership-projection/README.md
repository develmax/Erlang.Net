# Part 2405 — Project tuple fields directly for proven boolean membership filters

Base c02c56c5c32f88837a9c4c94e2497117808fd94a. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e1c97229609376adf2447fd084fd874d635c5cb66b529554a1f83ce68ee5b1f9. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 44 | 4 | 0 | 0 | 17.266 |
| [Candidates](package/byte-check.json) | 44 | 4 | 0 | 0 | 18.16 |
| [Focused controls](controls/byte-check.json) | 68 | 0 | 0 | 0 | 229.716 |

112 of 116 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple extraction and arity check, list decomposition and construction, and trim. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1596 to 1597 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The imports/2 generator now agrees.

Recognize the boolean result of lists:member/2 on normal return. Check the tuple before allocating, project the result to the stack and the predicate argument to X1. Skip the row on false and keep the generic bad_filter path for calls with unknown results.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 17/17 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled the predicate result and emitted a redundant bad_filter branch. The initial preview failed with CS0111 because an unrelated method already used the proposed name. The next build exposed CS0119 from a method shadowing Pattern. Renaming the helper and qualifying the type resolved both errors. The first control filter looked for a standalone arity opcode and found no modules. Reading the nested test operand selected the documented controls before comparison.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks both filter outcomes, skipped shapes, empty and invalid sources, a malformed membership argument and a nonboolean result of a different call. Public calls cover codec and flatten with and without inheritance. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
