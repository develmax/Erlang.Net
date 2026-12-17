# Part 2577 — Fold closure swaps through unrestricted branch returns

Base 2e515594109c7d9323b1ea3fba7751bf47f6ad14. Compiler SHA-256 8528200641e2030bd98e367af0f5bfbf8229db0dbd1fb0f791d755304af43250. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Join a proven unrestricted return with the other callback results. Follow saved inputs and opaque external results across dispatch. Recognize an unchanged X0 on the failure edge of an integer upper bound. Keep the evidence local to the lifted closure. Retain the type barrier for constrained results. Reused the existing C# callback copy tracer, opaque import classification and outgoing closure scheduler after reading Apache-2.0 OTP beam_ssa_type:opt_make_fun and opt_local_return, beam_ssa_codegen:cg_block and beam_block:swap_opt_block. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 21.256 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 25.281 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 14.712 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2576 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 395 to 398 of 926 functions, with no lost matches. 3 more normalized functions matched across 3 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 32 missing function keys before and 32 after. Generated-only keys changed from 5 to 5. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks upper and lower range bounds, an atom, saved arguments, a saved opaque call result, and a known tuple result.

The [parent failure](parent-focused.json) reproduces an unnecessary exchange after closure creation. [All 244 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
