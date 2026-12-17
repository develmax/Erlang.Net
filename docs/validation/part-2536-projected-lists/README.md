# Part 2536 — Share projected list calls across matching clauses

Base 3cdcd975039dba58802d5dcee698b685048b98e9. Compiler SHA-256 e3731eb43e5f51825b3754ab58b3e54fc03c9fd1817e2b9718d53b23bc5d80b5. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Group tuple shapes before testing the projected atom column. Share equivalent list-building tails, preserving the original selector on failure. Save the callback and list tail across recursive calls. Reject repeated bindings and unsupported projections. Reused the existing C# list tail planner and register moves after reading Apache-2.0 OTP beam_core_to_ssa:do_match_value and beam_ssa_share:share_switch. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 14 | 0 | 0 | 38.361 |
| [Candidate](package-bytes.json) | 0 | 14 | 0 | 0 | 50.146 |
| [Controls](controls-bytes.json) | 66 | 0 | 0 | 0 | 202.04 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Controls require list and tuple construction with list recursion or dispatch and tail calls. The parent and candidate were compiled separately. Timings overlap. Independent comparisons read all emitted files and installed originals. No cached compilation results. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 837 to 841 of 1455 functions, with no lost matches. 4 additional functions agree in snmpa_conf, now 109/117. No whole BEAM gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded all 14 modules in three versions. Five files written through public configuration APIs match by content across the three runs. The fixture exercises aliases, repeated variables, distinct constants and malformed inputs. Four of eight synthetic instruction streams still differ. The first build exposed CS0119 and CS8604. The first fixture invocation split a path into characters in PowerShell. Both failures are retained under initial and the corrected runs passed.

The [parent failure](parent-focused.json) reproduces duplicate list construction or incorrect dispatch shape. [All 112 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
