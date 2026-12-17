# Part 2480 — Restore carried mapping inputs according to their live intervals

Base a416c45a793fbd56ec08a89557950d47ba906b66. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8fc9254a79f49bf6ccb09ba36ad77e9e3c5a09a78a978e48334a47cc9bf9501b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 19.808 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 18.133 |
| [Focused controls](controls/byte-check.json) | 165 | 0 | 0 | 0 | 233.796 |

169 of 189 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects recursive list consumption, trim and a subsequent cons. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 452 to 454 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). body/4 selective_decode1/2 now match in the normalized comparison.

Prove the head and recursive calls forward identical leading parameters. Exchange X0 with the last input for a single carried argument. With additional arguments save that input in a temporary and restore it after the trim. Keep the error row on malformed tails. Only omit the nil check on a proven proper list path.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 53/53 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a separate slot for the result on a checked list and exchanged registers prematurely on wider calls.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks two to five arguments, improper tails, side effects, ordinary failure and a separate rejection handler. Windows ERTS checks HTTP dispatch and selective decoding errors without external I/O. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
