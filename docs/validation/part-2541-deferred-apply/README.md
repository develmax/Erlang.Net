# Part 2541 — Defer record field reads through a dynamic tail call

Base d284fee92e7eb1cc7da40c4804bc35c622a7f0f0. Compiler SHA-256 8178c9127c71deabbb92a87262a242da00ad52ee0d5c0d5a912f1d0d4debe039. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Keep the record in a Y slot until the last projected field is needed. Check the nested pair before prefix construction, preserve the dynamic module across calls, and trim one dead slot before building a property list. Require a proven outer input for the shortened path. Reused the existing C# frame and list emitters and register moves after reading Apache-2.0 OTP beam_ssa_opt:filter_gc_deflocs/5, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 26.974 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 24.699 |
| [Controls](controls-bytes.json) | 8 | 0 | 0 | 0 | 11.69 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Controls include snmpa_conf and three additional matches with dynamic calls and list construction. The first local filter retained a stale pattern and the next produced a PowerShell parser error at AllocationDifference. Both were corrected before the control run. Parent results and timings come from Part 2540 on the identical explicit list. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 252 to 253 of 535 functions, with no lost matches. demo:load_example/2 now agrees. No whole image gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded the eight candidates in three versions and read their module identities. The fixture checks the property list, function_clause on a bad pair even with an invalid suffix and badarg on an invalid suffix alone. The exported entry retains the outer tuple test.

The [parent failure](parent-focused.json) reproduces incorrect projected field placement. [All 179 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
