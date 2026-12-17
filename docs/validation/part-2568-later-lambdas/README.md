# Part 2568 — Lift closed callbacks after earlier effects

Base c652800ddc0e0da63628f6e60ca51e4c3849870d. Compiler SHA-256 c759d4068c090105ab3ac6571b1023dace0f4f7c4125315e237c1adba253ecb9. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Advance the lexical environment through prior sequence items before lifting an exclusively called lambda. Retain preceding expressions in place and reject a rebound name or free input. Keep independent callbacks at their assigned Core ordinal and reject a use crossing a nested scope. Reused the existing C# binding collector, closure capture analysis and expression rewriter after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call and v3_core:safe_list. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 74.835 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 86.974 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.602 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Reused the Part 2567 candidate as the parent on the identical list. Its original receipt covers that earlier run. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 553 to 557 of 1511 functions, with no lost matches. 4 more normalized functions matched across 1 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 118 missing function keys before and 119 after. Generated-only keys changed from 6 to 6. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks the order of process dictionary effects, a local capture, two independent callbacks, an escaping value and badarity.

The [parent failure](parent-focused.json) reproduces unnecessary indirect calls. [All 226 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
