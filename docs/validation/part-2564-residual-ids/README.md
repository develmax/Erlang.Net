# Part 2564 — Reserve failure names before lifting residual functions

Base 9bf282975e1e2f5f376280017568679f3435f906. Compiler SHA-256 212e22598664731ace8df30d25db0378ecdce7718405d232d619ebbf78fb779d. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Count failure reservations before lifting residual anonymous definitions under automatic inlining. Use the compiler’s Core and SSA traversals to map sibling operands in evaluation order. Reject incomplete mappings, ambiguous owners and competing local definitions. Reused the existing C# closure identity and local definition order planners after reading Apache-2.0 OTP cerl_inline:kill_id_anns, beam_core_to_ssa:translate_fc_args and uexpr, v3_core:safe_list. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 16 | 0 | 0 | 225.405 |
| [Candidate](package-bytes.json) | 0 | 16 | 0 | 0 | 207.309 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 17.31 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2563 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 370 to 401 of 2940 functions, with no lost matches. 31 more normalized functions matched across 10 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 545 missing function keys before and 468 after. Generated-only keys changed from 547 to 470. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Sixteen modules were loaded under Windows ERTS and returned their identities. The fixture checks uncaptured, captured and alternative patterns, a catch-all, two sibling lambdas and function_clause errors.

The [parent failure](parent-focused.json) reproduces missing anonymous names. The [intermediate regression](repro-focused.json) reproduced reversed sibling identities after reserving both failure names. [All 199 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
