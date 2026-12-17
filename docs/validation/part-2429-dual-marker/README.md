# Part 2429 — Track independent monitor and reply references across receive exits

Base 5ae087c3c4d7e9023deca5363115e275a68fdc21. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 249f7c7ef56c4c16d72c1eeaff574cf7144d419c5946b8e86b78b8d57810e43f. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 47 | 1 | 0 | 0 | 17.515 |
| [Candidates](package/byte-check.json) | 47 | 1 | 0 | 0 | 16.775 |
| [Focused controls](controls/byte-check.json) | 3 | 0 | 0 | 0 | 4.51 |

50 of 51 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects marker binding and removal, receive and trim. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1635 to 1636 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). call/2 now matches in the normalized comparison.

Reserve the monitor marker before invoking monitor/2. Never advance the scan to that marker for a reply keyed by an earlier reference. Clear the marker on both exits, keeping the reply tuple live through demonitor.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The previous emitter did not reserve or clear the marker. A first pass still emitted a source line for non-failing make_ref/0 before the reserve. Emit the proven BIF directly.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both isolated processes respond to requests and exercise the dead process path. The independent fixture preserves unrelated messages and checks for stray DOWN notifications after cancellation. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
