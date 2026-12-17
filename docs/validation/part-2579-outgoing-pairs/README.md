# Part 2579 — Schedule independent tail copies after sends and tuple construction

Base 2e1f44fdddcaffb88ee842bb5802c2496f345e16. Compiler SHA-256 7a2210dff57acd31588d29bb45e7edd93b9467fb8d23fc477edc6477b82aa1cb. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Recover the tail argument vector after scheduling. For a send require a complete set of stack loads. For a tuple keep its destination fixed and require all other sources above the outgoing register prefix. Recover the original Y slot order where available. Leave overlapping X registers in dependency order. Reused the existing C# independent argument ordering and stack load sorting after reading Apache-2.0 OTP beam_ssa_codegen:setup_args, gen_moves and order_moves, beam_block:sort_moves and beam_trim. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 37.421 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 36.844 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.159 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Reused the preceding Part 2578 candidate as a historical parent measurement on exactly the same seven inputs. Verified the scope, image and compiler hashes. The parent time is historical. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 359 to 363 of 1089 functions, with no lost matches. 4 more normalized functions matched across 3 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 26 missing function keys before and 26 after. Generated-only keys changed from 30 to 30. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks delivery and argument order with distinct and repeated stack inputs, a tuple result, and an X argument that must be read before overwrite.

The [parent failure](parent-focused.json) reproduces the reversed argument order after a send. [All 394 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
