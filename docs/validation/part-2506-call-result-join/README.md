# Part 2506 — Share a result register across selected calls with a single consumer

Base f55bf339d427af17b5a7a25357ae4693a0b77487. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 9b61b7d767929dc0d02c01652ef15dd2471c0e5d0903bf07d87124fb341b8462. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 16.81 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.883 |
| [Focused controls](controls/byte-check.json) | 25 | 0 | 0 | 0 | 44.439 |

29 of 49 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects atom dispatch, root clearing, a jump, case failure and a framed external tail. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 484 to 485 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. authenticate_outgoing/5 now matches in the normalized comparison.

Derive the frame from all branch inputs surviving the selector. Sort reloads by Y slot while keeping the final X0 move last. Clear every defined slot dead at the call including unused sibling inputs. Forward each result through X0 and attribute the rejecting edge to the case keyword. Decline already bound results and known exhaustive boolean producers.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) include the original fixture failure. The first negative assertion expected equality while the existing rejection path uses exact inequality followed by badmatch. The corrected test requires both instructions and compares the case failure line against the line immediately preceding dispatch. Only the failed test was repeated after rebuilding the test host. The separately scheduled whole-module tests also passed. 35/35 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent left sibling-only roots live, sorted some reloads by destination and reported the last branch line on a rejected selector.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both ERTS images exercise four ordinary calls, a rejected selector including the source line and a repeated variable mismatch. The public probe decodes a locally encoded SNMP message and checks the unsupported level path in an isolated VM. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
