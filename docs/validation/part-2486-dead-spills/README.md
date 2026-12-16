# Part 2486 — Remove unused frame slots after dictionary heap scheduling

Base acdf3a28f20d2d2cf12cef75d04e15060547beab. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 febca52df2c7972401de60386b8c671d66844e1a0693da020cd10a6b2b4b6da8. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 4 | 20 | 0 | 0 | 17.043 |
| [Candidates](package/byte-check.json) | 4 | 20 | 0 | 0 | 17.109 |
| [Focused controls](controls/byte-check.json) | 192 | 0 | 0 | 0 | 164.888 |

196 of 216 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects combined heap allocation with a list constructor, a BIF and a move, plus single-frame construction calls with combined allocation or dictionary reads. One candidate worker and two control workers. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 459 to 460 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. try_encrypt/5 now matches in the normalized comparison.

After forwarding original X inputs into list or tuple construction, revisit only functions with rewritten reads and use the existing disjoint frame ownership analysis. Drop only unused slots of a single owned frame, preserving live spills and the original heap check. Keep the continuation even when the remaining stack size is zero.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 94/94 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained both argument spills after their consumers used the original X inputs. A first preview at the dictionary scheduling stage produced no instruction gains. On completed code the shared ownership analysis identified both unused slots and the one live slot of the negative fixture. A second preview during interior compaction also preceded the last constructor rewrite. Recompute the Y set directly after forwarding.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. The synthetic fixture exercises unused and retained spills, a dictionary lookup, a side effect and unselected branches. Windows ERTS checks SNMP initialization and parse error reporting. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
