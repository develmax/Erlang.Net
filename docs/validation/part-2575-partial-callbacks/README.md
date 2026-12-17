# Part 2575 — Reserve failure ordinals in evaluation order

Base 1551755b646a10b988cab547cdb29fa502ce240c. Compiler SHA-256 d1c76c74709dd9020fd483b805b676f9df124ddac2d2c06a3931a4cc8cf955df. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Reserve the earlier failure in a pair of callbacks when every clause of the first requires a tuple or map. Visit their values in evaluation order, independently of the Core fun ordinals. Require a single enclosing clause and a linear path to both closures. Exclude competing anonymous names and letrec generators. Reused the existing C# expression walker and closure emitter after reading Apache-2.0 OTP beam_core_to_ssa:translate_fc_args, letrec_local_function and new_fun_name. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 58.388 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 64.898 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 14.746 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2574 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 346 to 349 of 1299 functions, with no lost matches. 3 more normalized functions matched across 3 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 121 missing function keys before and 118 after. Generated-only keys changed from 73 to 70. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture covers unary map and binary fold callbacks, a total first function, two captured functions and a rejected input.

The [parent failure](parent-focused.json) reproduces a failure stub with ordinal zero instead of one. [All 148 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
