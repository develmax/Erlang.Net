# Part 2570 — Keep tuple fields and displaced arguments live until call setup

Base 4b913e5411bcdd34cf95be3000d5d2da656761aa. Compiler SHA-256 4fc5bce7b9c48c6971111e7356004b73c211798de462c2f3f64e5af64c3a112c. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Delay a displaced argument until the last tuple read. Keep the carrier when the original tuple is also required. Forward a field directly to its final argument when a later independent move overwrites the temporary. Check tuple shape, untouched call inputs, aliasing and the complete operand cycle before writing any code. Reused the existing C# tuple shape proof and parallel move writer after reading Apache-2.0 OTP beam_ssa_pre_codegen:reserve_xreg and expire_active, beam_ssa_codegen:order_moves and collect_chain. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 98.378 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 99.941 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 13.945 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2569 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 520 to 526 of 1585 functions, with no lost matches. 6 more normalized functions matched across 3 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 121 missing function keys before and 121 after. Generated-only keys changed from 16 to 16. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks tuple permutations in folds and ordinary calls, a retained input, a repeated argument, a nested call, three fields and a failed pattern.

The first build failed with CS0136 and CS8604 in a pattern variable (see [build log](initial-build.log)). Renamed the conflicting variable and reused the test assembly and parent comparison.

The [parent failure](parent-focused.json) reproduces the early copy before the final tuple read. [All 444 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
