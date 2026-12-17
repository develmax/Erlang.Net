# Part 2565 — Use known closure targets in function value calls

Base fd7de847fc4a7eddd0013b977eb720afe68cf59f. Compiler SHA-256 493df82f7d963fd4276897ad91d844cd396c5a8a4bfe03ae9e9a759e1875226a. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Follow closed local call arguments through formal forwarding and dominating assignments. For a lifted function, inspect the original lexical binding only for a free name. Emit the unique lambda table index for a captured definition of matching arity. Retain the unsafe arity check for mismatches and the general call for open inputs. Reused the existing C# closed argument proofs and existing lambda table after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call and beam_ssa_codegen:fun_call_tag. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 7 | 0 | 0 | 80.156 |
| [Candidate](package-bytes.json) | 0 | 7 | 0 | 0 | 73.822 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.927 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2564 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) remained at 455 of 1275, candidate count 455 of 1275 functions, with no lost matches. The rank diagnostic retains absolute call_fun2 entry labels. All four changed functions use the same target module, name and arity as OTP, with different label numbers. No whole file gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. The initial promotion check stopped on zero new normalized matches. A separate [entry resolution](targets/resolved.json) uses beam_disasm:file for both inputs. It checks every changed function instruction for instruction after resolving only the call_fun2 label. The original ranking, deltas and whole-file comparison retain all differences. The [fixture delta](fixture-delta.json) normalizes the source path.

[Function identity coverage](function-keys.json) shows 43 missing function keys before and 43 after. Generated-only keys changed from 9 to 9. A key match alone does not imply instruction parity.

[Native results](native/results.json) record exit codes, hashes and durations. Seven modules were loaded under Windows ERTS and returned their identities. The fixture checks direct and relayed callbacks, a captured sibling, two alternative callees, badfun and badarity.

The [parent failure](parent-focused.json) reproduces untyped calls. The [intermediate regression](repro-focused.json) reproduced a missing captured target in a lifted function. [All 199 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair.

Style, source admission, [14 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
