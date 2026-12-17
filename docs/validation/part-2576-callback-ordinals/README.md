# Part 2576 — Count failures across callback sequences

Base cd4f9e27b587e1f612c4f49bcd3d58a25b1eea75. Compiler SHA-256 f60dc268db2aee87ab51bf5d082a5affdab8e076ebf7a370c2a5ab5754bb0965. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Count function clause failures in Core evaluation order across a sequence of callbacks. Visit inner bodies before reserving the failure for their enclosing function. An unguarded catch-all pattern consumes no ordinal. Decline the plan for competing letrec names, named recursion and unsupported branch order. Keep explicit generator plans first. Reused the existing C# expression walker and closure emitter after reading Apache-2.0 OTP beam_core_to_ssa:translate_fc_args, letrec_local_function and new_fun_name. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 137.078 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 124.607 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 14.841 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2575 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 399 to 403 of 1893 functions, with no lost matches. 4 more normalized functions matched across 2 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 220 missing function keys before and 217 after. Generated-only keys changed from 105 to 102. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture exercises chained partial and total callbacks, a list comprehension before or after a callback, and a function clause exception.

The [first fixture preparation](launch-error.log) ran before its source was copied. Verified the source hash against the original probe before starting the dependent test build.

The [parent failure](parent-focused.json) reproduces a failure stub with ordinal zero instead of two. [All 148 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
