# Part 2553 — Carry predicate types through general expression lowering

Base c160938a3c71fdeec45da81c0f7efcbdc4886727. Compiler SHA-256 b857b87a917a53db4504612c79d2d4b0bda0570be73e3a2643c1dfb98c746db4. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Evaluate a call under negation through the general expression emitter when pattern extraction or aggregate construction is required. Carry the result proof through that path. Compare only a proven boolean to false. Keep not for a potentially non-boolean lookup, preserving the argument failures and the operator location. Reused the existing C# call argument planner and result type analysis after reading Apache-2.0 OTP beam_call_types:types/3, beam_ssa_type and beam_ssa_codegen:cg_block. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 41.155 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 44.337 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 17.005 |
| [Additional earlier gains](cross-bytes.json) | 0 | 33 | 0 | 0 | 151.37 |

All 79 [earlier gains](prior-gains.json) across 39 modules were [retained](survival.json). This includes the 12 functions covered by whole-file equality of snmpa_conf. Six of those modules were already present in the two primary scopes. [The remaining 33](prior.txt) were compiled once each using the same compiler, with native execution restricted to the candidate scope. The three disjoint scopes total 41 Equal and 41 Different.

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Parent results and timings came from Part 2552 on the identical list. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 452 to 456 of 1183 functions, with no lost matches. Four new matches in ct_snmp and diameter_service bring the cumulative gain to 83 distinct functions since Part 2536. The ct_netconfc callback still targets a differently numbered failure helper. No whole file gains or losses in this iteration. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. The eight modules loaded and returned their identities in three builds under Windows ERTS. The fixture exercised tuple patterns, captured terms, tuple construction, function_clause and a non-boolean lookup that must raise badarg.

The [parent failure](parent-focused.json) reproduces untyped negation after a proven predicate. [All 223 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. The initial test build hit [CS0102 and CS0111](initial-test-build.log) from a test helper name collision. Giving the new helper a distinct name fixed both diagnostics. The opaque/2 fixture now agrees on not and its union type. Frame allocation still precedes the element BIF in that case.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
