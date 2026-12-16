# Part 2510 — Keep pair producers in X registers across arithmetic in tail folds

Base 94b780ff9ae4007494714db3eb753c047340f188. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 db96b25c9d2c76aba8d4d41c383fbcac393fc74a7aa51488ae6dc90a5a0a43e0. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/initial-pairs/report.json) | 0 | 3 | 0 | 0 | 178.935 |
| [Candidates](package/byte-check.json) | 0 | 3 | 0 | 0 | 155.029 |
| [Focused controls](controls/byte-check.json) | 20 | 0 | 0 | 0 | 198.827 |

20 of 23 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a tuple read, subtraction, cons and tail call in one function. One worker per list. Source and output directories were separate. The parent and candidate were both compiled for this list. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 316 to 418 of 1656. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. The three versions gained 30, 35 and 37 normalized functions.

Use the fixed result arity proof before sinking a pair projection. Save only the accumulator and counter across the call. Keep the pair live in X0 through subtraction, compute the next count in X1 and read the first element directly into the cons register. Read the remaining input into X0 and swap tail operands. Preserve exception order, retain unknown counter operands and refuse to omit a potentially failing pair match.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) use the same test host. 57/57 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent saved the two projections and reserved four slots. For a known pair the new frame has two slots. In the synthetic guarded counter fixture the comparison and subtraction still lack integer annotations. The untyped loop matches after normalizing source paths.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers two items, an empty count, producer failure before subtraction, badarith, and a non-pair result. The public descriptor decoder tests cover zero, one and two entries, trailing bytes and truncated data in all three modules on separate Windows ERTS VMs. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
