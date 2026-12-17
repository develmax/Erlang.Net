# Part 2437 — Preserve the delayed reason through a selective receive and discarded apply

Base da6b0811eaf4a68f6961a77189d7dbdc5434d048. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 34d170e579eb2ebdfe0f04bc4063f3d6c23200725bbf16c7d6b51d5933202560. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 16.807 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 17.107 |
| [Focused controls](controls/byte-check.json) | 16 | 0 | 0 | 0 | 6.329 |

63 of 64 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects mailbox scan and send. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1647 to 1648 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). loop_it/4 now matches in the normalized comparison.

Share the parent and child comparisons and prove the reason retained on each edge. Leave unmatched messages in the nested wait. Clear dead references before dynamic calls and join success and exception paths before exit.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated nine slots and retained unnecessary state through the protected calls.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check an ignored message, request and reply, three distinct terminal reasons, selective skipping and the ignored callback exception. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
