# Part 2422 — Emit lifted closures before their nested generator definitions

Base e453fccbd5cbde703542b25bf073eea1c9673cbb. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ceb26a6d4dd1690a61beef9154a9264303aa08f37b8071777ce6b91d63c7445d. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 45 | 3 | 0 | 0 | 17.663 |
| [Candidates](package/byte-check.json) | 46 | 2 | 0 | 0 | 17.919 |
| [Focused controls](controls/byte-check.json) | 43 | 0 | 0 | 0 | 156.654 |

89 of 91 whole files agree. New whole-file match for ct_conn_log_h.beam, 17088 bytes, SHA-256 118ac69ceb5c977ba5487049a443c68148dd6cebe4f19f318c9d0de48a68a022. No file losses. The [control filter](controls.eval.txt) selects a closure, external calls and at least two list helpers. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1616 to 1616 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). The order change is only visible before normalization. Both original and generated function orders are in initial/order-diagnostic.log.

Schedule the owning callback and both generators in reverse queue order. Keep Core names, ordinals and captures unchanged. Physical labels and atom indices now follow definition order.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The previous file had the right length and all normalized functions matched, but the callback followed both generators. The two-fixture probe reproduced reversed ordering for both owners. The layout tool inserted a blank line before the local function and the selected tests were rebuilt.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Two independent callbacks use a different nested tuple path and exercise failure on an invalid generator source, skipped rows and ordered side effects. Public events verify formatted output, returned state and file updates. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
