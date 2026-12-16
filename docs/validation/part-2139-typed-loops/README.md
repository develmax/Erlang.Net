# Part 2139 — Guarded calls, lifted functions and typed loops

Base 6ec202b6b04c99620a6c0972f7ea3f4c9c7012f4. Windows OTP 29.1.1 ad05823719d77c8faee87348ea39513d4e2f99c5. Direct C# compiler SHA-256 3700E6FD07F006BA14B5D2D0CCB0720F5FF641CD0D12F4A336367BBE72914FC8. Local SDK 10.0.400, runtime 10.0.11 on 2026-12-13.

| BeamCorpus --modules-file --jobs 1 | Equal | Different | Unsupported | SourceRejected | Seconds |
| --- | ---: | ---: | ---: | ---: | ---: |
| [Open paths](loops/byte-check.json) | 11 | 5 | 0 | 0 | 4.013 |
| [Previous matches](controls/byte-check.json) | 47 | 0 | 0 | 0 | 6.527 |

Direct compilation from source followed by independent byte comparison and hashing. Eleven gains in the Part 2129 scout bring it to 43/48. The gains are asn1ct_pretty_format, beam_z, dialyzer_timing, edoc_doclet_chunks, etop_tr, format_lib_supp, kernel_config, logger_backend, logger_filters, ssh_app and sys_pre_attributes. No losses across the 32 earlier gains, 12 requested paths and three other controls including prim_eval from assembly.

[Normalized functions](delta.json) increased from 101 to 187 of 225 in the 16 open files, giving 607/645 across the scout. Pinned reference disassemblies were reused by rank-opcode-differences.eval. [Differences](differences.tsv) include absent functions and [groups](groups.json) track their first divergence. The first matching instruction runs of beam_z and dialyzer_timing still had different closure and helper order. The matching instruction runs of format_lib_supp and asn1ct_pretty_format still lacked lower bounds in Type. All four now agree as complete images.

[Twelve ERTS pairs](native/results.json) loaded with matching output and successful assertions. Coverage includes list and tuple rendering, guarded selectors, fallback badmap, closed and exported domains, callback filtering, OTP compiler transforms, timer processes, record access failure, SSH supervisor child descriptions, kernel timeout delivery and EDoc error paths. The [independent fixture](native/guard_loops.erl) was built using both pinned erlc and the direct emitter. EDoc and etop probes exercise failures only. No SSH service, tracer or distributed node was started.

[Original failures](initial/) include C# type resolution and missing imports, the failing previous-compiler fixture and two probe assumptions. The original etop lookup rejects malformed options with function_clause. A valid logger event requires message and metadata fields for the filter success case. Both corrected probes passed on both images.

[Explicit cases](selected-tests.txt) passed 1092/1092. Layout, [source admission](source-admission.json), [native resource inputs](source-resource.json) and [MFA bindings](mfa.json) passed. Workflow changes update hashes only. [Readiness](readiness-result.json) uses historical Part 2129 for the previous snapshot and full evidence. The final full regression and uncached 1,366-file acceptance are outstanding.
