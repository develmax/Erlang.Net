# Part 2351 — Reuse list projections across clause retries

Base b126b94a1719722fd5301c86abf167133b5ad826. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 811d79894bea7404ee63ea66fb157d612df45e90f95f78ac545f8fe0c975e9d7. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent, Part 2350](initial/baseline/report.json) | 40 | 8 | 0 | 0 | 28.898 |
| [Candidates](package/byte-check.json) | 40 | 8 | 0 | 0 | 27.396 |
| [Focused controls](controls/byte-check.json) | 121 | 0 | 0 | 0 | 134.059 |

161 of 169 whole files agree. No file gains or losses within this scope. One candidate worker and two control workers. [Part 2337](../part-2337-selected-closures/README.md) measured 842/850 separately.

[Normalized functions](delta.json) increased from 1494 to 1497 of 1649. See [first mismatches](differences.tsv) and [groups](groups.json). The three gains are diameter_capx inband_security/1, its first mk_caps/2 generator and diameter_make ok/1. No previously matching function was lost. A failed literal head comparison can reuse the original list. Both singleton rows require the same empty tail. A list fold can also restrict the non-cons failure to nil. See the independent [assembly](native/fixture-reference/spine_proof.S) and [direct output](native/package/spine_proof.gen).

The [parent failure](initial/parent-focused.json) reproduces the extra tests and list read. The public entry must keep its nonempty test and a generator with unknown input must reject an improper list. The [initial compiler build](initial/failed-compile.log) found CS0136 in the fold pattern. Renaming its local binding to foldSource removed the conflict. The control waiter expired before the package existed. Its replacement ran once on the rebuilt compiler. The [selected tests](combined-tests.json) passed 60/60. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed.

[Paired ERTS checks](native/package-native.json) cover exact zero versus floating zero, proper and improper inputs, generator rejection and empty fold failure. The [capability checks](native/public/results.json) exercise make_caps, security selection and both CER and CEA negotiation. The [dictionary checks](native/make/results.json) exercise one and two parse requests in memory. [Loading and exports](native/smoke.json) matched. Final regression and uncached acceptance remain pending.
