# Part 2473 — Partition guarded record updates by key and place frames in effectful branches

Base 3351c4f160146666ecdecad0d9b45b2a31af2585. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 bb02c6930a26b643b4634d4a2713640e40dcce57d5ebf43904910e4e4916229e. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 2 | 22 | 0 | 0 | 17.007 |
| [Candidates](package/byte-check.json) | 3 | 21 | 0 | 0 | 20.727 |
| [Focused controls](controls/byte-check.json) | 52 | 0 | 0 | 0 | 285.527 |

55 of 76 whole files agree. Gained tftp_lib.beam, 19184 bytes, SHA-256 8b4f191e428e45b27d6934a288262677a23de931ec81a23fa830222e988be9c4. No losses. The [control filter](controls.eval.txt) selects record update and key selection with a list projection, plus the [binary and recursion controls](initial/scan-controls.eval.txt). One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 434 to 435 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). do_parse_config/2 now matches in the normalized comparison.

Group disjoint literal keys around variable clauses. Check a record once per reachable list edge, keep the input pair for rejection, and propagate guard facts to update_record. Schedule closed folds, conversions, tagged replies and the shared terminal update using live record projections.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 32/32 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent placed nine slots before inspecting the list head and retained a chain of equality tests for disjoint keys. The [first build](initial/failed-compile.log) hit CS7036 after separating tuple and arity failure edges. Pass the end of the arity group to the initial type test. The [first comparison](initial/initial-package/delta.json) left the function unchanged. The parsed tree uses GuardAlternatives for semicolon-separated tests in both the selector and the terminal branch. Accept this representation only after proving the values and the guard truth table. A [second comparison](initial/guard-package/differences.tsv) isolated one projection moved across a list test. Mark that projection as part of the live prefix for the successful frame through the existing frameEntryTupleReads mechanism. With all 24 functions equal the [whole file](initial/type-package/report.json) still differed in Type. Retain the proven binary unit at the empty test because every incoming seed is binary and every back edge consumes whole bytes. The [type regression](initial/unit-focused.json) checks the referenced operand directly.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct aliases, numeric exactness, malformed lists, repeated keys and invalid records. Windows ERTS checks valid options, rejection, limits, debug values, pair replacement, UDP option folds and callback configuration. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
