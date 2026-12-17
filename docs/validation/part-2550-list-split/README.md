# Part 2550 — Keep list inputs available through the last tail read

Base 6845feb0872ec33a8aa2347c37a42f9b55c7b19c. Compiler SHA-256 6923eeb0d67b22ecf00d531bb497d328bb94e8361c5d68aebf16166ce8264f50. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Emit the head away from the list input until get_tl consumes the original value. Reuse the source for the tail only after checking both changed registers on every failure edge and after the final head use. Recompute the live prefix if a heap check separates the nil guard and the field extraction. Reused the existing C# branch liveness analysis and compact operand writer after reading Apache-2.0 OTP beam_ssa_pre_codegen:opt_get_list_is/4, expire_active/4, select_register/2 and beam_z:undo_renames/1. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 100.504 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 101.476 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 17.707 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2549 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 656 to 666 of 1590 functions, with no lost matches. No whole file gains or losses. All 17 historical short list differences on erl_syntax were already resolved on the parent compiler. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Eight candidate modules loaded and returned their identities in three builds under Windows ERTS. The fixture checked singleton matches, a retained alias, wrong tags, an improper list, a pair of elements and empty input.

The [parent failure](parent-focused.json) reproduces early source overwrite before a singleton tail check. [All 295 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. The test keeps the incoming list alive on a retry path and checks the heap live count. Ten newly matching functions in six modules. The fixture retains a redundant tuple guard in read/1 and lacks list annotations after lists:reverse/1 in pair/1 and tag/1. These type differences remain open.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
