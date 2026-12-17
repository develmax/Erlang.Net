# Part 2527 — Prove binary cursor inputs through local calls

Base 62929f65a4242f03d61f2de14fa33d29786f75af. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 e5c00a1daff8f03910b668966d6b39b04bf1563a3b016a107f23463cfeb30048. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 3 | 0 | 0 | 127.842 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 129.957 |
| [Focused controls](controls/byte-check.json) | 4 | 0 | 0 | 0 | 50.548 |

4 of 7 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a bit_size BIF, band and allocation in one function. One candidate worker and one control worker. Source and output directories were separate. Parent comparison and reference disassembly were reused. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 802 to 883 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 81 more functions now agree across all three modules. Five loops still require proof through the first member of a pair.

Intersect successful return facts for bitstrings and pair tails across local calls. Remove entry guarantees when an argument is unknown, the callee escapes, or an unvisited expression can call it. Iterate the finite facts to convergence. Only then type the bit_size argument and move the allocation to entry.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 37/37 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent retained an untyped bit_size before allocation on proven recursive inputs. The first public probe expected the shortened cursor on a failed second length octet. Both ERTS images preserved the original selector, including seven padding bits. The corrected probe checks the complete selector.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture compares a binary tail forwarded by a private wrapper against an open parameter. Public checks cover dec_AmmRequest, dec_TerminationID and short reads plus the earlier length and fragmentation checks. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
