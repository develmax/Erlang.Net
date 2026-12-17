# Part 2566 — Allocate adjacent closures together

Base ad6060e71442459992ca4c30886946ebfac5e017. Compiler SHA-256 8a9fa497d6fb5208863acee64d87eabac9d81f6b14fe97ee90fa3aed1bfd7d53. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Track value versions across moves, closure creation and list construction before a tail call. Combine the required heap words and fun counts. Expire inputs after reading their captures, allocate the lowest free X register and run the outgoing copy scheduler. Reject other instructions, intermediate calls, handlers, labels and unproven inputs. Reused the existing C# layout planner and outgoing argument scheduler after reading Apache-2.0 OTP beam_ssa_codegen:classify_heap_need and setup_args, beam_ssa_pre_codegen:linear_scan. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 10 | 0 | 0 | 27.474 |
| [Candidate](package-bytes.json) | 0 | 10 | 0 | 0 | 33.704 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.914 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2565 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 529 to 537 of 1361 functions, with no lost matches. 8 more normalized functions matched across 5 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 29 missing function keys before and 29 after. Generated-only keys changed from 2 to 2. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Ten modules were loaded under Windows ERTS and returned their identities. The fixture executes the resulting callbacks, checks shared captures, ordered local fun references, a wrapper and a call between constructors.

The [parent failure](parent-focused.json) reproduces unnecessary heap checks and frames. [All 462 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
