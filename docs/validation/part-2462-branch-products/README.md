# Part 2462 — Retain tuple selectors and schedule checked products through their join

Base 925657481bad4f154fd3c648a7cfa0640675e8a8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 58a6589277810ea6909728db861be9c4d52928ea35fbedcc3f8a02cf9e128361. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 18.244 |
| [Candidates](package/byte-check.json) | 2 | 22 | 0 | 0 | 17.84 |
| [Focused controls](controls/byte-check.json) | 12 | 0 | 0 | 0 | 7.279 |

14 of 36 whole files agree. Gained edoc_types.beam, 18124 bytes, SHA-256 04a8af08874a06f64dcd25457e7063c55b48ed0d4a2b8fdb810d596d0a7c1978. No losses. The [control filter](controls.eval.txt) selects tuple arity and value dispatch with closures and cons cells. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 414 to 415 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). to_xml/3 now matches in the normalized comparison.

Partition the record column by disjoint tags. Plan each path before emission, reuse the existing product call scheduler and consume converted fields in order. Preserve the two selectors until the final decision. Rebuild the failed pair only on the case error edge and trim the joined value into dead argument slots.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 49/49 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a shared frame across disjoint tag alternatives and missed separate selectors, trims and cold failure edges.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture checks call effects, selector errors, malformed lengths, failed pair matches, nested record guards and all literal intersections. Paired Windows ERTS checks cover predefined and external types, malformed options, binary fields, ranges, function types, records and specifications. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
