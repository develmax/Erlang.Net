# Part 2431 — Delay record queue reads and share guarded callback failures

Base cc4e6e1e99dc672c2eaa5ab416a1b728804f9918. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 4f897a3e10367e4ee07b7ad3a6ba0e1bedb70f532ea1cf37151e25201730bceb. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.317 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.452 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 7.219 |

53 of 54 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects send, trim, record update and tuple projection. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1639 to 1642 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). get_child_i/3 prep_stop/2 relay_to_group_leader/2 now match in the normalized comparison. The initial preview missed prep_stop because staged nested lists rejected variable heads. Use the existing guarded self and variable operand reader.

Use closed record input proofs before projecting the destination. Delay the queued tail until the live send finishes. Keep the unmodified state on rejected sends. Share the caught tag and stage nested tuple fields before materializing the report list.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent spilled fields in advance and tested the same catch tag twice.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Compare successful, missing and failed methods including the exact report, a registered fallback, a live and dead recipient. Check both public request paths with separate VM images. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
