# Part 2417 — Fold closed atom alternatives before placing projection frames

Base ff8e435e610df1c6c1a4356e7beedf032c0b88ee. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 68aebf94d246d44f66cb3884925e28758e9e2b515a6486fefd73a25263796c4a. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.549 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.181 |
| [Focused controls](controls/byte-check.json) | 13 | 0 | 0 | 0 | 9.711 |

58 of 61 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects arity three, tuple projection, local and external calls, list construction and frame initialization. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1611 to 1612 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). format_title/3 now matches in the normalized comparison.

Require a proven record and a complete pair of entry atoms. Compare the higher atom first, allocate separately per edge and delay the pure field read across both calls. Open inputs retain the fallback.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 24/24 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent tested the first selector twice and retained the projected field in an extra slot.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture reverses the relative atom order and checks unexpected modes and malformed records on an exported version. Public IO events exercise both presentation paths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
