# Part 2555 — Propagate function guards into captured callbacks

Base c16e17fb968f4ac08cf5dad16dba8fa6eca73dc4. Compiler SHA-256 50ec3686b4bcaca614ee5b509d12cb3b79c2a406cea17ef5b6a8430d15044ba2. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Trace a successful is_function guard to the literal closure on that branch. Keep its proof only for captured binding uses. Stop at nested functions, shadowing heads and generator scopes. Select safe when the application arity matches and unsafe when only the function type is known. Preserve the generic call for unknown inputs. Reused the existing C# closure lifting and typed function call emission after reading Apache-2.0 OTP beam_ssa_type and beam_ssa_codegen:build_fun_call and fun_call_tag/3. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 8 | 0 | 0 | 24.58 |
| [Candidate](package-bytes.json) | 0 | 8 | 0 | 0 | 23.912 |
| [Controls](controls-bytes.json) | 41 | 0 | 0 | 0 | 15.352 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The parent compiler from Part 2554 ran on the identical list during this check. The controls include the earlier full match for snmpa_conf. Timings overlap. Independent comparisons read all emitted files and installed originals. Candidate and control compilation used no result cache. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 256 to 266 of 757 functions, with no lost matches. Ten functions gained across array, group, mnesia_index, ssh_cli and ssl_trace. The five fixture closure bodies now match the oracle. Three enclosing functions still differ. No whole file gains or losses. Guard alternatives, nested scopes and inferred local targets need separate proofs. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path.

[Native results](native/results.json) record exit codes, hashes and durations. The eight modules returned their identities on the installed, parent and candidate images under Windows ERTS. The fixture invokes binary and unary callbacks and checks the fallback branch, badarity, badfun and shadowing.

The [parent failure](parent-focused.json) reproduces a generic call on an arity-checked capture. [All 153 selected tests](combined-tests.json) passed on the candidate. Two whole-module tests ran as a disjoint pair. The initial selector found only 69 cases and stopped before the candidate run. Adding related guard, proof, lifted and typed call cases expanded the selection.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
