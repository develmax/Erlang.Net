# Part 2547 — Order captures by incoming variable and tuple field identity

Base 2897e69c5e2fadf2028dba59b5a83a50c8d12ef3. Compiler SHA-256 82023fbadda2bd4e3f2cc3f43f679bd5902a17bb9289754ff597493f474b2a9e. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

When all captured operands of a mapped call are known, collect incoming variables first. Consume new tuple fields in reverse ordinal order. Visit prior generator results and tuple matches in the same sequence before rewriting the entry call and its recursive argument list. Keep the prior convention when any capture is unresolved. Reused the existing C# ordered register moves and register moves after reading Apache-2.0 OTP beam_core_to_ssa:get_match/2, new_vars/3 and atomic_list_vars/1. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 31.829 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 37.948 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 16.87 |
| [Earlier gains](cross-bytes.json) | 0 | 13 | 0 | 0 | 35.155 |

The [cross-check](survival.json) covers 17 modules with [38 prior function gains](prior-gains.json) since Part 2536. Reused four observations from the candidate and control runs at this compiler identity. The [remaining 13](prior.txt) were compiled once on the current build. All 38 still match. The full-file control establishes the twelve functions in snmpa_conf. The other 26 were checked using normalized instructions.

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Parent results and timings come from Part 2546 on the identical list. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 273 to 275 of 848 functions, with no lost matches. The two projected capture helpers in observer_perf_wx now agree. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. All six helpers agree. Five parent functions differ.

[Native results](native/results.json) record exit codes, hashes and durations. All eight modules loaded and returned their identities in three builds under Windows ERTS. The fixture checked a record alias, direct tuple fields, a mix of arguments and tuple fields, shadowed names, and a prior generator binding followed by a destructured map field.

The [parent failure](parent-focused.json) reproduces unnecessary swaps from lexical ordering of projected names. [All 402 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests were run as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
