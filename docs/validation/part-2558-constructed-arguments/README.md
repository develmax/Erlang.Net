# Part 2558 — Reschedule copies after argument construction

Base 82de40eff1c7546955cc6d78829f16684113d8c8. Compiler SHA-256 47034afbcf18fd908ddb2d02fb1478ce8a24f23ef007e720ca13d1d0ef67dcc2. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

When a tuple, cons cell or fun already occupies an outgoing register, omit that identity assignment. Reuse the call move planner for the remaining copies after frame compaction. Require distinct destinations and full coverage. Keep the existing order when a source reads an X register or multiple stack copies might need earlier slot numbers. Reused the existing C# call move planner and final instruction traversal after reading Apache-2.0 OTP beam_ssa_codegen:setup_args and order_moves, beam_block:sort_moves. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 27.736 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 32.717 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 14.867 |

The [reference scan](tuple-order.tsv) used rank-opcode-differences.eval with a [diagnostic tail](tuple-order.eval) on 1,360 paths. It found 499 instances of a tuple in X1, two copies into X0 and X2 and a framed tail call. All 483 instances without X sources placed the X2 assignment first. The sole X0-first case read an X register. This is diagnostic evidence.

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2557 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 370 to 401 of 952 functions, with no lost matches. 31 more functions matched across eprof, ftp_internal, global, memsup, snmp_config and system_information. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight modules returned their identities on the installed, parent and candidate images under Windows ERTS. The fixture checks a stack input on either side of a tuple, independent literals, repeated saved inputs and the rejected branch.

The [parent failure](parent-focused.json) reproduces an early move to X0. [All 216 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
