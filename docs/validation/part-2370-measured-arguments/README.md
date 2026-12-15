# Part 2370 — Lifetime of measured list arguments

Base 298bdb80905a79940348b4b73b79c79b64353c33. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 494459324bf8027a4cb08ce50d3a0191809b7b9f3d88390738cedaf13eef0da3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2369](initial/baseline/report.json) | 41 | 7 | 0 | 0 | 33.108 |
| [Candidates](package/byte-check.json) | 41 | 7 | 0 | 0 | 26.975 |
| [Focused controls](controls/byte-check.json) | 13 | 0 | 0 | 0 | 55.699 |

54 of 61 whole files agree. No file gains or losses. The [controls](affected.txt) include allocation, length and trim in one function. One candidate worker and one control worker. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) moved from 1529 to 1530 of 1649. No earlier matches were lost. See [frame measurements](frame-delta.json), [first mismatches](differences.tsv) and [groups](groups.json). logger_simple_h:display_report/2 now matches. The temporary length no longer needs a stack slot. The negative fixture retains the length across calls.

The [parent failure](initial/parent-focused.json) checks allocation width, arithmetic roots, the retained trim and a length used after the call. The first build reached 25/26 focused cases plus 2/2 module checks because the early optimization ran before the final argument trim existed. The [late trace](initial/order-probe.log) accepted the final instruction window. Run after trim scheduling and before final table numbering, reusing the same test assembly. The [selected tests](combined-tests.json) passed 28/28. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS](native/package-native.json) checks an exact fit, padding, a failed guard, a negative count, an escaping length and effects. One reference VM [failed to allocate memory](initial/public-pressure/logger_simple_h-original.log) during concurrent validation. Git status also reported calloc failure. Repeated only the public pair after memory pressure subsided. [Public log calls](native/public/results.json) and [loading](native/smoke.json) are separate from instruction comparisons. Full regression and uncached acceptance remain pending.

[Archive receipts](archive-input.json) cover only 116 archived DLLs and PDBs under artifacts/beam-local for Parts 2302–2359. NTFS compression preserved every hash. [Free space](archive-result.json) rose by 804,065,280 bytes during this operation. This is a volume measurement with concurrent activity.
