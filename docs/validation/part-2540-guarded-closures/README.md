# Part 2540 — Join unary targets across aliases and guarded tuple paths

Base 036eb2dbbf5af0b16f14a3364f8cecf30475f305. Compiler SHA-256 d40189cd544e83ef14d0b50a601c7eea1fcda0600aa6906fbc923351481650a1. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Join closure identities across all local calls and follow direct single-assignment aliases. Project tuple arguments only on the admitted branch. Carry the second projected field in one Y slot, exchanging it for the first result before the second call. Retain a tagged return on both sides of a field comparison. Eliminate a validator fun check only with a unique capture-free target and both return tags proven. Reused the existing C# saved call planner and register moves after reading Apache-2.0 OTP beam_ssa_type:opt_fun_call/7 and beam_ssa_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 27.494 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 26.974 |
| [Controls](controls-bytes.json) | 5 | 0 | 0 | 0 | 9.201 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The diagnostic scan of 1,360 references found 63 short functions with local calls to unary lambdas. The selection covers cross-function targets and two wx neighbors. Controls include two known direct calls, snmpa_conf, random and cprof. Parent results and timings are the Part 2539 candidate on the identical explicit list. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 249 to 252 of 535 functions, with no lost matches. 3 more normalized bodies agree. ct_property_test:traverse_commands/3, pubkey_cert:validity_format/3 and snmpa_supervisor:get_option/4 now match. No whole image gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. Windows ERTS loaded all eight candidates in three versions and read their module identities. The original, parent and candidate also agree on ct_property_test:sequential_parallel/1 for lists, pairs and malformed input. The guarded fixture checks list and tuple alternatives, the boundary comparison, invalid shapes, the reason for a validation exit and badfun in an exported entry. The initial compiler build failed with CS0103 because EmitListGuard was a local helper. The corrected build uses the list test opcode directly. That intermediate image failed OTP disassembly on ct_property_test. Its recursive tail referenced planned entry 157 after the actual entry moved to 156. Bind the emitted entry as soon as each function starts. The added recursive bins/2 regression reproduced the intermediate invalid target in the linked reader. The [original failures](first-errors.json) retain both errors and the intermediate SHA-256 values.

The [parent failure](parent-focused.json) reproduces indirect calls and excess stack slots. [All 170 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
