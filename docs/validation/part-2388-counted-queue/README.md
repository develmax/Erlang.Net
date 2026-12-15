# Part 2388 — Schedule counted queue updates using field bounds and fresh records

Base 79384d1977a7e4620af4f27213fb557edb15d57b. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 ecce0031e1dbdf44f176025ff5cd943bf5b868fed8f76a8905531888b8796112. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 21.033 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 21.871 |
| [Focused controls](controls/byte-check.json) | 23 | 0 | 0 | 0 | 97.452 |

65 of 71 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects record updates with swap and list construction or trimmed tuple constructors with an ordering test and local tail call. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1567 to 1570 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). check_proc_code/4, cpc_sched_kill/2 and cpc_sched_kill_waiting/1 now agree.

Construct records in slots freed by their field reads. Carry a clamped upper bound through private calls. Split the immediate and deferred queue paths before allocation, then update a fresh tuple in place only after verifying its origin and uses.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 47/47 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a redundant initialization slot and rechecked private record arguments.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks empty queues, limits above and below the threshold, waiting items, callbacks and local monitor references. The preloaded smoke checks a missing module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
