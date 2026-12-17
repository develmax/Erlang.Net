# Part 2559 — Follow opaque tail results through local closure calls

Base 577b1ede42dd9ab8770798e17ebe720c9964cddd. Compiler SHA-256 c437463347752d25012c71d191ec2d9b6fc96c9526f4b6a12895e864c1526726. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Share the beam_call_types fallback with the source emitter. Mark opaque external tail results and propagate them to local tail callers using a work queue. Reach recursive cycles only through a proven exit. Keep projections local and retain the exchange for a typed closure. Reused the existing C# closure result proof and exchange planner after reading Apache-2.0 OTP beam_call_types:types/3, beam_ssa_type:opt_make_fun, beam_block:swap_opt_block. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 27.087 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 28.582 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 14.538 |

The [first fixture run](probe-b/fixture-reference/execution.log) rejected a nested iolist on OTP. The fixture now checks the exact nested result. The Erlang source was unchanged.

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2558 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 330 to 336 of 842 functions, with no lost matches. Six functions gained across core_pp, dialyzer_dep, epp_dodger, merl and systools_make. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight modules returned their identities on the installed, parent and candidate images under Windows ERTS. The fixture checks an external result, a local chain, a recursive component and a tuple-returning control.

The [parent failure](parent-focused.json) reproduces the retained swap after make_fun3. [All 231 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
