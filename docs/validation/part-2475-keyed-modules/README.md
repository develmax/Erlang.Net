# Part 2475 — Sink tuple payload reads into the dynamic tail of keyed list scans

Base 6581b0a87bc8fd25142d77e84dd15ba92ed0d1a8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 823ce7d808ae85ddfd6740266f4eb0fd01ee0456acd03a83562e9a4157b99b8c. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 3 | 21 | 0 | 0 | 17.047 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.295 |
| [Focused controls](controls/byte-check.json) | 23 | 0 | 0 | 0 | 13.482 |

27 of 47 whole files agree. Gained trace.beam, 24792 bytes, SHA-256 19dcebfcbc688afb0c89cb9945549e2980b8bc7100d7fa9993e7c0fa5b1df5ac. No losses. The [control filter](controls.eval.txt) selects a dynamic tail call with tuple projection. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 444 to 445 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). ensure_tracer_module_loaded/2 now matches in the normalized comparison.

Track the complete set of literal atom seeds and prove both recursive edges. Substitute a singleton key only on closed entries. Compare an unknown key exactly, overwrite the consumed list with its tail and defer payload projection until the receiver call. Retain the source location of the uncovered case.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 47/47 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent read the payload before querying the receiver, kept the obsolete list register and spilled the self result.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks distinct and unknown keys, non-atom receivers, improper tails, exact numeric equality and the self argument of a missing callback. Windows ERTS checks setup failure before the protected call, skipping already loaded receivers, session teardown and inherited error metadata. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
