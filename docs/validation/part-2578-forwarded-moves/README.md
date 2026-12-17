# Part 2578 — Order mixed call arguments around forwarded results and trims

Base 5d461f7bf416616b73e63a52e95f42c6a5f6309f. Compiler SHA-256 689e7c572467d1d5431573497e7606db4320922ac5a5839ce40159e0933b27e9. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Keep X0 in place when a returning call supplies the first argument. Recover all remaining independent literal and stack assignments by destination, then order move chains and sort adjacent stack loads in the original frame. Do not cross an X dependency, a duplicate destination or an intervening computation. Reused the existing C# independent argument ordering and stack load sorting after reading Apache-2.0 OTP beam_ssa_codegen:setup_args, gen_moves and order_moves, beam_block:sort_moves and beam_trim. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 34.848 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 37.421 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.478 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2577 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 353 to 359 of 1089 functions, with no lost matches. 6 more normalized functions matched across 4 modules. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 26 missing function keys before and 26 after. Generated-only keys changed from 30 to 30. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture checks tail and returning calls, full trim, two stack sources and a dependent X0 copy.

The [parent failure](parent-focused.json) reproduces the reversed argument order before trim. [All 376 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
