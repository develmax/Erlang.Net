# Part 2492 — Exchange consumed call inputs before reusing a root for the result

Base babc4b5fdeb2a9e831954f6ee14d8d920e24c10f. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 06aed4cc343c1085bde686a5ce1aeaaefac15e7a4486b1ba18d1649a15ab8cec. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.009 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.498 |
| [Focused controls](controls/byte-check.json) | 174 | 0 | 0 | 0 | 148.725 |

178 of 198 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a frame, register exchange, root clearing and three ordinary calls. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 467 to 469 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. create_button/2 create_passive_checkbox/2 now match in the normalized comparison.

Use the linear frame reader to reject alternative entries and protected calls. Preserve the owner in the slot supplying X0, clear the last consumed argument before the builder and assign the new result to its slot. When the result must survive an effect, move it into the released owner slot before trimming. Keep the two-slot tail path separate.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 103/103 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained a consumed input across the constructor and failed to compact the surviving result. Constructing a list before the argument exchange also inverted the two stack lifetimes.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Windows ERTS exercised a returned result, a forwarded tuple argument and a live original input. The ex_webview probes cover code change and an invalid callback without opening a window. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
