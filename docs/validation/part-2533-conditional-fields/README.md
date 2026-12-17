# Part 2533 — Schedule checked fields through conditional list tails

Base cbdb1b19bf6e96859ae0db212b0b02df4f62faed. Compiler SHA-256 4319f5d3196645e8f071f6b2574ac35e9190863fbb0878ce08c11afcc603492d. [Source identities](build.json). Windows OTP 29.1.1 at ad05823719d77c8faee87348ea39513d4e2f99c5.

Use the minimum width proved by the first successful element/2. Store the chosen literal directly in its live slot and read proven fields only at the corresponding calls. Keep the tuple live until its final read, then reuse that slot for the latest result. Build separate list tails on the nil and call paths. Keep initialization when distinct literal definitions occupy the same slot on edges to a shared continuation. Do not speculate past a missing field or move any observable call. Reused the existing C# tuple field planner and projection emitter after reading Apache-2.0 OTP beam_ssa_type, beam_ssa_pre_codegen and beam_ssa_codegen. No new dependency.

| Erlang.BeamCorpus scope | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Parent](parent-bytes.json) | 0 | 3 | 0 | 0 | 180.847 |
| [Candidate](package-bytes.json) | 0 | 3 | 0 | 0 | 172.304 |
| [Joined literals](join-bytes.json) | 28 | 0 | 0 | 0 | 127.221 |
| [Controls](controls-bytes.json) | 31 | 0 | 0 | 0 | 160.963 |

The [candidate list](frontier.txt) and [controls](affected.txt) are disjoint. The control filter required element/2, is_eq_exact and put_list within a function. [Additional controls](join-extra.txt) selected two literal definitions feeding a common label and excluded files already tested. The worker counts were one and two. The parent compilation and original disassemblies are reused from the first attempt. Timings overlap. Independent comparisons read all emitted files and installed originals. No cached compilation results. Source inputs and generated images remained separate.

[Normalized instructions](delta.json) improved from 961 to 976 of 1656 functions, with no lost matches. 15 additional encoding helpers agree across the three PER versions. No whole BEAM gains or losses. The [first differences](differences.tsv) and [ranking](groups.json) include any generated-only keys separately. Candidate passes are diagnostic leads. The [fixture delta](fixture-delta.json) normalizes the source path. Both positive functions and both module_info functions match. The two refusal cases still have instruction differences.

[Native results](native/results.json) record exit codes, hashes and durations. All three versions ran module_info in Windows ERTS. Checks cover absent and present tails and invalid inputs in enc_AmmsReply, plus enc_ModemDescriptor and enc_NotifyReply with absent tails. The fixture also covers later reads outside the proven tuple width and preserves failure order.

The parent reserved redundant stack slots and repeated checked field reads after a successful width proof. The [parent failure](parent-focused.json) reproduces the extra tuple tests. The [first attempt](initial/delta.json) changed 15 functions without gaining any. Its [regression](initial-optimizer-focused.json) isolates the missing initializer. An isolated [diagnostic build](initial/trace-build.log) lacked Erlang.Runtime.dll when writing its dependency manifest. The completed intermediate DLL traced the deletion to EliminateGuardedEntryInitializations with the parent dependencies restored. The candidate build used the complete dependency directory and no tracing. [All 96 selected tests](combined-tests.json) passed on the candidate. The two whole-module tests ran separately.

Style, source admission, [18 source length and hash edges](pin-provenance.json) and readiness passed. Part 2129 supplied the historical full managed snapshot and explicit comparison baseline. No new full regression or uncached 1,366-file acceptance was run for this focused change.
