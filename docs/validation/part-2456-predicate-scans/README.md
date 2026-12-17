# Part 2456 — Follow closed boolean predicates into recursive list scans

Base 637b89b22a42cc90fba9f9c9f68fb97e64e4710c. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 feef59da8a64703eec991a4ced3f5b8a105b5321f170d987df6e6cd4e7739da3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 1 | 23 | 0 | 0 | 16.891 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 17.176 |
| [Focused controls](controls/byte-check.json) | 108 | 0 | 0 | 0 | 223.671 |

109 of 132 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects list tests, exact comparisons, allocation and a call through a fun or a trim. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 408 to 410 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). find/3 update/3 now match in the normalized comparison.

Propagate local predicate targets through forwarded lexical bindings. Require a seed, an unchanged recursive argument, a closed target set and boolean returns. Keep the cell across the call, lower singleton targets directly and trim the recursive reconstruction to one slot.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 29/29 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent tested a third result even after all local predicate exits proved a boolean and retained four stack slots during reconstruction.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The fixture exercises multiple predicates, default values, a singleton callback in a closure, malformed tails, an external callback and a non-boolean result. Windows ERTS checks name and description selection, replacement and malformed lists. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
