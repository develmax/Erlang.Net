# Part 2425 — Delay frames across guarded callbacks and preserve original exception traces

Base b94cb5d76004dc1db1b4f4cbd474a4c915c5dd07. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 6495bff614331efbd63c5873f52cce5bb35dc9f0959e5e0d8ba652cfb207bfe3. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 46 | 2 | 0 | 0 | 17.618 |
| [Candidates](package/byte-check.json) | 46 | 2 | 0 | 0 | 17.63 |
| [Focused controls](controls/byte-check.json) | 23 | 0 | 0 | 0 | 86.174 |

69 of 71 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects atom selection, closure creation and cons construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 1623 to 1626 of 1649. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). cap/2 ipaddr/1 vsa_apps/1 now matches in the normalized comparison.

Partition disjoint atom guards before allocating. Allocate the try tag alone and leave class, reason and trace in their handler registers through all failure tests. Keep the original tuple conversion result until the entire skipped prefix has matched.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 36/36 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The previous compiler allocated a shared frame ahead of independent guard paths and spilled handler registers before testing the exception.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Check atom selection, list and non-list rejection, matched throw, unhandled badmap, tuple prefix failure and both callback paths on a separate module. Compare build_CER/2 for both dictionary variants. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
