# Part 2412 — Defer tuple projections until their consumer calls

Base a8716f109029aef4ef5570c2f25bd744b03f7a49. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 6ac3be00a241a846e28ce7031fa0dc39d777f867a4604fb4d68d58a456bbd7ec. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.935 |
| [Candidates](package/byte-check.json) | 45 | 3 | 0 | 0 | 17.9 |
| [Focused controls](controls/byte-check.json) | 75 | 0 | 0 | 0 | 238.399 |

120 of 123 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects at least five field extractions, allocation, swap, a local call and list construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1605 to 1607 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). Both aggregate consumers now agree.

Use the outer pair proof only on closed call edges. Check both nested shapes, defer projections to consumers and reuse aggregate slots at their last read. Preserve left-to-right evaluation and any initial append.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 78/78 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent repeated the outer tuple guard on proven entries and saved fields before their first uses. The first preview matched the slot plan but moved a guard between the two entry reads. Registering the retained projection with the existing sibling scheduler prevents that reorder.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks both arities, unproven public calls, invalid inner shapes and a throwing consumer. Public handle_event calls exercise both header layouts through an Erlang IO server and verify the emitted text shape. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
