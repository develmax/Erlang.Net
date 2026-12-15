# Part 2390 — Share monitor exits while retaining independently queued replies

Base ef1844d89280446e0990dd1b3aad3ac54f5e12ee. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 298e212e7fc25c60984ac65f2f19d4d2da9b5495f5bd95b219a2945b381a56c3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 42 | 6 | 0 | 0 | 18.401 |
| [Candidates](package/byte-check.json) | 42 | 6 | 0 | 0 | 18.399 |
| [Focused controls](controls/byte-check.json) | 17 | 0 | 0 | 0 | 6.897 |

59 of 65 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a receive loop with either marker reservation and trim or a call and a value selection. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1572 to 1573 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). test_progress/4 now agrees.

Trace guarded pid arguments backwards through local calls. Use finite entry and return sets to remove redundant atom tests. Bind the monitor marker but keep scanning earlier messages for independent replies. Share the exit after the correlated tuple tests and keep the monitor across demonitor and trim.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 21/21 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent emitted duplicate message removal paths and retained the frame through the release call. The [first attempt](initial/initial-probe.log) still lacked a finite state proof. Include all receive results and the timeout body in the atom union.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks prequeued replies, selective skipping, both sends, monitor disposal, a dead process at each stage and a failed pid guard. The preloaded smoke checks a missing module, invalid arguments and a pending lambda. It does not force a purge of an active process. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
