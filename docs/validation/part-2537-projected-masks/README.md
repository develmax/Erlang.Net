# Part 2537 — Fold projected integer masks through disjoint arity guards

Base 6c991c604924456e55c9bffb62b242b14e37fdf2. Compiler SHA-256 33115e22761f0c3d41e74611d1168c75e60db92046225999e7fc08852a29aa9a. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Fold ordered element reads after the tuple arity test and branch on the masked union. Keep each new field fallible. Pass typed integers to band only after proof. Omit the entry tuple and scalar checks solely for private helpers with proven call sites. Save the remaining arguments across the call and use the established return shape to project both results. Reused the existing C# tuple mask planner and register moves after reading Apache-2.0 OTP beam_ssa_type, beam_ssa_codegen:setup_args and beam_block:sort_moves. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 14 | 0 | 0 | 50.146 |
| [Candidate](package-bytes.json) | 0 | 14 | 0 | 0 | 45.559 |
| [Controls](controls-bytes.json) | 8 | 0 | 0 | 0 | 6.634 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Controls require tuple field projection, bor and band. Parent results and their timing come from the byte-verified Part 2536 candidate. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 841 to 845 of 1455 functions, with no lost matches. 4 additional functions agree in snmpa_conf, now 113/117. No whole BEAM gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded 14 modules as original, parent and candidate. The public target address constructors passed for IPv4, IPv6, the direct atom path, invalid types, tuple lengths and out-of-range ports. The fixture covers a private helper and its exported counterpart. The private helper still lacks two line annotations when the scalar mask starts on a separate line.

The [parent failure](parent-focused.json) reproduces a missing guarded projection optimization. [All 112 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
