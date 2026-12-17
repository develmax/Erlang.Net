# Part 2538 — Schedule guarded tail arguments and share tuple projections

Base bc68e3359ab40fe5daef1cc2325e1d37c5eca1ce. Compiler SHA-256 50357c85514e5c5702282831f91eddcb8e527ff3dd0af41eabadd01874d4c544. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Schedule alias copies with collect_chain, retain closure captures in argument registers, and group tuple projections by arity before branching on field types. Forward a proven finite atom domain through the next if only when both key sets agree. Preserve the separate source line for non-failing scalar masks. Reused the existing C# tuple mask planner and register moves after reading Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen:order_moves and beam_block:sort_moves. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 14 | 0 | 0 | 45.559 |
| [Candidate](package-bytes.json) | 1 | 13 | 0 | 0 | 46.306 |
| [Controls](controls-bytes.json) | 90 | 0 | 0 | 0 | 182.096 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Controls cover projected masks, list calls, atom switches and move chains. Parent results and their timing come from the byte-verified Part 2537 candidate. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 845 to 849 of 1455 functions, with no lost matches. 4 additional functions agree in snmpa_conf, now 117/117. Its entire BEAM matches. One new file and zero observed losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded 14 modules as original, parent and candidate. The address and parameter constructors, invalid input, both community aliases and five configuration files agree. The new fixture covers two distinct tuple arities, retry, malformed inputs, captures and correlated branches. The deliberately incomplete second if retains if_clause and has a different instruction stream. All six projected_mask functions agree after normalizing source paths. Raw diagnostic text differs because erlc records an absolute fixture path. Both listings are retained. The release comparison used raw BEAM bytes throughout.

The [parent failure](parent-focused.json) reproduces incorrect argument scheduling and projections. [All 112 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [22 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
