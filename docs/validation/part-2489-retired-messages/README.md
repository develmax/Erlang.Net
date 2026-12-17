# Part 2489 — Retire the message input after constructing a terminal send

Base 76d9dfbaa0075bb0d04bc7d33f4ee108604170ae. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 d914473a87daf6b110562bd0666b63e3c98374de93eb5ae3bb6d4e91260665e5. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.04 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 19.764 |
| [Focused controls](controls/byte-check.json) | 45 | 0 | 0 | 0 | 14.889 |

49 of 69 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a tuple constructor, send and a stack frame. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 463 to 464 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. set_val/4 now matches in the normalized comparison.

Allow a slot used in the tuple itself to be retired after its last read. Require a single owned frame, a separate recipient and an uninterrupted send followed by a constant or last-slot return. Keep the final slot only when it is returned. Construct into X1 and release the roots only after loading the recipient. Retain the return address.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 17/17 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The report generator initially transposed the control and prior cohort counts in a precondition. Checked both against the saved independent byte results and corrected the template before recording this report. The parent stored the newly constructed message back over its last consumed input, reloaded it and kept the whole frame through send.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises send, payload, evaluation order, a bad destination and a live value after send. Windows ERTS checks code change and invalid input without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
