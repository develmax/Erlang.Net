# Part 2450 — Share tuple projections by arity after an effectful producer

Base d2847a896a33beb42a3e1edd600eaec142107978. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 c0a9052a0650cdfa710f93f7a3a629043efe5b8c83b1fcfa01c1f3597c7afe86. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 21.813 |
| [Candidates](package/byte-check.json) | 0 | 24 | 0 | 0 | 17.966 |
| [Focused controls](controls/byte-check.json) | 38 | 0 | 0 | 0 | 66.486 |

38 of 62 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tuple arity dispatch with list construction and local tail calls. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 400 to 401 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). parse_event/2 now matches in the normalized comparison.

Keep the arguments across the producer. Share field loads before dispatch for disjoint tags at the same width. Sink projections for single rows, construct tail lists in their target register and reuse matched pairs in pure products. Trim the saved frame after its last read on failure.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 35/35 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The initial preview hit CS0136 for a shadowed local. Renaming the reused product fixed compilation. The parent allocated four slots for two live inputs and lost the match identity of a rebuilt pair.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The two images exercise the record shortcut, all routed tuple widths, both timestamp forms, field order, list lengths, reused pairs and fallback effects. Wrong tags and non-tuples take the fallback. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
