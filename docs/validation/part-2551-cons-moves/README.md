# Part 2551 — Eliminate redundant copies between two cons cells

Base ac0ada0017451e4224225dc8cb41fb689a386b85. Compiler SHA-256 44abf6c20d462db4cc099f0bdd868068d2e36af61aecefa6e19d8979dc0fb64d. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Consume the inner head before defining the suffix register. Keep the original outer head through both allocations within the same heap reservation. Drop its copy only when the previous contents of the chosen registers and both displaced results are dead on the continuation. Reject aliases that can feed either constructor. Reused the existing C# branch liveness analysis and compact operand writer after reading Apache-2.0 OTP beam_ssa_pre_codegen:expire_active/4, select_register/2 and beam_ssa_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 43.067 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 42.256 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.092 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2550 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 313 to 328 of 817 functions, with no lost matches. Fifteen functions across all eight candidates gained. gen_sctp:recv/2 changed but still differs. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight candidate modules loaded and returned their identities in three builds under Windows ERTS. The fixture covered arguments retained across both constructors, an improper tail and erlang:error/2 with both original arguments present in the exception stack.

The [parent failure](parent-focused.json) reproduces an extra staging move before the two cons cells. [All 290 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. All normalized fixture functions agree.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
