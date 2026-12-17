# Part 2552 — Lower proven boolean calls under negation

Base 0127acdb0df1b8ec7af1a3258db5af48d47066f9. Compiler SHA-256 de143bf2371f86f4af79508e561c3c244771815e4fc683cd8a1378e623726d00. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Use the ordered argument planner and evaluate the call once. Compare the successful result to false only if all outcomes are boolean. Follow all case and if exits and the final expression of a sequence. Reject unresolved recursion and native definitions. Preserve not on broader atom and tuple domains. Reused the existing C# call argument planner and result type analysis after reading Apache-2.0 OTP beam_call_types:types/3, beam_ssa_type and beam_ssa_codegen:cg_block. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 38.99 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 41.155 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.637 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2551 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 445 to 452 of 1183 functions, with no lost matches. Seven functions gained in five modules. No whole file gains or losses. Tuple patterns and constructed operands remain open in ct_snmp, ct_netconfc and diameter_service. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight modules loaded and returned their identities on three builds under Windows ERTS. The fixture exercises member and keymember, a captured predicate, a private predicate, short-circuit membership on an improper list, and badarg from invalid input, an arbitrary atom or a returned keyfind tuple.

The [parent failure](parent-focused.json) reproduces untyped negation after a proven predicate. [All 163 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. An initial fixture used the reserved token maybe as a bare atom. The [parse error](initial-fixture.log) is preserved. The corrected fixture uses undecided. All fixture functions agree after path normalization.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
