# Part 2451 — Schedule list matches and shared record products from closed call facts

Base 90bc49ef599a5eb3c30f2190f4a280184444c123. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 8720c18ae7b004cac75b1654bf05e7e7b49ed772fd5819c2bdc2d5dc7d955471. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 24 | 0 | 0 | 17.966 |
| [Candidates](package/byte-check.json) | 1 | 23 | 0 | 0 | 17.587 |
| [Focused controls](controls/byte-check.json) | 127 | 0 | 0 | 0 | 397.935 |

128 of 151 whole files agree. Gained et_selector.beam, 17696 bytes, SHA-256 07189a5dc5a44eaa75dbb3ae3e694f963a3e5a7bff54d3861823514d46f8be0e. No losses. The [control filter](controls.eval.txt) selects list extraction and nil tests with atom dispatch and tuple construction. One worker per list. Source and output directories were separate. Reference disassembly and the parent comparison were reused.

[Normalized functions](delta.json) moved from 401 to 402 of 679. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json). parse_event/7 now matches in the normalized comparison.

Prove proper nonempty list inputs across all local callers. Reserve the source for match failures, propagate case keys into pure products and use last reads to place the extracted values. Share only structurally equal guarded products and preserve numeric equality.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 32/32 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The initial preview hit CS1061 accessing failure locations on Expr. Read line and file from Match and Case separately. The parent reserved a large frame before dispatch and retained dynamic tag and record operands even after matching.

[Paired ERTS](native/package-native.json) and [public calls](native/public/results.json) used separate VMs. Both images check single and double element products, nested alternatives, guard failure, mixed integer and float equality, fallback effects and the original badmatch values. A separate open path rejects empty, improper and non-list inputs. Public event calls check both nested tags, the excluded sentinel and both list lengths. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
