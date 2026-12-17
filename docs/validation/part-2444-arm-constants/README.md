# Part 2444 — Propagate fresh branch literals across ordered calls without allocating stack slots

Base 2731feaa7a29b52e746aab8d2f2bfbf7043acc9d. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 932ebd401dcbcd0818e2ad82be806021034adae8599f0ca6e196ea19d45656e8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 18.523 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 29.52 |
| [Focused controls](controls/byte-check.json) | 29 | 0 | 0 | 0 | 18.928 |

29 of 53 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects short frames with exact comparisons and three external calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 391 to 392 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). ensure_started/0 now matches in the normalized comparison.

Allow terminal case selectors that cannot bind an arm variable. Propagate fresh values through literal arguments without reordering calls. Fall back on an existing binding, a repeated pattern, a dynamic operation or a nonconstant read.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 7/7 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The [first correction](recovery/initial-focused-single.log) failed beam_record_details_probe. Folding a pure result after a call selector obscured record lowering. Keep the existing pure-result and nested-case rules for bound variable selectors. The first build passed 23 of 24 selected cases, matched 29 controls and left 24 files different. Recheck only the failing test and related case and binding tests with the corrected compiler. Admission required a fresh output path. The [error](recovery/initial-preflight.log) and first report are preserved. The parent spilled a fresh tuple to Y0 and rebuilt a dependent tuple after a discarded call.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks ordered calls, later reads of an earlier tuple, the skipped alternative and both earlier and repeated matches. Fresh Windows VMs check the DETS lazy supervisor and server startup and reuse via pid2name/1 and all/0. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
