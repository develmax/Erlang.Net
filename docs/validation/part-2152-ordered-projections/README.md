# Part 2152 — Ordered projections and guarded dispatch

Base d68db23c1b7c71efe2eebb5c555b6e95119656a0. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Compiler SHA-256 67FB4EDE3E9293CF929BEC3487AF5234FF8A2CCE266FC423C60E050F586D2A40, SDK 10.0.400, runtime 10.0.11, 2026-12-14.

| Fresh Erlang.BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [68-path sample](package/byte-check.json) | 7 | 61 | 0 | 0 | 23.774 |
| [Earlier matches](controls/byte-check.json) | 163 | 0 | 0 | 0 | 22.351 |

New whole-file matches are cte_track, test_server_gl, mod_auth_plain, mod_auth_server, mod_cgi, megaco_compact_text_encoder, megaco_pretty_text_encoder. No losses among the controls, including the initial 12, the next 48, the following 72, three additional paths, and the gains from Parts 2149 to 2151. prim_eval uses the assembly input. Total 170 equal and 61 different on 231 distinct paths. These measurements exclude 1,135 paths. Each invocation used a fresh output directory without compilation result reuse. An independent byte comparison verified every reported outcome and captured both hashes and sizes.

## Instructions and behavior

[Normalized functions](delta.json) increased from 810 to 902 of 1998 on the 68 paths remaining after [Part 2151](../part-2151-checked-dispatch/delta.json), with 0 losses. The rank-opcode-differences.eval reader reused reference decoding. [Residuals](differences.tsv) include extra definitions. [Groups](groups.json) assign the first differing instruction to a candidate pass for investigation.

[Native checks](native/results.json) loaded and exercised both images in separate one-scheduler Windows VMs for 12 pairs. Checks exercise both Megaco encoders, a monitored Common Test callback, an isolated OTP request responder, a temporary in-memory ETS table, HTTP record rejection and XML input checks. Three independent fixtures cover open versus closed tuple arguments, ordering of effects across guards, dynamic apply, distinct case failures, improper tails, closed step expressions, length operands and shared success paths. Synthetic disassembly still differs on route_pairs. These probes establish only the behavior and instruction properties exercised.

## Local validation and failures

The [parent test](initial/parent-focused.log) failed on the unnecessary fourth slot in the closed tuple fixture. [Iteration evidence](initial/) includes build failures, disassemblies and the initial OTP probe. The pretty encoder raises case_clause for the empty binary where the compact encoder returns an error. The corrected probes check each result separately. Early straight-line planning bypassed the general call analysis. Both paths now use the closed-call proof before tuple construction.

[Explicit checks](selected-tests.txt) passed 1527/1527. SDK layout, [source checks](source-admission.json), [resource plan](source-resource.json), [MFA bindings](mfa.json) and [readiness](readiness-result.json) passed. Only checksum values changed in the three workflows. Part 2129 remains the full regression baseline. Final connected regression and uncached 1,366-path comparison remain pending. Automatic inlining budgets remain approximate.
