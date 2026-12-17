# Part 2539 — Resolve unique unary closure parameters in call sequences

Base 31060b0d2cec5bee76660138c1ff26fab1caf5d6. Compiler SHA-256 8495c9153ccab6a0c7ae496f6f8bd925fbc41c3f38d19fff19731e21ea75c648. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Resolve unary calls through a parameter only after proving a single capture-free lambda identity across all incoming local calls. Rewrite the call expressions without changing argument order and plan the complete sequence against an isolated entry map before reserving deferred targets. Keep ordinary fun calls when an export, capture or a second target defeats the proof. Reused the existing C# saved call planner and register moves after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call/7 and beam_ssa_pre_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 39.395 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 27.494 |
| [Controls](controls-bytes.json) | 5 | 0 | 0 | 0 | 9.22 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The diagnostic scan of 1,360 references found 63 short functions with local calls to unary lambdas. The selection covers cross-function targets and two wx neighbors. Controls include two known direct calls, snmpa_conf, random and cprof. Both compilers ran on the same explicit list. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 248 to 249 of 535 functions, with no lost matches. ex_webview:create_pair/3 agrees, now 23/29. No whole BEAM gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded all eight candidates in three versions and read their module identities. The fixture exercised call order, captured environments, two possible targets and badfun from an exported entry. work/3 agrees with OTP. Five synthetic instruction streams still differ. Separately, the additional target_addr.conf write through the Part 2538 snmpa_conf candidate matched the installed original (SHA-256 73aafb82d99c0b2df347e7fd78918c6e2092fa3ba854a68d0ed6b0fe6024501f).

The [parent failure](parent-focused.json) reproduces indirect calls and excess stack slots. [All 149 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
