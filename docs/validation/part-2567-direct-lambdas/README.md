# Part 2567 — Lift exclusively called closed lambdas

Base ac1d670a0c58a4ad53d9fcbad00b0262f61cfa2e. Compiler SHA-256 767b25dfd6b06c6d231ab89afe4225d84043d1272e8ccad05a16b7304fe0784e. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Lift a local lambda when it has no captures and every use is an application at its declared arity. Reject aliases, escapes, shadowing, additional scopes, implicit inlining and unresolved substitutions. Retain the lexical owner of nested functions so their identities and free variables survive lifting. Reused the existing C# capture analysis and expression rewriter after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call, beam_core_to_ssa:uexpr and beam_asm lambda indexing. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 67.191 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 74.835 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.341 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2566 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 537 to 553 of 1511 functions, with no lost matches. 16 more normalized functions matched across 1 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 118 missing function keys before and 118 after. Generated-only keys changed from 6 to 6. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven modules were loaded under Windows ERTS and returned their identities. The fixture checks repeated local calls, a returned closure in two branches, an escaping value, captured input and badarity.

The [parent failure](parent-focused.json) reproduces an unnecessary fun allocation. [Intermediate regression](repro-focused.json) reproduces a wrong lexical owner in the fast path for returning a closure. Both lowering paths now preserve the lexical owner. [All 226 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [22 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
