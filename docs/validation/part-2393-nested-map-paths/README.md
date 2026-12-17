# Part 2393 — Share nested map reads across guarded alternatives

Base a74f1603b52a60fd8fab422fdfd676191df7e1d8. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 b824991aebcba9a7392f76980fb0a62df7eafd400a78b056907ba42c39a47564. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 43 | 5 | 0 | 0 | 18.277 |
| [Candidates](package/byte-check.json) | 43 | 5 | 0 | 0 | 17.585 |
| [Focused controls](controls/byte-check.json) | 6 | 0 | 0 | 0 | 4.924 |

49 of 54 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects at least three map projections and a local tail call with a frame. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1575 to 1577 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). log/2 and display_log/1 now agree.

Share required projections between clauses, preserving the function failure edge. Give only optional nested projections and the tagged tuple test a local fallback. On an aliased map follow single-key paths before allocating and keep the original value through the guarded effect.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 16/16 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent allocated before the map tests and repeated the common projections.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The isolated fixture checks a matching guard, explicit rejection, invalid shapes, missing required fields, optional fallback and the side effects of both selected paths. Public calls cover three log shapes and the handler lifecycle. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
