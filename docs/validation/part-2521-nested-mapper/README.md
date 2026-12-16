# Part 2521 — Lift nested list mappings with local unary calls

Base 6ad4f95aa5ba0595cbbd0aa55fa3b690e6a76f22. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. SDK 10.0.400. Compiler SHA-256 bd6eec60794d54167e8ffb69b958546283086672575e3597bb2534776f06f29b. [Source identities](build.json).

| Erlang.BeamCorpus --modules-file | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](initial/baseline/report.json) | 0 | 8 | 0 | 0 | 42.944 |
| [Candidates](package/byte-check.json) | 0 | 8 | 0 | 0 | 39.011 |
| [Focused controls](controls/byte-check.json) | 32 | 0 | 0 | 0 | 10.242 |

32 of 40 whole files agree. No file gains or losses. The [control filter](controls.eval.txt) selects a unary list comprehension helper with get_list, put_list and two unary calls. One candidate worker and two control workers. Source and output directories were separate. The parent report and disassembly were reused from Part 2520 with identical compiler and inputs. The report retains disassemblies of changed functions.

[Normalized functions](delta.json) moved from 610 to 615 of 1248. No earlier matches were lost. See [first mismatches](differences.tsv) and [groups](groups.json) ranked by module reach. Suggested passes are diagnostic leads, not confirmed causes. 5 complete functions now agree in the eight-module scope. Four generated-only keys are listed separately from the reference denominator.

Assign generator identities before descending into each result expression. Register child helpers before their enclosing loop. Replace only the outer query in its owning clause and preserve the original source operand and call locations. Keep independent bad_generator exits. Require a single closed chain and reject captures or dynamic mapping calls before committing the definitions.

[Parent failure](initial/parent-focused.json) and [selected tests](combined-tests.json) include the original failing case and the expanded regression. 57/57 passed. Layout, [source-plan identities](pin-provenance.json), admission and readiness passed. The parent used accumulator loops without the six generated helper definitions. The first candidate left an unreachable error block after removing the nil test and restored multiline generator locations only on failure. The revised emitter uses the private argument proof before allocating a failure label, restores the generator location before recursion and preserves the inner failure. All nine targeted fixture functions now match after removing filename metadata. Late simplification still leaves an orphan error block in one outer release helper in meta_subtrees/1.

[Paired ERTS](native/package-native.json) and [public calls](native/package/public/results.json) used separate VMs. The isolated fixture covers two dimensions, nested unary calls, a producer, side effects, empty groups and improper inputs at both levels. All eight module pairs executed module_info/1. Four exercised application tree reversion and meta construction, syntax fields and export attributes, formatting, mask expansion and an in-memory zip round trip. GUI and network operations were not tested. [Loading](native/smoke.json) is separate. Full regression and uncached corpus acceptance are pending.
