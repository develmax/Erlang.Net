# Part 2542 — Order literal arguments after a forwarded result

Base 44c78dc22280d58db8fa7efe39ea5837d74909cd. Compiler SHA-256 182cfc7bb51d152436bb944a3d04603195cf0082c073f1678dbb28823d7654ca. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Omit an identity move for a forwarded call result in X0. Check that every remaining destination receives a single literal, then apply the existing independent chain order. Preserve the stack source and dependency paths. Reused the existing C# independent move scheduler and register moves after reading Apache-2.0 OTP beam_ssa_codegen:order_moves/1, collect_chain/3 and beam_block:sort_moves/1. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 26.28 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 25.419 |
| [Controls](controls-bytes.json) | 26 | 0 | 0 | 0 | 13.005 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The [scan](moves.tsv) found 1,035 sequences on 1,360 references. All 195 sequences with literal sources followed the independent order. The mixed and stack groups had 14 and 80 exceptions respectively. The first selection assertion stopped before compilation because ex_webview used mixed operands. The corrected selection covers eight modules with literal arguments and all 18 matching controls with that pattern plus eight previous controls. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 196 to 198 of 492 functions, with no lost matches. observer_procinfo:local_pid_str/1 and public_key:normalise_string/1 now agree. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded all eight modules for the original, parent and candidate. All 18 public calls across dist_util, inet_tcp_dist and edlin_context agreed in all three runs. The fixture checked Unicode matching, list slicing, replacement and an invalid input. A separate BIF operand order difference remains in its match function.

The [parent failure](parent-focused.json) reproduces ascending assignments to X1 and X2. [All 374 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

The initial style check required one blank line before a test helper. The formatter inserted it after the test run. Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
