# Part 2454 — Delay shared call projections across checked effects

Base 267df87270bf2e71c7a00803d9cf646d728daf22. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 fcc3700b8be38bd6c23a513397489a39d6637f0063f34932e40e2ef089ba7f98. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 23.992 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 17.496 |
| [Focused controls](controls/byte-check.json) | 131 | 0 | 0 | 0 | 290.006 |

132 of 155 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects tagged tuple tests and calls with list construction and a badrecord or slot initialization. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 404 to 406 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). disconnect/1 terminate/2 now match in the normalized comparison.

Retain the matched pair across the producer and recycle the input slot only after its last call. Test nested literal fields before comparing a bound variable. For record alternatives keep both inputs through dispatch and reserve a frame only on selected effects.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 58/58 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated before dispatch and extracted the matched field before the producer.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both fixture images exercise the checked call, effects, exact matches against integer and float values, wrong records, unknown selectors and both selected branches. Public ERTS checks a terminated local handle, badrecord and case_clause without a network connection. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
