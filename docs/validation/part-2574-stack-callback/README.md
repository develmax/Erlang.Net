# Part 2574 — Follow saved closure arguments into recursive list helpers

Base 4a5d9ca6671faf95ee6c38e93702304c4c0af025. Compiler SHA-256 574704d53a598b35e94bb5d745c8cb1cc29dab3fff6eec8caa3821b1ab63baed. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Trace the callback argument backwards through moves, swaps and stack trims. A call invalidates X registers. Cross it only with a saved Y value. Require an unambiguous source, matching environment size, exact function arity and a recursive edge that forwards that same value. Stop on an unsupported write, a join or an out-of-range trim. Reused the existing C# typed operand table, decoder and callback writer after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call and beam_ssa_codegen:fun_call_tag. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 54.666 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 54.843 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 13.675 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. Compiled the same list with the Part 2573 compiler for the parent measurement. All candidate and control images were freshly compiled for this package. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 452 to 453 of 1459 functions, with no lost matches. 1 additional normalized function matched across 1 module. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 80 missing function keys before and 80 after. Generated-only keys changed from 35 to 35. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven module identities were checked on Windows ERTS. The fixture covers saved and directly passed closures, alternative captures, unknown input, a wrong arity and a join with a non-function.

Resolved the new call labels to [closure names and arities](targets.log). Seven of the eight new static calls point at the same MFA as OTP. The remaining enc_map_match callback still has an extra captured argument. Six other numeric targets differ because the surrounding label layout differs. The fixture also shows a remaining wrong-arity encoding difference. OTP emits an unsafe typed call and C# retains the dynamic call. Both raise badarity on ERTS.

The [parent failure](parent-focused.json) reproduces an untyped call through a saved closure. [All 497 selected tests](combined-tests.json) passed on the candidate. The [single command failed to launch](launch-error.log). The first split assumed 495 cases and stopped before launching on the additional two module checks. Ran all 497 cases in three disjoint lists of 180, 180 and 137.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
