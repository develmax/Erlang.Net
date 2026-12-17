# Part 2563 — Return total guard predicates directly

Base 0f2910e1fcc0108da97712c5e19f9176edb70441. Compiler SHA-256 3e01686db184720b4dd5af96f61539cb4bb068fb1961155dcc3c05afbe842ad9. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Replace a final predicate and constant boolean exits by a total BIF. Keep shared false blocks and disjoint atom fallbacks reachable from their other predecessors. Propagate a lower term bound without assuming an integer. Reuse X0 for an immediately consumed tuple field when both exits discard it. Reused the existing C# predicate return traversal and type encoder after reading Apache-2.0 OTP beam_ssa_opt:ssa_opt_redundant_br and redundant_br_safe_bool, beam_ssa_codegen and beam_ssa_type. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 12 | 0 | 0 | 107.107 |
| [Candidate](package-bytes.json) | 0 | 12 | 0 | 0 | 114.476 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 17.353 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2562 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 433 to 445 of 1766 functions, with no lost matches. 12 more functions matched across 12 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Twelve modules returned their identities on the installed, parent and candidate images under Windows ERTS. The fixture checks mixed numeric equality, term order, a tuple field, a nonboolean result and a fallible element guard.

[Initial attempt](attempts/part-2564/controls/report.json) lost ordsets (40/41). The shared false block also had a fallthrough after a nil test. The [first 398/399](attempts/part-2564/focused-0.json) exposed an unrelated projection before a unary guard. Require adjacent successors for the new predicates and immediate projection for a unary field. [Ordsets recovered](attempts/part-2564-b/ordsets/report.json). The [isolated retry](attempts/part-2564-b/retry-first.json) exposed an interval join. The [typed variant](attempts/part-2564-c/focused-0.json) still failed there. Leave joins of failed ranges to the interval optimizer. Added an ordered recursive list control in the harness alongside the existing branch and interval assertions. No existing expectation changed.

The [parent failure](parent-focused.json) reproduces redundant guard paths. [All 401 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
